using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.SeriesDetail;
using Kavita.Models.Entities.Enums;

namespace Kavita.API.Services;

public interface ISeriesService
{
    Task<SeriesDetailDto> GetSeriesDetail(int seriesId, int userId, CancellationToken ct = default);
    /// <exception cref="Kavita.Common.KavitaException">series-age-rating-below-issue when the age rating is below one of the series' chapters</exception>
    /// <param name="userId">The user making the edit, whose language the refusal is written in</param>
    Task<bool> UpdateSeriesMetadata(int userId, UpdateSeriesMetadataDto updateSeriesMetadataDto, CancellationToken ct = default);
    /// <summary>
    /// Raises the series' age rating, even when locked, when a chapter is rated above it. The caller commits
    /// </summary>
    Task RaiseAgeRatingForChapter(int seriesId, AgeRating chapterRating, CancellationToken ct = default);
    Task<bool> DeleteMultipleSeries(IList<int> seriesIds, CancellationToken ct = default);
    Task<bool> UpdateRelatedSeries(UpdateRelatedSeriesDto dto, CancellationToken ct = default);
    Task<RelatedSeriesDto> GetRelatedSeries(int userId, int seriesId, CancellationToken ct = default);
    Task<NextExpectedChapterDto> GetEstimatedChapterCreationDate(int seriesId, int userId, CancellationToken ct = default);
    Task<PagedList<SeriesDto>> GetCurrentlyReading(int userId, int requestingUserId, UserParams userParams, CancellationToken ct = default);
    /// <summary>
    /// Rules that hide what <paramref name="userId"/> does not share, or <paramref name="requestingUserId"/> may not see.
    /// Send them as <see cref="FilterV3RequestDto.Scope"/>, so the requester's own filter cannot widen them
    /// </summary>
    Task<List<FilterRuleDto>> GetProfilePrivacyRules(int userId, int requestingUserId, CancellationToken ct = default);
    /// <summary>
    /// The request limited to what <paramref name="requestingUserId"/> may see of <paramref name="userId"/>'s profile. Use it for
    /// every filter run as another user: the repository's admin-only check sees only <paramref name="userId"/>
    /// </summary>
    /// <remarks>NOTE: I will be replacing this with the Visibility approach after I wrap filtering</remarks>
    /// <exception cref="Kavita.Common.KavitaException">smart-filter-invalid when a non-admin uses an admin-only field or sort on someone else's profile</exception>
    Task<FilterV3RequestDto> ScopeToProfile(int userId, int requestingUserId, FilterV3RequestDto request, CancellationToken ct = default);
}
