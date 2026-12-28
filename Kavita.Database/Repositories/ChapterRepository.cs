using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kavita.API.Repositories;
using Kavita.Common;
using Kavita.Common.Extensions;
using Kavita.Common.Helpers;
using Kavita.Database.Extensions;
using Kavita.Database.Extensions.Filters;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.Constants;
using Kavita.Models.DTOs;
using Kavita.Models.Metadata;
using Kavita.Models.DTOs.KavitaPlus.Scrobble;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.DTOs.Metadata;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.DTOs.SeriesDetail;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Metadata;
using Kavita.Models.Extensions;
using Kavita.Models.Reading;
using Kavita.Models.DTOs.Theme;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Repositories;


public class ChapterRepository(DataContext context, IMapper mapper) : IChapterRepository
{
    public void Update(Chapter chapter)
    {
        context.Entry(chapter).State = EntityState.Modified;
    }

    public void Remove(Chapter chapter)
    {
        context.Chapter.Remove(chapter);
    }

    public void Remove(IList<Chapter> chapters)
    {
        context.Chapter.RemoveRange(chapters);
    }

    public async Task MoveUserDataAsync(int fromChapterId, int toChapterId, int toVolumeId, CancellationToken ct = default)
    {
        var progress = await context.AppUserProgresses.AsNoTracking()
            .Where(p => p.ChapterId == fromChapterId || p.ChapterId == toChapterId)
            .Select(p => new { p.Id, p.AppUserId, p.ChapterId, p.PagesRead })
            .ToListAsync(ct);
        var progressLosers = progress
            .GroupBy(p => p.AppUserId)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g.OrderByDescending(p => p.PagesRead).ThenBy(p => p.ChapterId == fromChapterId).Skip(1))
            .Select(p => p.Id)
            .ToList();
        await context.AppUserProgresses.Where(p => progressLosers.Contains(p.Id)).ExecuteDeleteAsync(ct);
        await context.AppUserProgresses.Where(p => p.ChapterId == fromChapterId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.ChapterId, toChapterId), ct);

        var ratings = await context.AppUserChapterRating.AsNoTracking()
            .Where(r => r.ChapterId == fromChapterId || r.ChapterId == toChapterId)
            .Select(r => new { r.Id, r.AppUserId, r.LastModifiedUtc })
            .ToListAsync(ct);
        var ratingLosers = ratings
            .GroupBy(r => r.AppUserId)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g.OrderByDescending(r => r.LastModifiedUtc).Skip(1))
            .Select(r => r.Id)
            .ToList();
        await context.AppUserChapterRating.Where(r => ratingLosers.Contains(r.Id)).ExecuteDeleteAsync(ct);
        await context.AppUserChapterRating.Where(r => r.ChapterId == fromChapterId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ChapterId, toChapterId), ct);

        await context.AppUserBookmark
            .Where(b => b.ChapterId == fromChapterId && context.AppUserBookmark
                .Any(o => o.ChapterId == toChapterId && o.AppUserId == b.AppUserId && o.Page == b.Page && o.ImageOffset == b.ImageOffset))
            .ExecuteDeleteAsync(ct);
        await context.AppUserBookmark.Where(b => b.ChapterId == fromChapterId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.ChapterId, toChapterId).SetProperty(b => b.VolumeId, toVolumeId), ct);

        await context.ReadingListItem
            .Where(i => i.ChapterId == fromChapterId && context.ReadingListItem
                .Any(o => o.ChapterId == toChapterId && o.ReadingListId == i.ReadingListId))
            .ExecuteDeleteAsync(ct);
        await context.ReadingListItem.Where(i => i.ChapterId == fromChapterId)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.ChapterId, toChapterId).SetProperty(i => i.VolumeId, toVolumeId), ct);

        await context.AppUserAnnotation.Where(a => a.ChapterId == fromChapterId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.ChapterId, toChapterId).SetProperty(a => a.VolumeId, toVolumeId), ct);
        await context.AppUserTableOfContent.Where(t => t.ChapterId == fromChapterId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ChapterId, toChapterId).SetProperty(t => t.VolumeId, toVolumeId), ct);
        await context.AppUserReadingSessionActivityData.Where(d => d.ChapterId == fromChapterId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.ChapterId, toChapterId).SetProperty(d => d.VolumeId, toVolumeId), ct);

        await context.ReadingListRemapRule.Where(r => r.ChapterId == fromChapterId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ChapterId, toChapterId).SetProperty(r => r.VolumeId, toVolumeId), ct);

        await context.ScrobbleEvent.Where(e => e.ChapterId == fromChapterId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.ChapterId, toChapterId), ct);
        await context.ScrobbleError.Where(e => e.ChapterId == fromChapterId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.ChapterId, toChapterId), ct);

        await context.ScrobbleRuleHistory
            .Where(h => h.ChapterId == fromChapterId && context.ScrobbleRuleHistory
                .Any(o => o.ChapterId == toChapterId && o.AppUserId == h.AppUserId && o.Provider == h.Provider
                          && o.RuleKind == h.RuleKind && o.SeriesId == h.SeriesId))
            .ExecuteDeleteAsync(ct);
        await context.ScrobbleRuleHistory.Where(h => h.ChapterId == fromChapterId)
            .ExecuteUpdateAsync(s => s.SetProperty(h => h.ChapterId, toChapterId), ct);
    }

    public async Task<IList<Chapter>> GetChaptersByIdsAsync(IList<int> chapterIds,
        ChapterIncludes includes = ChapterIncludes.None, CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => chapterIds.Contains(c.Id))
            .Includes(includes)
            .AsSplitQuery()
            .ToListAsync(ct);
    }

    /// <summary>
    /// Populates a partial IChapterInfoDto
    /// </summary>
    /// <returns></returns>
    public async Task<IChapterInfoDto?> GetChapterInfoDtoAsync(int chapterId, CancellationToken ct = default)
    {
        var data = await context.Chapter
            .Where(c => c.Id == chapterId)
            .Join(context.Volume, c => c.VolumeId, v => v.Id, (chapter, volume) => new
            {
                ChapterNumber = chapter.MinNumber,
                VolumeNumber = volume.Name,
                VolumeId = volume.Id,
                chapter.IsSpecial,
                chapter.TitleName,
                volume.SeriesId,
                chapter.Pages,
            })
            .Join(context.Series, data => data.SeriesId, series => series.Id, (data, series) => new
            {
                data.ChapterNumber,
                data.VolumeNumber,
                data.VolumeId,
                data.IsSpecial,
                data.SeriesId,
                data.Pages,
                data.TitleName,
                SeriesFormat = series.Format,
                SeriesName = series.Name,
                series.LibraryId,
                LibraryType = series.Library.Type,
                SeriesPublicationStatus = (PublicationStatus?) series.Metadata.PublicationStatus
            })
            .AsNoTracking()
            .AsSplitQuery()
            .SingleOrDefaultAsync(ct);

        if (data == null) return null;

        return new ChapterInfoDto
        {
            // Use at most 5 decimal points
            ChapterNumber = data.ChapterNumber.ToString("0.#####", CultureInfo.InvariantCulture),
            VolumeNumber = data.VolumeNumber + string.Empty,
            VolumeId = data.VolumeId,
            IsSpecial = data.IsSpecial,
            SeriesId = data.SeriesId,
            SeriesFormat = data.SeriesFormat,
            SeriesName = data.SeriesName,
            LibraryId = data.LibraryId,
            Pages = data.Pages,
            ChapterTitle = data.TitleName,
            LibraryType = data.LibraryType,
            SeriesPublicationStatus = data.SeriesPublicationStatus
        };
    }

    public Task<int> GetChapterTotalPagesAsync(int chapterId, CancellationToken ct = default)
    {
        return context.Chapter
            .Where(c => c.Id == chapterId)
            .Select(c => c.Pages)
            .FirstOrDefaultAsync(ct);
    }
    public async Task<ChapterDto?> GetChapterDtoAsync(int chapterId, int userId, CancellationToken ct = default)
    {
        var chapter = await context.Chapter
            .Includes(ChapterIncludes.Files | ChapterIncludes.People)
            .ProjectToWithProgress<Chapter, ChapterDto>(mapper, userId)
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == chapterId, ct);

        return chapter;
    }


    /// <summary>
    /// Returns non-tracked files for a given chapterId
    /// </summary>
    /// <param name="chapterId"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    public async Task<IList<MangaFile>> GetFilesForChapterAsync(int chapterId, CancellationToken ct = default)
    {
        return await context.MangaFile
            .Where(c => chapterId == c.ChapterId)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    /// <summary>
    /// Returns a Chapter for an id. Includes linked <see cref="MangaFile"/>s.
    /// </summary>
    /// <param name="chapterId"></param>
    /// <param name="includes"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    public async Task<Chapter?> GetChapterAsync(int chapterId, ChapterIncludes includes = ChapterIncludes.Files,
        CancellationToken ct = default)
    {
        return await context.Chapter
            .Includes(includes)
            .OrderBy(c => c.SortOrder)
            .FirstOrDefaultAsync(c => c.Id == chapterId, ct);
    }

    /// <summary>
    /// Returns Chapters for a volume id.
    /// </summary>
    /// <param name="volumeId"></param>
    /// <param name="includes"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    public async Task<IList<Chapter>> GetChaptersAsync(int volumeId, ChapterIncludes includes = ChapterIncludes.None,
        CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => c.VolumeId == volumeId)
            .Includes(includes)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(ct);
    }

    /// <summary>
    /// Returns the cover image for a chapter id.
    /// </summary>
    /// <param name="chapterId"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    public async Task<string?> GetChapterCoverImageAsync(int chapterId, CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => c.Id == chapterId)
            .Select(c => c.CoverImageFile!.FileName)
            .SingleOrDefaultAsync(ct);
    }

    /// <summary>
    /// Returns non-tracked files for a set of <paramref name="chapterIds"/>
    /// </summary>
    /// <param name="chapterIds">List of chapter Ids</param>
    /// <param name="ct"></param>
    /// <returns></returns>
    public async Task<IList<MangaFile>> GetFilesForChaptersAsync(IReadOnlyList<int> chapterIds,
        CancellationToken ct = default)
    {
        return await context.MangaFile
            .Where(c => chapterIds.Contains(c.ChapterId))
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task<long> GetFilesizeAsync(int chapterId, CancellationToken ct = default)
    {
        return await context.MangaFile
            .Where(c => c.ChapterId == chapterId)
            .SumAsync(c => c.Bytes, cancellationToken: ct);
    }

    public async Task<Dictionary<int, long>> GetFilesizesAsync(int userId, IList<int> chapterIds,
        CancellationToken ct = default)
    {
        var ageRestriction = await context.AppUser.GetUserAgeRestriction(userId, ct);
        var allowedLibraries = await context.Library.GetUserLibraries(userId).ToListAsync(ct);

        var filteredChapterIds = await context.Chapter
            .RestrictAgainstAgeRestriction(ageRestriction)
            .Where(c => allowedLibraries.Contains(c.Volume.Series.LibraryId))
            .Where(c => chapterIds.Contains(c.Id))
            .Select(c => c.Id)
            .ToListAsync(ct);

        return await filteredChapterIds.BatchToDictionaryAsync(50, batch =>
            context.MangaFile
                .Where(f => batch.Contains(f.ChapterId))
                .ToDictionaryAsync(f => f.ChapterId, f => f.Bytes, cancellationToken: ct));
    }

    /// <summary>
    /// Includes Volumes
    /// </summary>
    /// <param name="seriesId"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    public IQueryable<Chapter> GetChaptersForSeries(int seriesId, CancellationToken ct = default)
    {
        return context.Chapter
            .Where(c => c.Volume.SeriesId == seriesId)
            .OrderBy(c => c.SortOrder)
            .Include(c => c.Volume);
    }

    public async Task<IList<Chapter>> GetAllChaptersForSeriesAsync(int seriesId, ChapterIncludes includes = ChapterIncludes.None,
        CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => c.Volume.SeriesId == seriesId)
            .OrderBy(c => c.SortOrder)
            .Include(c => c.Volume)
            .Include(c => c.People)
            .ThenInclude(cp => cp.Person)
            .Includes(includes)
            .ToListAsync(ct);
    }

    public async Task<int> GetAverageUserRating(int chapterId, int userId, CancellationToken ct = default)
    {
        var ratings = await context.AppUserChapterRating
            .Where(r => r.ChapterId == chapterId && r.HasBeenRated)
            .ToListAsync(ct);

        if (ratings.Count == 0 || (ratings.Count == 1 && ratings[0].AppUserId == userId))
        {
            return 0;
        }

        var avg = ratings.Average(r => (int?) r.Rating);
        return avg.HasValue ? (int) (avg.Value * 20) : 0;
    }

    public async Task<IList<UserReviewDto>> GetExternalChapterReviewDtos(int chapterId, CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => c.Id == chapterId)
            .SelectMany(c => c.ExternalReviews)
            // Don't use ProjectTo, it fails to map int to float (??)
            .Select(r => mapper.Map<UserReviewDto>(r))
            .ToListAsync(ct);
    }

    public async Task<IList<ExternalReview>> GetExternalChapterReview(int chapterId, CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => c.Id == chapterId)
            .SelectMany(c => c.ExternalReviews)
            .ToListAsync(ct);
    }

    public async Task<IList<RatingDto>> GetExternalChapterRatingDtos(int chapterId, CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => c.Id == chapterId)
            .SelectMany(c => c.ExternalRatings)
            .ProjectTo<RatingDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }

    public async Task<IList<ExternalRating>> GetExternalChapterRatings(int chapterId, CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => c.Id == chapterId)
            .SelectMany(c => c.ExternalRatings)
            .ToListAsync(ct);
    }

    public async Task<IList<int>> GetActiveReadingChapterIdsAsync(CancellationToken ct = default)
    {
        return await context.AppUserReadingSession
            .Where(s => s.IsActive)
            .SelectMany(s => s.ActivityData.Select(a => a.ChapterId))
            .Distinct()
            .ToListAsync(ct);
    }

    public async Task<IList<ReadingOrderChapter>> GetReadingOrderAsync(int seriesId, int userId, CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => c.Volume.SeriesId == seriesId)
            .ApplyDefaultChapterOrdering()
            .ProjectToWithProgress<Chapter, ReadingOrderChapter>(mapper, userId)
            .ToListAsync(ct);
    }

    public async Task<ChapterDto?> GetFirstChapterForSeriesAsync(int seriesId, int userId, CancellationToken ct = default)
    {
        // Get the chapter entity with proper ordering
        return await context.Chapter
            .Include(c => c.Volume)
            .Include(c => c.Files)
            .Where(c => c.Volume.SeriesId == seriesId)
            .ApplyDefaultChapterOrdering()
            .AsNoTracking()
            .ProjectToWithProgress<Chapter, ChapterDto>(mapper, userId)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<ChapterDto?> GetFirstChapterForVolumeAsync(int volumeId, int userId, CancellationToken ct = default)
    {
        // Get the chapter entity with proper ordering
        return await context.Chapter
            .Include(c => c.Volume)
            .Include(c => c.Files)
            .Where(c => c.Volume.Id == volumeId)
            .ApplyDefaultChapterOrdering()
            .AsNoTracking()
            .ProjectToWithProgress<Chapter, ChapterDto>(mapper, userId)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IList<ChapterDto>> GetChapterDtosAsync(IEnumerable<int> chapterIds, int userId,
        CancellationToken ct = default)
    {
        var chapterIdList = chapterIds.ToList();
        if (chapterIdList.Count == 0) return [];

        return await context.Chapter
            .Where(c => chapterIdList.Contains(c.Id))
            .ProjectToWithProgress<Chapter, ChapterDto>(mapper, userId)
            .ToListAsync(ct);
    }

    public async Task<(int VolumeId, int SeriesId, int LibraryId)?> GetParentIdsForChapter(int chapterId, CancellationToken ct = default)
    {
        var ids = await context.Chapter
            .Where(c => c.Id == chapterId)
            .Select(c => new { c.VolumeId, c.Volume.SeriesId, c.Volume.Series.LibraryId })
            .FirstOrDefaultAsync(ct);

        return ids == null ? null : (ids.VolumeId, ids.SeriesId, ids.LibraryId);
    }

    public Task<LibraryType?> GetLibraryTypeAsync(int chapterId, CancellationToken ct = default)
    {
        return context.Chapter
            .Where(c => c.Id == chapterId)
            .Select(c => (LibraryType?) c.Volume.Series.Library.Type)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<int?> GetSeriesIdForChapter(int chapterId, CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(chp => chp.Id == chapterId)
            .Select(chp => chp.Volume.SeriesId)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<HighestRatedChapter?> GetHighestRatedChapterAsync(int seriesId, CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => c.Volume.SeriesId == seriesId)
            .OrderByDescending(c => c.AgeRating)
            .Select(c => new HighestRatedChapter(c.AgeRating, c.Range, c.TitleName, c.IsSpecial, c.Volume.Name,
                c.Volume.Series.Format, c.Volume.Series.Library.Type))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PagedList<StandaloneChapterDto>> GetChapterDtoForFilterAsync(int userId, UserParams userParams,
        FilterV3RequestDto request, QueryContext queryContext = QueryContext.None, CancellationToken ct = default)
    {
        var ordered = SortAndLimit(await FilteredChapters(userId, request, queryContext, ct), userId, request);

        return await PagedList<StandaloneChapterDto>.CreateByIdAsync(ordered, c => c.Id,
            pageIds => context.Chapter
                .AsNoTracking()
                .Where(c => EF.Parameter(pageIds).Contains(c.Id))
                .ProjectToWithProgress<Chapter, StandaloneChapterDto>(mapper.ConfigurationProvider, userId),
            c => c.Id, userParams, ct);
    }

    public async Task<int> GetFilterCountAsync(int userId, FilterV3RequestDto request, QueryContext queryContext = QueryContext.None,
        CancellationToken ct = default)
    {
        return await (await FilteredChapters(userId, request, queryContext, ct)).CountWithLimitAsync(request.Filter.Limit, ct);
    }

    public async Task<List<JumpKeyDto>> GetFilterJumpKeysAsync(int userId, FilterV3RequestDto request, QueryContext queryContext = QueryContext.None,
        CancellationToken ct = default)
    {
        var filtered = await FilteredChapters(userId, request, queryContext, ct);

        return await filtered.ToJumpKeysAsync(userId, SortFieldOf(request), request.Filter.Sort?.IsAscending ?? true, request.Filter.Limit, ct);
    }

    public async Task<List<int>> GetReadingListFilterIdsAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default)
    {
        if (!FilterV3Validator.IsWithinReadingLists(request.Filter, request.Scope))
        {
            throw new KavitaException("smart-filter-invalid");
        }

        return await SortAndLimit(await FilteredChapters(userId, request, QueryContext.None, ct), userId, request)
            .Select(c => c.Id)
            .ToListAsync(ct);
    }

    public async Task<List<VolumeGroupDto>> GetFilterVolumeGroupsAsync(int userId, FilterV3RequestDto request, QueryContext queryContext = QueryContext.None,
        CancellationToken ct = default)
    {
        var volumes = SortAndLimit(await FilteredChapters(userId, request, queryContext, ct), userId, request)
            .Select(c => new
            {
                c.VolumeId,
                CanGroup = c.Volume.MinNumber != ParserConstants.LooseLeafVolumeNumber && c.Volume.MinNumber != ParserConstants.SpecialVolumeNumber,
            })
            .AsAsyncEnumerable();

        var groups = new List<VolumeGroupDto>();
        var position = 0;
        var start = 0;
        int? current = null;

        await foreach (var volume in volumes.WithCancellation(ct))
        {
            if (!volume.CanGroup || volume.VolumeId != current)
            {
                AddGroup();
                start = position;
                current = volume.CanGroup ? volume.VolumeId : null;
            }

            position++;
        }

        AddGroup();

        return groups;

        void AddGroup()
        {
            if (position - start > 1)
            {
                groups.Add(new VolumeGroupDto(start, position - start));
            }
        }
    }

    private static IQueryable<Chapter> SortAndLimit(IQueryable<Chapter> filtered, int userId, FilterV3RequestDto request)
    {
        return filtered
            .Sort(userId, SortFieldOf(request), request.Filter.Sort?.IsAscending ?? true,
                FilterV3Validator.OrderingReadingListId(request.Filter, request.Scope), request.Seed)
            .ApplyLimit(request.Filter.Limit);
    }

    private static ChapterSortField SortFieldOf(FilterV3RequestDto request)
    {
        if (request.Filter.Sort != null) return ChapterFieldKeys.SortsByKey[request.Filter.Sort.Field];

        return FilterV3Validator.OrderingReadingListId(request.Filter, request.Scope) == null ? ChapterSortField.Number : ChapterSortField.ReadingListOrder;
    }

    /// <summary>
    /// Chapters matching the filter that the user can see. Sort and limit are the caller's job
    /// </summary>
    private async Task<IQueryable<Chapter>> FilteredChapters(int userId, FilterV3RequestDto request, QueryContext queryContext,
        CancellationToken ct)
    {
        if (FilterV3Validator.UsesAdminOnly(request.Filter, request.Scope)
            && !await context.UserRoles.AnyAsync(ur => ur.UserId == userId && ur.Role.Name == PolicyConstants.AdminRole, ct))
        {
            throw new KavitaException("smart-filter-invalid");
        }

        var ageRating = await context.AppUser.GetUserAgeRestriction(userId, ct: ct);

        return ChapterFilterEngine.Apply(context.Chapter, request, context, userId)
            .RestrictByLibrary(context.Library.GetUserLibraries(userId, queryContext))
            .RestrictAgainstAgeRestriction(ageRating);
    }

    public async Task<IEnumerable<int>> GetChapterIdsInSeries(int seriesId, IEnumerable<int> chapterIds, CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => c.Volume.SeriesId == seriesId && chapterIds.Contains(c.Id))
            .Select(chp => chp.Id)
            .ToListAsync(ct);
    }

    public Task<MetadataProvider?> GetEffectiveMetadataProviderAsync(int chapterId, CancellationToken ct = default)
    {
        return context.Chapter
            .Where(c => c.Id == chapterId)
            .Select(c => c.Volume.Series)
            .Select(s => (MetadataProvider?)(s.MetadataProviderOverride ?? s.Library.MetadataProvider))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<KoboRecommendationResponseDto> GetKoboRecommendationAsync(int userId, int chapterId, CancellationToken ct = default)
    {
        const int maxRecommendationCount = 25;

        var seriesId = await GetSeriesIdForChapter(chapterId, ct);
        var syncPreferences = await context.AppUserPreferences.Where(p => p.AppUserId == userId)
            .Select(p => p.KoboSyncPreferences)
            .FirstAsync(ct);
        // Kobo only displays non-owned recommendations. We require a collection to add them to later
        if (!syncPreferences.HasManagedCollection)
        {
            return KoboRecommendationResponseDto.Empty;
        }

        var ageRestriction = await context.AppUser.GetUserAgeRestriction(userId, ct);

        var chapterIds = await context.ExternalRecommendation
            .Where(r => r.ExternalSeriesMetadatas.Any(sm => sm.SeriesId == seriesId))
            .Where(r => r.SeriesId != null)
            .Select(r => r.SeriesId)
            .Distinct()
            .Select(s => context.Chapter
                .Where(c => c.Volume.SeriesId == s)
                .OrderBy(c => c.Volume.MinNumber == ParserConstants.LooseLeafVolumeNumber ||
                              c.Volume.MinNumber == ParserConstants.SpecialVolumeNumber ? 1 : 0)
                .ThenBy(c => c.Volume.MinNumber == ParserConstants.SpecialVolumeNumber ? 1 : 0)
                .ThenBy(c => c.IsSpecial ? 1 : 0)
                .ThenBy(c => c.Volume.MinNumber)
                .ThenBy(c => c.SortOrder)
                .First())
            .Take(maxRecommendationCount)
            .RestrictByLibrary(context.Library.GetUserLibraries(userId))
            .RestrictAgainstAgeRestriction(ageRestriction)
            .Select(c => c.Id)
            .ToListAsync(ct);

        var chapters = await context.Chapter
            .Where(c => chapterIds.Contains(c.Id))
            .ProjectTo<KoboBookRecommendationDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);

        return new KoboRecommendationResponseDto
        {
            CurrentPageIndex = 0,
            ItemCount = chapters.Count,
            ItemsPerPage = maxRecommendationCount,
            TotalItemCount = chapters.Count,
            TotalPageCount = 1,
            VersionCode = 2,
            Items = [.. chapters.Select(r => new KoboBookWrapperDto<KoboBookRecommendationDto> { Book = r })]
        };
    }

    public Task<List<KoboReviewDto>> GetKoboExternalReviewsAsync(int chapterId, CancellationToken ct = default)
    {
        return context.ExternalReview
            .Where(r => r.ChapterId == chapterId)
            .ProjectTo<KoboReviewDto>(mapper.ConfigurationProvider)
            .ToListAsync(ct);
    }

    public async Task<IList<Chapter>> GetChaptersByExternalIdsAsync(IList<int> kavitaIds, IList<string> comicVineIds,
        IList<long> metronIds, IList<int> libraryIds, CancellationToken ct = default)
    {
        if (comicVineIds.Count == 0 && metronIds.Count == 0 && kavitaIds.Count == 0) return [];

        var results = new List<Chapter>();
        const int chunkSize = 500;

        foreach (var batch in kavitaIds.Chunk(chunkSize))
        {
            var batchList = batch.ToList();
            results.AddRange(await BaseQuery()
                .Where(c => batchList.Contains(c.Id))
                .ToListAsync(ct));
        }

        foreach (var batch in comicVineIds.Chunk(chunkSize))
        {
            var batchList = batch.ToList();
            results.AddRange(await BaseQuery()
                .Where(c => c.ComicVineId != null && batchList.Contains(c.ComicVineId))
                .ToListAsync(ct));
        }

        foreach (var batch in metronIds.Chunk(chunkSize))
        {
            var batchList = batch.ToList();
            results.AddRange(await BaseQuery()
                .Where(c => c.MetronId > 0 && batchList.Contains(c.MetronId))
                .ToListAsync(ct));
        }

        // Dedupe as a chapter could match on multiple providers
        return results.DistinctBy(c => c.Id).ToList();

        IQueryable<Chapter> BaseQuery() => context.Chapter
            .Include(c => c.Volume)
            .ThenInclude(v => v.Series)
            .Where(c => libraryIds.Contains(c.Volume.Series.LibraryId));
    }

    public async Task<IList<Chapter>> GetChaptersByAlternateSeriesAsync(IList<string> normalizedNames, IList<int> libraryIds, CancellationToken ct = default)
    {
        if (normalizedNames.Count == 0) return [];

        // AlternateSeries is rare and not normalized in the DB, so fetch all non-empty ones and filter in-memory
        var chapters = await context.Chapter
            .Include(c => c.Volume)
            .ThenInclude(v => v.Series)
            .Where(c => libraryIds.Contains(c.Volume.Series.LibraryId))
            .Where(c => c.AlternateSeries != null && c.AlternateSeries != string.Empty)
            .ToListAsync(ct);

        var normalizedSet = new HashSet<string>(normalizedNames);
        return chapters
            .Where(c => normalizedSet.Contains(c.AlternateSeries.ToNormalized()))
            .ToList();
    }

    public Task<List<Chapter>> GetChaptersForReadStatusTransitionRuleAsync(int userId, ReadStatusTransitionRule rule, CancellationToken ct = default)
    {
        if (!rule.Enabled || rule.Days <= 0) return Task.FromResult(new List<Chapter>());

        var cutoffDate = DateTime.UtcNow.AddDays(-rule.Days);
        var excludedStatuses = rule.ExcludedPublicationStatus;

        var chapterProgressStats = context.AppUserProgresses
            .Where(p => p.AppUserId == userId && p.PagesRead > 0)
            .GroupBy(p => p.ChapterId)
            .Select(g => new
            {
                ChapterId = g.Key,
                LastProgressUtc = g.Max(p => p.LastModifiedUtc)
            });

        return context.Chapter
            .Join(chapterProgressStats,
                c => c.Id,
                cp => cp.ChapterId,
                (c, cp) => new { Chapter = c, cp.LastProgressUtc })
            .Where(x => x.LastProgressUtc < cutoffDate)
            .Select(x => x.Chapter)
            .Include(c => c.Volume)
            .ThenInclude(v => v.Series)
            .ThenInclude(s => s.Library)
            .Include(c => c.Volume)
            .ThenInclude(v => v.Series)
            .ThenInclude(s => s.ExternalSeriesMetadata)
            .Include(c => c.Volume)
            .ThenInclude(v => v.Series)
            .ThenInclude(s => s.Metadata)
            .ToListAsync(ct);
    }

    public async Task<ColorScapeDto?> GetColorScapeAsync(int chapterId, CancellationToken ct = default)
    {
        return await context.Chapter
            .Where(c => c.Id == chapterId && c.CoverImageFile != null)
            .Select(c => new ColorScapeDto(c.CoverImageFile!.PrimaryColor, c.CoverImageFile.SecondaryColor))
            .FirstOrDefaultAsync(ct);
    }
}
