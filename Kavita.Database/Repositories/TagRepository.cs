using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kavita.API.Repositories;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.Metadata;
using Kavita.Models.DTOs.Metadata.Browse;
using Kavita.Models.Entities;
using Kavita.Models.Extensions;
using Kavita.Models.Metadata;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Repositories;

public class TagRepository(DataContext context, IMapper mapper) : ITagRepository
{
    public void Attach(Tag tag)
    {
        context.Tag.Attach(tag);
    }

    public void Remove(Tag tag)
    {
        context.Tag.Remove(tag);
    }

    public async Task<int> RemoveAllTagNoLongerAssociated(CancellationToken ct = default)
    {
        return await context.Tag
            .Where(p => p.SeriesMetadatas.Count == 0 && p.Chapters.Count == 0)
            .ExecuteDeleteAsync(ct);
    }

    public async Task<PagedList<FilterOptionDto>> GetFilterOptionsAsync(int userId, FilterEntityType entity, string? query, IList<int>? ids,
        UserParams userParams, CancellationToken ct = default)
    {
        var visibleSeriesIds = await context.GetVisibleSeriesIds(userId, ct);
        var normalized = query.ToNormalized();
        Expression<Func<Tag, bool>> visible = entity switch
        {
            FilterEntityType.Series => t => t.SeriesMetadatas.Any(sm => visibleSeriesIds.Contains(sm.SeriesId)),
            FilterEntityType.Chapter => t => t.Chapters.Any(c => visibleSeriesIds.Contains(c.Volume.SeriesId)),
            _ => throw new ArgumentOutOfRangeException(nameof(entity), entity, null),
        };

        var tags = context.Tag
            .Where(visible)
            .WhereIf(ids != null, t => EF.Parameter(ids!).Contains(t.Id))
            .WhereIf(ids == null && normalized.Length > 0, t => t.NormalizedTitle.Contains(normalized))
            .OrderBy(t => t.NormalizedTitle)
            .ThenBy(t => t.Id)
            .Select(t => new FilterOptionDto(t.Id.ToString(), t.Title));

        return await PagedList<FilterOptionDto>.CreateAsync(tags, userParams, ct);
    }

    public async Task<IList<TagDto>> GetAllTagDtosForLibrariesAsync(int userId, IList<int>? libraryIds = null,
        CancellationToken ct = default)
    {
        var userRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var userLibs = await context.Library.GetUserLibraries(userId).ToListAsync(ct);

        if (libraryIds is {Count: > 0})
        {
            userLibs = userLibs.Where(libraryIds.Contains).ToList();
        }

        return await context.Series
            .Where(s => userLibs.Contains(s.LibraryId))
            .RestrictAgainstAgeRestriction(userRating)
            .SelectMany(s => s.Metadata.Tags)
            .AsSplitQuery()
            .Distinct()
            .OrderBy(t => t.NormalizedTitle)
            .AsNoTracking()
            .ProjectTo<TagDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }

    public async Task<List<string>> GetAllTagsNotInListAsync(ICollection<string> tags, CancellationToken ct = default)
    {
        // Create a dictionary mapping normalized names to non-normalized names
        var normalizedToOriginalMap = tags.Distinct()
            .GroupBy(t => t.ToNormalized())
            .ToDictionary(group => group.Key, group => group.First());

        var normalizedTagNames = normalizedToOriginalMap.Keys.ToList();

        // Query the database for existing genres using the normalized names
        var existingTags = await context.Tag
            .Where(g => normalizedTagNames.Contains(g.NormalizedTitle)) // Assuming you have a normalized field
            .Select(g => g.NormalizedTitle)
            .ToListAsync(ct);

        // Find the normalized genres that do not exist in the database
        var missingTags = normalizedTagNames.Except(existingTags).ToList();

        // Return the original non-normalized genres for the missing ones
        return missingTags.Select(normalizedName => normalizedToOriginalMap[normalizedName]).ToList();
    }

    public async Task<PagedList<BrowseTagDto>> GetBrowseableTag(int userId, BrowseMetadataRequestDto request,
        CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var seesEverything = await context.CanSeeEverySeries(userId, ct);
        var visibleSeriesIds = await context.GetVisibleSeriesIds(userId, ct);

        var seriesLinks = context.SeriesMetadata
            .WhereIf(!seesEverything, sm => visibleSeriesIds.Contains(sm.SeriesId))
            .SelectMany(sm => sm.Tags, (_, tag) => tag.Id);
        var chapterLinks = context.Chapter
            .WhereIf(!seesEverything, c => visibleSeriesIds.Contains(c.Volume.SeriesId))
            .SelectMany(c => c.Tags, (_, tag) => tag.Id);

        var tags = context.Tag
            .RestrictAgainstAgeRestriction(ageRating)
            .Select(t => new BrowseRow {Id = t.Id, Title = t.Title})
            .WhereNameContains(request.Name)
            .WithCounts(seriesLinks, chapterLinks, !seesEverything, request)
            .Select(row => new BrowseTagDto
            {
                Id = row.Id, Title = row.Title, SeriesCount = row.SeriesCount, ChapterCount = row.ChapterCount,
            });

        return await PagedList<BrowseTagDto>.CreateAsync(tags, request, ct);
    }


    public async Task<IList<Tag>> GetAllTagsByNameAsync(IEnumerable<string> normalizedNames, CancellationToken ct = default)
    {
        return await context.Tag
            .Where(t => normalizedNames.Contains(t.NormalizedTitle))
            .ToListAsync(ct);
    }
}
