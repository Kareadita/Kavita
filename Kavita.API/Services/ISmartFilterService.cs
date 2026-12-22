using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.Dashboard;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.API.Services;

public interface ISmartFilterService
{
    /// <summary>
    /// The user's filters as v2 strings. Leaves out filters v2 cannot hold
    /// </summary>
    Task<IList<SmartFilterDto>> GetFilters(int userId, CancellationToken ct = default);
    Task<IList<SmartFilterV3Dto>> GetFiltersV3(int userId, CancellationToken ct = default);
    /// <summary>
    /// Creates the filter, or updates the user's filter with the same name
    /// </summary>
    /// <exception cref="Kavita.Common.KavitaException">The message is a localization key</exception>
    Task SaveFilter(int userId, IFilterDto filter, CancellationToken ct = default);
    /// <inheritdoc cref="SaveFilter(int, IFilterDto, CancellationToken)"/>
    /// <returns>The filter as saved</returns>
    Task<SmartFilterV3Dto> SaveFilter(int userId, FilterV3Dto filter, CancellationToken ct = default);
}
