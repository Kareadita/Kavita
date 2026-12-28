using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Common;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.Metadata;
using Kavita.Models.DTOs.KavitaPlus.Scrobble;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.DTOs.SeriesDetail;
using Kavita.Models.DTOs.Theme;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Metadata;
using Kavita.Models.Reading;

namespace Kavita.API.Repositories;

[Flags]
public enum ChapterIncludes
{
    None = 1 << 0,
    Volumes = 1 << 1,
    Files = 1 << 2,
    People = 1 << 3,
    Genres = 1 << 4,
    Tags = 1 << 5,
    ExternalReviews = 1 << 6,
    ExternalRatings = 1 << 7,
    CoverImageFile = 1 << 8,
}

public interface IChapterRepository
{
    void Update(Chapter chapter);
    void Remove(Chapter chapter);
    void Remove(IList<Chapter> chapters);
    /// <summary>
    /// Moves every user's progress, rating, bookmarks, reading list items, annotations, table of contents entries and
    /// reading history from one chapter to another, before the first is deleted. Where a user has progress or a rating on
    /// both, the one with more pages read or the newer rating is kept. Runs immediately, outside the unit of work
    /// </summary>
    Task MoveUserDataAsync(int fromChapterId, int toChapterId, int toVolumeId, CancellationToken ct = default);
    Task<IList<Chapter>> GetChaptersByIdsAsync(IList<int> chapterIds, ChapterIncludes includes = ChapterIncludes.None, CancellationToken ct = default);
    Task<IChapterInfoDto?> GetChapterInfoDtoAsync(int chapterId, CancellationToken ct = default);
    Task<int> GetChapterTotalPagesAsync(int chapterId, CancellationToken ct = default);
    Task<Chapter?> GetChapterAsync(int chapterId, ChapterIncludes includes = ChapterIncludes.Files, CancellationToken ct = default);
    Task<ChapterDto?> GetChapterDtoAsync(int chapterId, int userId, CancellationToken ct = default);
    Task<IList<MangaFile>> GetFilesForChapterAsync(int chapterId, CancellationToken ct = default);
    Task<IList<Chapter>> GetChaptersAsync(int volumeId, ChapterIncludes includes = ChapterIncludes.None, CancellationToken ct = default);
    Task<IList<MangaFile>> GetFilesForChaptersAsync(IReadOnlyList<int> chapterIds, CancellationToken ct = default);
    Task<long> GetFilesizeAsync(int chapterId, CancellationToken ct = default);
    Task<Dictionary<int, long>> GetFilesizesAsync(int userId, IList<int> chapterIds, CancellationToken ct = default);
    Task<string?> GetChapterCoverImageAsync(int chapterId, CancellationToken ct = default);
    IQueryable<Chapter> GetChaptersForSeries(int seriesId, CancellationToken ct = default);
    Task<IList<Chapter>> GetAllChaptersForSeriesAsync(int seriesId, ChapterIncludes includes = ChapterIncludes.None,
        CancellationToken ct = default);
    Task<int> GetAverageUserRating(int chapterId, int userId, CancellationToken ct = default);
    Task<IList<UserReviewDto>> GetExternalChapterReviewDtos(int chapterId, CancellationToken ct = default);
    Task<IList<ExternalReview>> GetExternalChapterReview(int chapterId, CancellationToken ct = default);
    Task<IList<RatingDto>> GetExternalChapterRatingDtos(int chapterId, CancellationToken ct = default);
    Task<IList<ExternalRating>> GetExternalChapterRatings(int chapterId, CancellationToken ct = default);
    /// <summary>
    /// Every chapter of the series in reading order (volumes, loose chapters, specials) with the user's progress
    /// </summary>
    Task<IList<ReadingOrderChapter>> GetReadingOrderAsync(int seriesId, int userId, CancellationToken ct = default);
    /// <summary>
    /// Chapter ids referenced by currently active reading sessions. These chapters are
    /// being read right now, so their page cache must not be wiped by maintenance jobs.
    /// </summary>
    Task<IList<int>> GetActiveReadingChapterIdsAsync(CancellationToken ct = default);
    Task<ChapterDto?> GetFirstChapterForSeriesAsync(int seriesId, int userId, CancellationToken ct = default);
    Task<ChapterDto?> GetFirstChapterForVolumeAsync(int volumeId, int userId, CancellationToken ct = default);
    Task<IList<ChapterDto>> GetChapterDtosAsync(IEnumerable<int> chapterIds, int userId, CancellationToken ct = default);
    Task<int?> GetSeriesIdForChapter(int chapterId, CancellationToken ct = default);
    /// <returns>Null when the series has no chapters</returns>
    Task<HighestRatedChapter?> GetHighestRatedChapterAsync(int seriesId, CancellationToken ct = default);
    /// <summary>
    /// Chapters matching a v3 Chapter filter, limited to the user's libraries and age rating
    /// </summary>
    /// <exception cref="KavitaException">The filter is invalid or too large. The message is a localization key</exception>
    Task<PagedList<StandaloneChapterDto>> GetChapterDtoForFilterAsync(int userId, UserParams userParams, FilterV3RequestDto request,
        QueryContext queryContext = QueryContext.None, CancellationToken ct = default);
    /// <summary>
    /// The total <see cref="GetChapterDtoForFilterAsync"/> gives for the same filter, without sorting or loading rows
    /// </summary>
    /// <exception cref="KavitaException">The filter is invalid or too large. The message is a localization key</exception>
    Task<int> GetFilterCountAsync(int userId, FilterV3RequestDto request, QueryContext queryContext = QueryContext.None, CancellationToken ct = default);
    /// <summary>
    /// Where each letter of the series names, or each release year, starts in <see cref="GetChapterDtoForFilterAsync"/>.
    /// Empty when the filter sorts by anything else
    /// </summary>
    /// <exception cref="KavitaException">The filter is invalid or too large. The message is a localization key</exception>
    Task<List<JumpKeyDto>> GetFilterJumpKeysAsync(int userId, FilterV3RequestDto request, QueryContext queryContext = QueryContext.None, CancellationToken ct = default);
    /// <summary>
    /// Ids of every match, in the filter's order. The filter has to name a reading list, which keeps the answer small
    /// </summary>
    /// <exception cref="KavitaException">The filter is invalid, too large or names no reading list. The message is a localization key</exception>
    Task<List<int>> GetReadingListFilterIdsAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default);
    /// <summary>
    /// Where <see cref="GetChapterDtoForFilterAsync"/> has two or more neighbours of the same volume. Loose chapters and specials are never grouped
    /// </summary>
    /// <exception cref="KavitaException">The filter is invalid or too large. The message is a localization key</exception>
    Task<List<VolumeGroupDto>> GetFilterVolumeGroupsAsync(int userId, FilterV3RequestDto request, QueryContext queryContext = QueryContext.None, CancellationToken ct = default);
    Task<(int VolumeId, int SeriesId, int LibraryId)?> GetParentIdsForChapter(int chapterId, CancellationToken ct = default);
    Task<LibraryType?> GetLibraryTypeAsync(int chapterId, CancellationToken ct = default);
    Task<IEnumerable<int>> GetChapterIdsInSeries(int seriesId, IEnumerable<int> chapterIds, CancellationToken ct = default);
    Task<MetadataProvider?> GetEffectiveMetadataProviderAsync(int chapterId, CancellationToken ct = default);
    /// <summary>
    /// Returns recommendations for a chapter. These are the first chapters for the recommended series
    /// </summary>
    /// <param name="userId"></param>
    /// <param name="chapterId"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    Task<KoboRecommendationResponseDto> GetKoboRecommendationAsync(int userId, int chapterId, CancellationToken ct = default);
    Task<List<KoboReviewDto>> GetKoboExternalReviewsAsync(int chapterId, CancellationToken ct = default);

    /// <summary>
    /// Fetches chapters matching by ComicVineId or MetronId, with Volume and Series included.
    /// If KavitaIds are passed, will prioritize over CV/Metron.
    /// </summary>
    Task<IList<Chapter>> GetChaptersByExternalIdsAsync(IList<int> kavitaIds, IList<string> comicVineIds, IList<long> metronIds, IList<int> libraryIds, CancellationToken ct = default);

    /// <summary>
    /// Fetches chapters that have a non-empty AlternateSeries field from the specified libraries
    /// </summary>
    Task<IList<Chapter>> GetChaptersByAlternateSeriesAsync(IList<string> normalizedNames, IList<int> libraryIds, CancellationToken ct = default);

    Task<List<Chapter>> GetChaptersForReadStatusTransitionRuleAsync(int userId, ReadStatusTransitionRule rule, CancellationToken ct = default);
    Task<ColorScapeDto?> GetColorScapeAsync(int chapterId, CancellationToken ct = default);
}
