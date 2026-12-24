using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Repositories;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.DTOs.JumpBar;

namespace Kavita.API.Services;

public interface IFilterService
{
    /// <summary>
    /// Every filter field and sort per entity, labelled in the user's locale. Admin-only fields are left out for others, Kavita+ always sends
    /// </summary>
    Task<FieldCatalogueDto> GetCatalogue(int userId, bool isAdmin, CancellationToken ct = default);

    /// <summary>
    /// A page of the values a searched field can take, limited to what the field can match on series and chapters the user can see
    /// </summary>
    /// <exception cref="Kavita.Common.KavitaException">smart-filter-invalid when the field is unknown or not searched</exception>
    Task<PagedList<FilterOptionDto>> GetOptions(int userId, FilterOptionsRequestDto request, CancellationToken ct = default);

    /// <summary>
    /// How many results the filter gives the user, for any entity
    /// </summary>
    /// <param name="userId"></param>
    /// <param name="request"></param>
    /// <param name="context">Leaves out libraries hidden from this part of the UI. Only Series and Chapter filters use it</param>
    /// <param name="ct"></param>
    /// <exception cref="Kavita.Common.KavitaException">The message is a localization key</exception>
    Task<int> GetCount(int userId, FilterV3RequestDto request, QueryContext context = QueryContext.None, CancellationToken ct = default);

    /// <summary>
    /// Where each letter starts in the filter's results. Empty for issues and annotations, and for sorts other than by name
    /// </summary>
    /// <param name="userId"></param>
    /// <param name="request"></param>
    /// <param name="context">Leaves out libraries hidden from this part of the UI. Only Series filters use it</param>
    /// <param name="ct"></param>
    /// <exception cref="Kavita.Common.KavitaException">The message is a localization key</exception>
    Task<List<JumpKeyDto>> GetJumpKeys(int userId, FilterV3RequestDto request, QueryContext context = QueryContext.None, CancellationToken ct = default);
}
