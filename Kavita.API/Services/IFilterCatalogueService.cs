using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.API.Services;

public interface IFilterCatalogueService
{
    /// <summary>
    /// Every filter field and sort, labelled in the user's locale. Admin-only fields are left out for others, Kavita+ always sends
    /// </summary>
    Task<FieldCatalogueDto> GetCatalogue(int userId, bool isAdmin, CancellationToken ct = default);
}
