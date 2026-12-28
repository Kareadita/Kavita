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
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.DTOs.Person;
using Kavita.Models.DTOs.ReadingLists;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Enums.ReadingList;
using Kavita.Models.Entities.ReadingLists;
using Kavita.Models.Extensions;
using Kavita.Models.DTOs.Theme;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Repositories;

public class ReadingListRepository(DataContext context, IMapper mapper) : IReadingListRepository
{
    public void Update(ReadingList list)
    {
        context.Entry(list).State = EntityState.Modified;
    }

    public Task<List<ReadingList>> GetReadingListsForUserAsync(int userId, bool includePromoted,
        ReadingListIncludes includes = ReadingListIncludes.None, CancellationToken ct = default)
    {
        return context.ReadingList
            .Where(l => l.AppUserId == userId || (includePromoted && l.Promoted))
            .Includes(includes)
            .ToListAsync(ct);
    }

    public void Add(ReadingList list)
    {
        context.Add(list);
    }

    public async Task<IList<ImageFile>> GetItemCoverFilesAsync(int readingListId, CancellationToken ct = default)
    {
        return await context.ReadingListItem
            .AsNoTracking()
            .Where(ri => ri.ReadingListId == readingListId && ri.Chapter.CoverImageFile != null)
            .Select(ri => ri.Chapter.CoverImageFile!)
            .ToListAsync(ct);
    }

    public async Task<IList<int>> GetCompositeCoverIdsAsync(bool onlyMissing, CancellationToken ct = default)
    {
        return await context.ReadingList
            .Where(r => !r.CoverImageLocked)
            .Where(r => (r.CoverImageFileId == null && r.Items.Any(ri => ri.Chapter.CoverImageFileId != null))
                        || (!onlyMissing && r.CoverImageFile!.Origin == ImageOrigin.Composite))
            .Select(r => r.Id)
            .ToListAsync(ct);
    }

    public async Task<string?> GetCoverImageAsync(int collectionTagId, CancellationToken ct = default)
    {
        return await context.ReadingList
            .Where(r => r.Id == collectionTagId && r.CoverImageFileId != null)
            .Select(r => r.CoverImageFile!.FileName)
            .FirstOrDefaultAsync(cancellationToken: ct);
    }


    public async Task<bool> ReadingListExists(string name, int? readingListId = null,  CancellationToken ct = default)
    {
        var normalized = name.ToNormalized();

        return await context.ReadingList
            .WhereIf(readingListId != null, x => x.Id != readingListId)
            .AnyAsync(x => normalized.Equals(x.NormalizedTitle), ct);
    }

    public async Task<IList<PersonDto>> GetReadingListPeopleAsync(int readingListId, int userId, PersonRole role,
        CancellationToken ct = default)
    {
        var items = await GetVisibleItemsAsync(readingListId, userId, ct);

        return await items
            .SelectMany(item => item.Chapter.People)
            .Where(p => p.Role == role)
            .OrderBy(p => p.Person.NormalizedName)
            .Select(p => p.Person)
            .Distinct()
            .ProjectTo<PersonDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }

