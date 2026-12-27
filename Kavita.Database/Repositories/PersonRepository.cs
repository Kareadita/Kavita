using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kavita.API.Repositories;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Kavita.Database.Extensions.Filters;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.DTOs.Metadata.Browse;
using Kavita.Models.DTOs.Person;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Person;
using Kavita.Models.Extensions;
using Kavita.Models.DTOs.Theme;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Repositories;

public class PersonRepository(DataContext context, IMapper mapper) : IPersonRepository
{
    public void Attach(Person person)
    {
        context.Person.Attach(person);
    }

    public void Attach(IEnumerable<Person> person)
    {
        context.Person.AttachRange(person);
    }

    public void Remove(Person person)
    {
        context.Person.Remove(person);
    }

    public void Remove(ChapterPeople person)
    {
        context.ChapterPeople.Remove(person);
    }


    public void Update(Person person)
    {
        context.Person.Update(person);
    }

    public async Task<int> RemoveAllPeopleNoLongerAssociated(CancellationToken ct = default)
    {
        return await context.Person
            .Where(p => p.SeriesMetadataPeople.Count == 0 && p.ChapterPeople.Count == 0)
            .ExecuteDeleteAsync(ct);
    }


    public async Task<IList<PersonDto>> GetAllPeopleDtosForLibrariesAsync(int userId, List<int>? libraryIds = null,
        PersonIncludes includes = PersonIncludes.None, CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var userLibs = await context.Library.GetUserLibraries(userId).ToListAsync(ct);

        if (libraryIds is {Count: > 0})
        {
            userLibs = userLibs.Where(libraryIds.Contains).ToList();
        }

        return await context.Series
            .Where(s => userLibs.Contains(s.LibraryId))
            .RestrictAgainstAgeRestriction(ageRating)
            .SelectMany(s => s.Metadata.People.Select(p => p.Person))
            .Includes(includes)
            .Distinct()
            .OrderBy(p => p.Name)
            .AsNoTracking()
            .AsSplitQuery()
            .ProjectTo<PersonDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }


    public async Task<IEnumerable<PersonRole>> GetRolesForPersonByName(int personId, int userId,
        CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var userLibs = context.Library.GetUserLibraries(userId);

        // Query roles from ChapterPeople
        var chapterRoles = await context.Person
            .Where(p => p.Id == personId)
            .SelectMany(p => p.ChapterPeople)
            .RestrictAgainstAgeRestriction(ageRating)
            .RestrictByLibrary(userLibs)
            .Select(cp => cp.Role)
            .Distinct()
            .ToListAsync(ct);

        // Query roles from SeriesMetadataPeople
        var seriesRoles = await context.Person
            .Where(p => p.Id == personId)
            .SelectMany(p => p.SeriesMetadataPeople)
            .RestrictAgainstAgeRestriction(ageRating)
            .RestrictByLibrary(userLibs)
            .Select(smp => smp.Role)
            .Distinct()
            .ToListAsync(ct);

        // Combine and return distinct roles
        return chapterRoles.Union(seriesRoles).Distinct();
    }

    public async Task<PagedList<BrowsePersonDto>> GetBrowsePersonDtos(int userId, FilterV3RequestDto request,
        UserParams userParams, CancellationToken ct = default)
    {
        var visibleSeriesIds = await context.GetVisibleSeriesIds(userId, ct);
        var field = SortFieldOf(request);
        var ordered = ToSortablePeople(FilteredPeople(request, visibleSeriesIds), visibleSeriesIds, field)
            .Sort(field, request.Filter.Sort?.IsAscending ?? true)
            .ApplyLimit(request.Filter.Limit);

        return await PagedList<BrowsePersonDto>.CreateByIdAsync(ordered, p => p.Id,
            pageIds => ToBrowsePeople(context.Person.Where(p => pageIds.Contains(p.Id)), visibleSeriesIds),
            p => p.Id, userParams, ct);
    }

