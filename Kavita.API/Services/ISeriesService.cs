using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.SeriesDetail;

namespace Kavita.API.Services;

public interface ISeriesService
{
    Task<SeriesDetailDto> GetSeriesDetail(int seriesId, int userId, CancellationToken ct = default);
    Task<bool> UpdateSeriesMetadata(UpdateSeriesMetadataDto updateSeriesMetadataDto, CancellationToken ct = default);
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
}