    public async Task<ReadingListCast> GetReadingListAllPeopleAsync(int readingListId, int userId, CancellationToken ct = default)
    {
        var items = await GetVisibleItemsAsync(readingListId, userId, ct);

        var allPeople = await items
            .SelectMany(item => item.Chapter.People)
            .OrderBy(p => p.Person.NormalizedName)
            .Select(p => new
            {
                p.Role,
                Person = mapper.Map<PersonDto>(p.Person)
            })
            .Distinct()
            .ToListAsync(ct);

        // Create the ReadingListCast object
        var cast = new ReadingListCast();

        // Group people by role and populate the appropriate collections
        foreach (var personGroup in allPeople.GroupBy(p => p.Role))
        {
            var people = personGroup.Select(pg => pg.Person).ToList();

            switch (personGroup.Key)
            {
                case PersonRole.Writer:
                    cast.Writers = people;
                    break;
                case PersonRole.CoverArtist:
                    cast.CoverArtists = people;
                    break;
                case PersonRole.Publisher:
                    cast.Publishers = people;
                    break;
                case PersonRole.Character:
                    cast.Characters = people;
                    break;
                case PersonRole.Penciller:
                    cast.Pencillers = people;
                    break;
                case PersonRole.Inker:
                    cast.Inkers = people;
                    break;
                case PersonRole.Imprint:
                    cast.Imprints = people;
                    break;
                case PersonRole.Colorist:
                    cast.Colorists = people;
                    break;
                case PersonRole.Letterer:
                    cast.Letterers = people;
                    break;
                case PersonRole.Editor:
                    cast.Editors = people;
                    break;
                case PersonRole.Translator:
                    cast.Translators = people;
                    break;
                case PersonRole.Team:
                    cast.Teams = people;
                    break;
                case PersonRole.Location:
                    cast.Locations = people;
                    break;
            }
        }

        return cast;
    }


    public async Task<int> RemoveReadingListsWithoutSeries(CancellationToken ct = default)
    {
        return await context.ReadingList
            .Where(c => c.Items.Count == 0)
            .ExecuteDeleteAsync(ct);
    }


    public async Task<ReadingList?> GetReadingListByTitleAsync(string name, int userId,
        ReadingListIncludes includes = ReadingListIncludes.Items, CancellationToken ct = default)
    {
        var normalized = name.ToNormalized();
        if (string.IsNullOrEmpty(normalized)) return null;

        return await context.ReadingList
            .Includes(includes)
            .FirstOrDefaultAsync(x => normalized.Equals(x.NormalizedTitle) && x.AppUserId == userId, ct);
    }

    public async Task<IEnumerable<ReadingList>> GetReadingListsByIds(IList<int> ids,
        ReadingListIncludes includes = ReadingListIncludes.Items, CancellationToken ct = default)
    {
        return await context.ReadingList
            .Where(c => ids.Contains(c.Id))
            .Includes(includes)
            .AsSplitQuery()
            .ToListAsync(ct);
    }
    public async Task<IEnumerable<ReadingList>> GetReadingListsBySeriesId(int seriesId,
        ReadingListIncludes includes = ReadingListIncludes.Items, CancellationToken ct = default)
    {
        return await context.ReadingList
            .Where(rl => rl.Items.Any(rli => rli.SeriesId == seriesId))
            .Includes(includes)
            .AsSplitQuery()
            .ToListAsync(ct);
    }

    /// <summary>
    /// Returns a Partial ReadingListInfoDto. The HourEstimate needs to be calculated outside the repo
    /// </summary>
    public async Task<ReadingListInfoDto?> GetReadingListInfoAsync(int readingListId, int userId, CancellationToken ct = default)
    {
        var items = await GetVisibleItemsAsync(readingListId, userId, ct);

        return new ReadingListInfoDto
        {
            WordCount = await items.SumAsync(item => item.Chapter.WordCount, ct),
            Pages = await items.SumAsync(item => item.Chapter.Pages, ct),
            IsAllEpub = await items.AllAsync(item => item.Series.Format == MangaFormat.Epub, ct),
        };
    }

    /// <summary>
    /// The list's items limited to the user's libraries and age rating. Access to the list itself is checked by the caller
    /// </summary>
    private async Task<IQueryable<ReadingListItem>> GetVisibleItemsAsync(int readingListId, int userId, CancellationToken ct)
    {
        return (await GetVisibleItemsAsync(userId, ct)).Where(rli => rli.ReadingListId == readingListId);
    }