    public async Task<int> GetFilterCountAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default)
    {
        var visibleSeriesIds = await context.GetVisibleSeriesIds(userId, ct);

        return await FilteredPeople(request, visibleSeriesIds).CountWithLimitAsync(request.Filter.Limit, ct);
    }

    public async Task<List<JumpKeyDto>> GetFilterJumpKeysAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default)
    {
        var visibleSeriesIds = await context.GetVisibleSeriesIds(userId, ct);
        var field = SortFieldOf(request);

        return await ToSortablePeople(FilteredPeople(request, visibleSeriesIds), visibleSeriesIds, field)
            .ToJumpKeysAsync(field, request.Filter.Sort?.IsAscending ?? true, request.Filter.Limit, ct);
    }

    private static PersonSortField SortFieldOf(FilterV3RequestDto request)
    {
        return request.Filter.Sort == null ? PersonSortField.Name : PersonFieldKeys.SortsByKey[request.Filter.Sort.Field];
    }

    /// <summary>
    /// People with the value they are sorted by. <see cref="ToBrowsePeople"/> fills the whole card
    /// </summary>
    private IQueryable<BrowsePersonDto> ToSortablePeople(IQueryable<Person> people, IQueryable<int> visibleSeriesIds, PersonSortField field)
    {
        if (field != PersonSortField.ChapterCount) return ToBrowsePeople(people, visibleSeriesIds);

        // Counting per person instead takes 4 times as long with 2.4 million chapter credits
        var chapterCounts = context.ChapterPeople
            .Where(cp => visibleSeriesIds.Contains(cp.Chapter.Volume.SeriesId))
            .GroupBy(cp => cp.PersonId)
            .Select(g => new { PersonId = g.Key, Count = g.Select(cp => cp.ChapterId).Distinct().Count() });

        return people.LeftJoin(chapterCounts, p => p.Id, c => c.PersonId, (p, c) => new BrowsePersonDto
        {
            Id = p.Id,
            Name = p.Name,
            ChapterCount = (int?) c!.Count ?? 0,
        });
    }

    /// <summary>
    /// People as cards, with counts of only the visible series and their chapters
    /// </summary>
    private static IQueryable<BrowsePersonDto> ToBrowsePeople(IQueryable<Person> people, IQueryable<int> visibleSeriesIds)
    {
        return people
            .AsNoTracking()
            .Select(p => new BrowsePersonDto
            {
                Id = p.Id,
                Name = p.Name,
                Description = p.Description,
                HasCoverImage = p.CoverImageFileId != null,
                SeriesCount = p.SeriesMetadataPeople
                    .Where(smp => visibleSeriesIds.Contains(smp.SeriesMetadata.SeriesId))
                    .Select(smp => smp.SeriesMetadata.SeriesId)
                    .Distinct()
                    .Count(),
                ChapterCount = p.ChapterPeople
                    .Where(cp => visibleSeriesIds.Contains(cp.Chapter.Volume.SeriesId))
                    .Select(cp => cp.ChapterId)
                    .Distinct()
                    .Count(),
            });
    }

    /// <summary>
    /// People matching the filter with a credit on a visible series. Sort and limit are the caller's job
    /// </summary>
    private IQueryable<Person> FilteredPeople(FilterV3RequestDto request, IQueryable<int> visibleSeriesIds)
    {
        var people = context.Person
            .Where(p => p.SeriesMetadataPeople.Any(smp => visibleSeriesIds.Contains(smp.SeriesMetadata.SeriesId)) ||
                        p.ChapterPeople.Any(cp => visibleSeriesIds.Contains(cp.Chapter.Volume.SeriesId)));

        return PersonFilterEngine.Apply(people, request, visibleSeriesIds);
    }

    public async Task<Person?> GetPersonById(int personId, PersonIncludes includes = PersonIncludes.None,
        CancellationToken ct = default)
    {
        return await context.Person.Where(p => p.Id == personId)
            .Includes(includes)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PersonDto?> GetPersonDtoByName(string name, int userId,
        PersonIncludes includes = PersonIncludes.Aliases, CancellationToken ct = default)
    {
        var normalized = name.ToNormalized();
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var userLibs = context.Library.GetUserLibraries(userId);

        return await context.Person
            .Where(p => p.NormalizedName == normalized)
            .Includes(includes)
            .RestrictAgainstAgeRestriction(ageRating)
            .RestrictByLibrary(userLibs)
            .ProjectTo<PersonDto>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(ct);
    }

    public Task<Person?> GetPersonByNameOrAliasAsync(string name, PersonIncludes includes = PersonIncludes.Aliases,
        CancellationToken ct = default)
    {
        var normalized = name.ToNormalized();
        return context.Person
            .Includes(includes)
            .Where(p => p.NormalizedName == normalized || p.Aliases.Any(pa => pa.NormalizedAlias == normalized))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<bool> IsNameUnique(string name, CancellationToken ct = default)
    {
        // Should this use Normalized to check?
        return !await context.Person
            .Includes(PersonIncludes.Aliases)
            .AnyAsync(p => p.Name == name || p.Aliases.Any(pa => pa.Alias == name), ct);
    }

    public async Task<IEnumerable<SeriesDto>> GetSeriesKnownFor(int personId, int userId, CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var userLibs = await context.Library.GetUserLibraries(userId).ToListAsync(ct);

        return await context.Person
            .Where(p => p.Id == personId)
            .SelectMany(p => p.SeriesMetadataPeople)
            .Select(smp => smp.SeriesMetadata)
            .Select(sm => sm.Series)
            .RestrictAgainstAgeRestriction(ageRating)
            .Where(s => userLibs.Contains(s.LibraryId))
            .Distinct()
            .OrderByDescending(s => s.ExternalSeriesMetadata.AverageExternalRating)
            .Take(20)
            .ProjectToWithProgress<Series, SeriesDto>(mapper.ConfigurationProvider, userId)
            .ToListAsync(ct);
    }

    public async Task<IEnumerable<StandaloneChapterDto>> GetChaptersForPersonByRole(int personId, int userId,
        PersonRole role, CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var userLibs = context.Library.GetUserLibraries(userId);

        return await context.ChapterPeople
            .Where(cp => cp.PersonId == personId && cp.Role == role)
            .Select(cp => cp.Chapter)
            .RestrictAgainstAgeRestriction(ageRating)
            .RestrictByLibrary(userLibs)
            .OrderBy(ch => ch.Volume.MinNumber) // Group/Sort volumes as well
            .ThenBy(ch => ch.SortOrder)
            .Take(20)
            .ProjectToWithProgress<Chapter, StandaloneChapterDto>(mapper.ConfigurationProvider, userId)
            .ToListAsync(ct);
    }

    public async Task<IList<Person>> GetPeopleByNames(List<string> normalizedNames,
        PersonIncludes includes = PersonIncludes.Aliases, CancellationToken ct = default)
    {
        return await context.Person
            .Includes(includes)
            .Where(p => normalizedNames.Contains(p.NormalizedName) || p.Aliases.Any(pa => normalizedNames.Contains(pa.NormalizedAlias)))
            .OrderBy(p => p.Name)
            .ToListAsync(ct);
    }

    public async Task<Person?> GetPersonByAniListId(int aniListId, PersonIncludes includes = PersonIncludes.Aliases,
        CancellationToken ct = default)
    {
        return await context.Person
            .Where(p => p.AniListId == aniListId)
            .Includes(includes)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<Person?> GetPersonByHardcoverId(string? hardcoverId, PersonIncludes includes = PersonIncludes.Aliases,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(hardcoverId)) return null;

        return await context.Person
            .Where(p => p.HardcoverId == hardcoverId)
            .Includes(includes)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IList<PersonDto>> SearchPeople(string searchQuery,
        PersonIncludes includes = PersonIncludes.Aliases, CancellationToken ct = default)
    {
        searchQuery = searchQuery.ToNormalized();

        return await context.Person
            .Includes(includes)
            .Where(p => EF.Functions.Like(p.NormalizedName, $"%{searchQuery}%")
            || p.Aliases.Any(pa => EF.Functions.Like(pa.NormalizedAlias, $"%{searchQuery}%")))
            .ProjectTo<PersonDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }


    public async Task<bool> AnyAliasExist(string alias, CancellationToken ct = default)
    {
        var normalizedAlias = alias.ToNormalized();
        return await context.PersonAlias.AnyAsync(pa => pa.NormalizedAlias == normalizedAlias, ct);
    }


    public async Task<IList<Person>> GetAllPeople(PersonIncludes includes = PersonIncludes.Aliases,
        CancellationToken ct = default)
    {
        return await context.Person
            .Includes(includes)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);
    }

    public async Task<IList<PersonDto>> GetAllPersonDtosAsync(int userId, PersonIncludes includes = PersonIncludes.None,
        CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var userLibs = context.Library.GetUserLibraries(userId);

        return await context.Person
            .Includes(includes)
            .RestrictAgainstAgeRestriction(ageRating)
            .RestrictByLibrary(userLibs)
            .OrderBy(p => p.Name)
            .ProjectTo<PersonDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }

    public async Task<IList<PersonDto>> GetAllPersonDtosByRoleAsync(int userId, PersonRole role,
        PersonIncludes includes = PersonIncludes.None, CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var userLibs = context.Library.GetUserLibraries(userId);
        var seriesCredits = context.SeriesMetadataPeople.Where(smp => smp.Role == role)
            .RestrictByLibrary(userLibs).RestrictAgainstAgeRestriction(ageRating)
            .Select(smp => smp.PersonId);
        var chapterCredits = context.ChapterPeople.Where(cp => cp.Role == role)
            .RestrictByLibrary(userLibs).RestrictAgainstAgeRestriction(ageRating)
            .Select(cp => cp.PersonId);

        return await context.Person
            .Where(p => seriesCredits.Contains(p.Id) || chapterCredits.Contains(p.Id))
            .Includes(includes)
            .OrderBy(p => p.Name)
            .ProjectTo<PersonDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }

    public async Task<PagedList<FilterOptionDto>> GetFilterOptionsAsync(int userId, FilterEntityType entity, PersonRole? role,
        string? query, IList<int>? ids, UserParams userParams, CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var visibleListIds = context.ReadingList
            .Where(l => l.AppUserId == userId || l.Promoted)
            .RestrictAgainstAgeRestriction(ageRating)
            .Select(l => l.Id);
        var credited = entity switch
        {
            FilterEntityType.Series => context.SeriesMetadataPeople.Where(smp => role == null || smp.Role == role)
                .RestrictByLibrary(context.Library.GetUserLibraries(userId))
                .RestrictAgainstAgeRestriction(ageRating)
                .Select(smp => smp.PersonId),
            FilterEntityType.Chapter => context.ChapterPeople.Where(cp => role == null || cp.Role == role)
                .RestrictByLibrary(context.Library.GetUserLibraries(userId))
                .RestrictAgainstAgeRestriction(ageRating)
                .Select(cp => cp.PersonId),
            FilterEntityType.ReadingList => context.ChapterPeople
                .Where(cp => (role == null || cp.Role == role) && cp.Chapter.ReadingListItems.Any(i => visibleListIds.Contains(i.ReadingListId)))
                .RestrictByLibrary(context.Library.GetUserLibraries(userId))
                .RestrictAgainstAgeRestriction(ageRating)
                .Select(cp => cp.PersonId),
            _ => throw new ArgumentOutOfRangeException(nameof(entity), entity, null),
        };

        var normalized = query.ToNormalized();
        var people = context.Person
            .WhereIf(ids != null, p => EF.Parameter(ids!).Contains(p.Id))
            .WhereIf(ids == null && normalized.Length > 0, p =>
                p.NormalizedName.Contains(normalized) || p.Aliases.Any(a => a.NormalizedAlias.Contains(normalized)))
            // SQLite checks conditions in this order, so credits come after the name. Any, not Contains: it checks one person at a
            // time and stops at a full page, where Contains lists every credited person first
            .Where(p => credited.Any(personId => personId == p.Id))
            .OrderBy(p => p.NormalizedName)
            .ThenBy(p => p.Id)
            .Select(p => new FilterOptionDto(p.Id.ToString(), p.Name));

        return await PagedList<FilterOptionDto>.CreateAsync(people, userParams, ct);
    }

    public async Task<ColorScapeDto?> GetColorScapeAsync(int personId, CancellationToken ct = default)
    {
        return await context.Person
            .Where(p => p.Id == personId && p.CoverImageFile != null)
            .Select(p => new ColorScapeDto(p.CoverImageFile!.PrimaryColor, p.CoverImageFile.SecondaryColor))
            .FirstOrDefaultAsync(ct);
    }
}
