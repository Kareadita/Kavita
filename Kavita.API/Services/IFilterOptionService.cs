using System.Threading;
using System.Threading.Tasks;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.API.Services;

public interface IFilterOptionService
{
    /// <summary>
    /// A page of the values a searched field can take, limited to what the field can match on series the user can see
    /// </summary>
    /// <exception cref="Kavita.Common.KavitaException">smart-filter-invalid when the field is unknown or not searched</exception>
    Task<PagedList<FilterOptionDto>> GetOptions(int userId, FilterOptionsRequestDto request, CancellationToken ct = default);
}