    private async Task<IQueryable<ReadingListItem>> GetVisibleItemsAsync(int userId, CancellationToken ct)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct);

        return context.ReadingListItem
            .RestrictByLibrary(context.Library.GetUserLibraries(userId))
            .RestrictAgainstAgeRestriction(ageRating);
    }


    public void Remove(ReadingListItem item)
    {
        context.ReadingListItem.Remove(item);
    }

    public void BulkRemove(IEnumerable<ReadingListItem> items)
    {
        context.ReadingListItem.RemoveRange(items);
    }


    public async Task<PagedList<ReadingListDto>> GetReadingListDtosForUserAsync(int userId, bool includePromoted,
        UserParams userParams, bool sortByLastModified = true, CancellationToken ct = default)
    {
        var user = await context.AppUser.FirstAsync(u => u.Id == userId, ct);
        var query = context.ReadingList
            .Where(l => l.AppUserId == userId || (includePromoted &&  l.Promoted ))
            .RestrictAgainstAgeRestriction(user.GetAgeRestriction());

        query = sortByLastModified ? query.OrderByDescending(l => l.LastModified) : query.OrderBy(l => l.Title.ToLower());

       var finalQuery = query.ProjectTo<ReadingListDto>(mapper.ConfigurationProvider)
            .AsNoTracking();

       return await PagedList<ReadingListDto>.CreateAsync(finalQuery, userParams.PageNumber, userParams.PageSize, ct);
    }

    public async Task<PagedList<FilterOptionDto>> GetFilterOptionsAsync(int userId, string? query, IList<int>? ids, UserParams userParams,
        CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var normalized = query.ToNormalized();

        var lists = context.ReadingList
            .Where(l => l.AppUserId == userId || l.Promoted)
            .RestrictAgainstAgeRestriction(ageRating)
            .WhereIf(ids != null, l => EF.Parameter(ids!).Contains(l.Id))
            .WhereIf(ids == null && normalized.Length > 0, l => l.NormalizedTitle.Contains(normalized))
            .OrderBy(l => l.NormalizedTitle)
            .ThenBy(l => l.Id)
            .Select(l => new FilterOptionDto(l.Id.ToString(), l.Title));

        return await PagedList<FilterOptionDto>.CreateAsync(lists, userParams, ct);
    }

    public async Task<PagedList<FilterOptionDto>> GetTagFilterOptionsAsync(int userId, string? query, IList<int>? ids, UserParams userParams,
        CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var normalized = query.ToNormalized();

        var visibleTagIds = context.ReadingList
            .Where(l => l.AppUserId == userId || l.Promoted)
            .RestrictAgainstAgeRestriction(ageRating)
            .SelectMany(l => l.Tags)
            .Select(t => t.Id);

        var tags = context.ReadingListTag
            .Where(t => visibleTagIds.Contains(t.Id))
            .WhereIf(ids != null, t => EF.Parameter(ids!).Contains(t.Id))
            .WhereIf(ids == null && normalized.Length > 0, t => t.NormalizedTitle.Contains(normalized))
            .OrderBy(t => t.NormalizedTitle)
            .ThenBy(t => t.Id)
            .Select(t => new FilterOptionDto(t.Id.ToString(), t.Title));

        return await PagedList<FilterOptionDto>.CreateAsync(tags, userParams, ct);
    }

    public async Task<PagedList<FilterOptionDto>> GetOwnerFilterOptionsAsync(int userId, string? query, IList<int>? ids, UserParams userParams,
        CancellationToken ct = default)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var lowered = query?.Trim().ToLowerInvariant() ?? string.Empty;

        var visibleOwnerIds = context.ReadingList
            .Where(l => l.Promoted)
            .RestrictAgainstAgeRestriction(ageRating)
            .Select(l => l.AppUserId);

        var owners = context.AppUser
            .Where(u => u.Id == userId || visibleOwnerIds.Contains(u.Id))
            .WhereIf(ids != null, u => ids!.Contains(u.Id))
            .WhereIf(ids == null && lowered.Length > 0, u => u.UserName!.ToLower().Contains(lowered))
            .OrderBy(u => u.UserName)
            .ThenBy(u => u.Id)
            .Select(u => new FilterOptionDto(u.Id.ToString(), u.UserName!));

        return await PagedList<FilterOptionDto>.CreateAsync(owners, userParams, ct);
    }

    public async Task<IEnumerable<ReadingListDto>> GetReadingListDtosForSeriesAndUserAsync(int userId, int seriesId,
        bool includePromoted, CancellationToken ct = default)
    {
        var user = await context.AppUser.FirstAsync(u => u.Id == userId, ct);

        var query = context.ReadingList
            .RestrictAgainstAgeRestriction(user.GetAgeRestriction())
            .Where(l => l.AppUserId == userId || (includePromoted && l.Promoted ))
            .Where(l => l.Items.Any(i => i.SeriesId == seriesId))
            .AsSplitQuery()
            .OrderBy(l => l.Title)
            .ProjectTo<ReadingListDto>(mapper.ConfigurationProvider)
            .AsNoTracking();

        return await query.ToListAsync(ct);
    }

    public async Task<IEnumerable<ReadingListDto>> GetReadingListDtosForChapterAndUserAsync(int userId, int chapterId,
        bool includePromoted, CancellationToken ct = default)
    {
        var ageRestriction = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);

        var query = context.ReadingList
            .Where(l => l.AppUserId == userId || (includePromoted && l.Promoted ))
            .RestrictAgainstAgeRestriction(ageRestriction)
            .Where(l => l.Items.Any(i => i.ChapterId == chapterId))
            .AsSplitQuery()
            .OrderBy(l => l.Title)
            .ProjectTo<ReadingListDto>(mapper.ConfigurationProvider)
            .AsNoTracking();

        return await query.ToListAsync(ct);
    }

    public async Task<ReadingList?> GetReadingListByIdAsync(int readingListId,
        ReadingListIncludes includes = ReadingListIncludes.None, CancellationToken ct = default)
    {
        return await context.ReadingList
            .Where(r => r.Id == readingListId)
            .Includes(includes)
            .Include(r => r.Items.OrderBy(item => item.Order))
            .AsSplitQuery()
            .SingleOrDefaultAsync(ct);
    }

    public async Task<bool> AnyUserReadingProgressAsync(int readingListId, int userId, CancellationToken ct = default)
    {
        // Since the list is already created, we can assume RBS doesn't need to apply
        var chapterIdsQuery = context.ReadingListItem
            .Where(s => s.ReadingListId == readingListId)
            .Select(s => s.ChapterId)
            .AsQueryable();

        return await context.AppUserProgresses
            .Where(p => chapterIdsQuery.Contains(p.ChapterId) && p.AppUserId == userId)
            .AsNoTracking()
            .AnyAsync(ct);
    }

    public async Task<ReadingListItemDto?> GetContinueReadingPoint(int readingListId, int userId,
        CancellationToken ct = default)
    {
        var userLibraries = context.Library.GetUserLibraries(userId);

        var query = context.ReadingListItem
            .Where(rli => rli.ReadingListId == readingListId)
            .Join(context.Chapter, rli => rli.ChapterId, chapter => chapter.Id, (rli, chapter) => new
                {
                    ReadingListItem = rli,
                    Chapter = chapter,
                    FileSize = context.MangaFile.Where(f => f.ChapterId == chapter.Id).Sum(f => (long?)f.Bytes) ?? 0
                })
            .Join(context.Volume, x => x.ReadingListItem.VolumeId, volume => volume.Id, (x, volume) => new
                {
                    x.ReadingListItem,
                    x.Chapter,
                    x.FileSize,
                    Volume = volume
                })
            .Join(context.Series, x => x.ReadingListItem.SeriesId, series => series.Id, (x, series) => new
                {
                    x.ReadingListItem,
                    x.Chapter,
                    x.Volume,
                    x.FileSize,
                    Series = series
                })
            .Where(x => userLibraries.Contains(x.Series.LibraryId))
            .GroupJoin(context.AppUserProgresses.Where(p => p.AppUserId == userId),
                x => x.ReadingListItem.ChapterId,
                progress => progress.ChapterId,
                (x, progressGroup) => new
                {
                    x.ReadingListItem,
                    x.Chapter,
                    x.Volume,
                    x.Series,
                    x.FileSize,
                    ProgressGroup = progressGroup
                })
            .SelectMany(
                x => x.ProgressGroup.DefaultIfEmpty(),
                (x, progress) => new
                {
                    x.ReadingListItem,
                    x.Chapter,
                    x.Volume,
                    x.Series,
                    x.FileSize,
                    Progress = progress,
                    PagesRead = progress != null ? progress.PagesRead : 0,
                    HasProgress = progress != null,
                    IsPartiallyRead = progress != null && progress.PagesRead > 0 && progress.PagesRead < x.Chapter.Pages,
                    IsUnread = progress == null || progress.PagesRead == 0
                })
            .OrderBy(x => x.ReadingListItem.Order);

        // First try to find a partially read item, then the first unread item
        var item = await query
            .OrderBy(x => x.IsPartiallyRead ? 0 : x.IsUnread ? 1 : 2)
            .ThenBy(x => x.ReadingListItem.Order)
            .FirstOrDefaultAsync(ct);


        if (item == null) return null;

        // Map to DTO
        var library = await context.Library
            .Where(l => l.Id == item.Series.LibraryId)
            .Select(l => new { l.Name, l.Type })
            .FirstAsync(ct);

        var dto = new ReadingListItemDto
        {
            Id = item.ReadingListItem.Id,
            ChapterId = item.ReadingListItem.ChapterId,
            Order = item.ReadingListItem.Order,
            SeriesId = item.ReadingListItem.SeriesId,
            SeriesName = item.Series.Name,
            SeriesSortName = item.Series.SortName,
            SeriesFormat = item.Series.Format,
            PagesTotal = item.Chapter.Pages,
            PagesRead = item.PagesRead,
            ChapterNumber = item.Chapter.Range,
            VolumeNumber = item.Volume.Name,
            LibraryId = item.Series.LibraryId,
            VolumeId = item.Volume.Id,
            ReadingListId = item.ReadingListItem.ReadingListId,
            ReleaseDate = item.Chapter.ReleaseDate,
            LibraryType = library.Type,
            ChapterTitleName = item.Chapter.TitleName,
            LibraryName = library.Name,
            FileSize = item.FileSize,
            Summary = item.Chapter.Summary,
            IsSpecial = item.Chapter.IsSpecial,
            LastReadingProgressUtc = item.Progress?.LastModifiedUtc
        };

        return dto;
    }

    public async Task<int> GetReadingListItemCountAsync(int readingListId, int userId, CancellationToken ct = default)
    {
        var items = await GetVisibleItemsAsync(readingListId, userId, ct);
        return await items.CountAsync(ct);
    }

    public async Task<long> GetFilesizeAsync(int readingListId, int userId, CancellationToken ct = default)
    {
        var ageRestriction = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var userLibraries = context.Library.GetUserLibraries(userId);

        return await context.ReadingList
            .Where(l => l.Id == readingListId && (l.AppUserId == userId || l.Promoted))
            .RestrictAgainstAgeRestriction(ageRestriction)
            .SelectMany(l => l.Items)
            .Where(i => userLibraries.Contains(i.Series.LibraryId))
            .SelectMany(i => i.Chapter.Files)
            .SumAsync(f => f.Bytes, ct);
    }

    public async Task<Dictionary<int, long>> GetFilesizesAsync(IList<int> readingListIds, int userId, CancellationToken ct = default)
    {
        var ageRestriction = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);
        var userLibraries = context.Library.GetUserLibraries(userId);

        return await readingListIds.BatchToDictionaryAsync(50, batch =>
            context.ReadingList
                .Where(l => batch.Contains(l.Id) && (l.AppUserId == userId || l.Promoted))
                .RestrictAgainstAgeRestriction(ageRestriction)
                .Select(l => new
                {
                    l.Id,
                    Bytes = l.Items
                        .Where(i => userLibraries.Contains(i.Series.LibraryId))
                        .SelectMany(i => i.Chapter.Files)
                        .Sum(f => f.Bytes)
                })
                .ToDictionaryAsync(
                    x => x.Id,
                    x => x.Bytes,
                    cancellationToken: ct));
    }


    public async Task<IList<ReadingListItemDto>> GetReadingListItemDtosByIdAsync(int readingListId, int userId,
        UserParams? userParams = null, CancellationToken ct = default)
    {
        var items = await GetVisibleItemsAsync(readingListId, userId, ct);

        var query = items
            .OrderBy(rli => rli.Order)
            .ProjectToWithProgress<ReadingListItem, ReadingListItemDto>(mapper, userId)
            .AsSplitQuery();

        if (userParams != null)
        {
            query = query
                .Skip((userParams.PageNumber - 1) * userParams.PageSize)
                .Take(userParams.PageSize);
        }

        return await query.ToListAsync(ct);
    }

    public async Task<ReadingListDto?> GetReadingListDtoByIdAsync(int readingListId, int userId,
        CancellationToken ct = default)
    {
        var user = await context.AppUser.FirstAsync(u => u.Id == userId, ct);

        return await context.ReadingList
            .Where(r => r.Id == readingListId && (r.AppUserId == userId || r.Promoted))
            .RestrictAgainstAgeRestriction(user.GetAgeRestriction())
            .ProjectTo<ReadingListDto>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(ct);
    }


    public async Task<ReadingListDto?> GetReadingListDtoByTitleAsync(int userId, string title,
        CancellationToken ct = default)
    {
        return await context.ReadingList
            .Where(r => r.Title.Equals(title) && r.AppUserId == userId)
            .ProjectTo<ReadingListDto>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IEnumerable<ReadingListItem>> GetReadingListItemsByIdAsync(int readingListId,
        CancellationToken ct = default)
    {
        return await context.ReadingListItem
            .Where(r => r.ReadingListId == readingListId)
            .OrderBy(r => r.Order)
            .ToListAsync(ct);
    }

    public async Task<IList<int>> GetReadingListChapterIdsAsync(int readingListId, int userId, CancellationToken ct = default)
    {
        var items = await GetVisibleItemsAsync(readingListId, userId, ct);

        return await items
            .OrderBy(rli => rli.Order)
            .Select(rli => rli.ChapterId)
            .ToListAsync(ct);
    }


    public async Task<Dictionary<int, List<int>>> GetSyncableReadingListsAsync(DateTime lastCheckThreshold, CancellationToken ct = default)
    {
        return await context.ReadingList
            .Where(rl =>
                rl.Provider == ReadingListProvider.Url
                && (!string.IsNullOrEmpty(rl.SourcePath) || !string.IsNullOrEmpty(rl.DownloadUrl)) // Source Path for GH, Download Url for ProAdd
                && (rl.LastSyncCheckUtc == null || rl.LastSyncCheckUtc < lastCheckThreshold))
            .GroupBy(rl => rl.AppUserId)
            .ToDictionaryAsync(g => g.Key, g => g.Select(rl => rl.Id).ToList(), ct);
    }

    public async Task<List<ReadingListTagDto>> GetAllReadingListTagDtosAsync(int userId, CancellationToken ct = default)
    {
        return await context.ReadingList
            .Where(r => r.AppUserId == userId || r.Promoted)
            .Include(r => r.Tags)
            .SelectMany(r => r.Tags)
            .Distinct()
            .ProjectTo<ReadingListTagDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }

    public async Task<PagedList<ReadingListDto>> GetBrowseReadingListDtos(int userId, FilterV3RequestDto request,
        UserParams userParams, CancellationToken ct = default)
    {
        var sort = request.Filter.Sort;
        var unreadItems = (await GetVisibleItemsAsync(userId, ct)).WhereUnread(userId);

        var query = (await FilteredReadingLists(userId, request, ct))
            .Sort(sort == null ? null : ReadingListFieldKeys.SortsByKey[sort.Field], unreadItems, sort?.IsAscending ?? true)
            .ApplyLimit(request.Filter.Limit)
            .AsNoTracking()
            .ProjectTo<ReadingListDto>(mapper.ConfigurationProvider);

        return await PagedList<ReadingListDto>.CreateAsync(query, userParams.PageNumber, userParams.PageSize, ct);
    }

    public async Task<int> GetFilterCountAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default)
    {
        return await (await FilteredReadingLists(userId, request, ct)).CountWithLimitAsync(request.Filter.Limit, ct);
    }

    public async Task<List<JumpKeyDto>> GetFilterJumpKeysAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default)
    {
        var sort = request.Filter.Sort;
        var unreadItems = (await GetVisibleItemsAsync(userId, ct)).WhereUnread(userId);

        return await (await FilteredReadingLists(userId, request, ct))
            .ToJumpKeysAsync(sort == null ? null : ReadingListFieldKeys.SortsByKey[sort.Field], unreadItems, sort?.IsAscending ?? true,
                request.Filter.Limit, ct);
    }

    /// <summary>
    /// The user's own and promoted lists matching the filter, within their age rating. Sort and limit are the caller's job
    /// </summary>
    private async Task<IQueryable<ReadingList>> FilteredReadingLists(int userId, FilterV3RequestDto request, CancellationToken ct)
    {
        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);

        return ReadingListFilterEngine.Apply(context.ReadingList.Where(r => r.AppUserId == userId || r.Promoted), request)
            .RestrictAgainstAgeRestriction(ageRating);
    }

    /// <summary>
    /// Matches a list by its source file name: SourcePath is the stem itself, or a path ending in "/stem".
    /// </summary>
    /// <param name="sourcePathStem"></param>
    /// <param name="userId"></param>
    /// <param name="provider"></param>
    /// <param name="includes"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    public async Task<ReadingList?> GetReadingListBySourcePathStemAsync(string sourcePathStem, int userId, ReadingListProvider provider,
        ReadingListIncludes includes = ReadingListIncludes.Items, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(sourcePathStem)) return null;

        var suffix = "/" + sourcePathStem;
        return await context.ReadingList
            .Includes(includes)
            .FirstOrDefaultAsync(x => x.SourcePath != null
                                      && x.AppUserId == userId
                                      && x.Provider == provider
                                      && (x.SourcePath == sourcePathStem || x.SourcePath.EndsWith(suffix)), ct);
    }

    public async Task<ReadingList?> GetRemoteReadingListBySourceAsync(string? repoPath, string? downloadUrl, int userId,
        ReadingListIncludes includes = ReadingListIncludes.Items, CancellationToken ct = default)
    {
        var query = context.ReadingList
            .Includes(includes)
            .Where(x => x.AppUserId == userId && x.Provider == ReadingListProvider.Url);

        if (!string.IsNullOrEmpty(repoPath))
        {
            return await query.FirstOrDefaultAsync(x => x.SourcePath == repoPath, ct);
        }

        if (!string.IsNullOrEmpty(downloadUrl))
        {
            return await query.FirstOrDefaultAsync(x => x.DownloadUrl == downloadUrl, ct);
        }

        return null;
    }

    public async Task<ColorScapeDto?> GetColorScapeAsync(int readingListId, CancellationToken ct = default)
    {
        return await context.ReadingList
            .Where(r => r.Id == readingListId && r.CoverImageFile != null)
            .Select(r => new ColorScapeDto(r.CoverImageFile!.PrimaryColor, r.CoverImageFile.SecondaryColor))
            .FirstOrDefaultAsync(ct);
    }
}
