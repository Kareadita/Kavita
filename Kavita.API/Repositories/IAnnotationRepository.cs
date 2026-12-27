using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Annotations;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.DTOs.Reader;
using Kavita.Models.Entities.User;

namespace Kavita.API.Repositories;

public interface IAnnotationRepository
{
    void Attach(AppUserAnnotation annotation);
    void Update(AppUserAnnotation annotation);
    void Remove(AppUserAnnotation annotation);
    void Remove(IEnumerable<AppUserAnnotation> annotations);
    Task<AnnotationDto?> GetAnnotationDto(int id, CancellationToken ct = default);
    Task<AppUserAnnotation?> GetAnnotation(int id, CancellationToken ct = default);
    Task<IList<AppUserAnnotation>> GetAllAnnotations(CancellationToken ct = default);
    Task<IList<AppUserAnnotation>> GetAnnotations(int userId, IList<int> ids, CancellationToken ct = default);
    Task<IList<FullAnnotationDto>> GetFullAnnotationsByUserIdAsync(int userId, CancellationToken ct = default);
    Task<IList<FullAnnotationDto>> GetFullAnnotations(int userId, IList<int> annotationIds, CancellationToken ct = default);
    Task<PagedList<AnnotationDto>> GetAnnotationDtos(int userId, FilterV3RequestDto request, UserParams userParams, CancellationToken ct = default);
    /// <summary>
    /// The total <see cref="GetAnnotationDtos"/> gives for the same filter, without sorting or loading rows
    /// </summary>
    Task<int> GetFilterCountAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default);
    /// <summary>
    /// Where each date or owner's letter starts in the results of <see cref="GetAnnotationDtos"/>. Empty when sorted by color
    /// </summary>
    Task<List<JumpKeyDto>> GetFilterJumpKeysAsync(int userId, FilterV3RequestDto request, CancellationToken ct = default);
    /// <summary>
    /// The user and the users whose annotations they can see
    /// </summary>
    Task<PagedList<FilterOptionDto>> GetOwnerFilterOptionsAsync(int userId, string? query, IList<int>? ids, UserParams userParams, CancellationToken ct = default);
    /// <summary>
    /// Series holding an annotation the user can see
    /// </summary>
    Task<PagedList<FilterOptionDto>> GetSeriesFilterOptionsAsync(int userId, string? query, IList<int>? ids, UserParams userParams, CancellationToken ct = default);
    Task<List<SeriesDto>> GetSeriesWithAnnotations(int userId, CancellationToken ct = default);
}
