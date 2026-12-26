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
    /// The user's filters and the promoted ones as v2 strings. Leaves out filters v2 cannot hold
    /// </summary>
    Task<IList<SmartFilterDto>> GetFilters(int userId, CancellationToken ct = default);
    /// <summary>
    /// The user's filters and the promoted ones
    /// </summary>
    Task<IList<SmartFilterV3Dto>> GetFiltersV3(int userId, CancellationToken ct = default);
    /// <summary>
    /// Creates the filter, or updates the user's filter with the same name
    /// </summary>
    /// <exception cref="Kavita.Common.KavitaException">The message is a localization key</exception>
    Task SaveFilter(int userId, IFilterDto filter, CancellationToken ct = default);
    /// <inheritdoc cref="SaveFilter(int, IFilterDto, CancellationToken)"/>
    /// <returns>The filter as saved</returns>
    Task<SmartFilterV3Dto> SaveFilter(int userId, FilterV3Dto filter, CancellationToken ct = default);
    /// <summary>
    /// Renames the user's own filter, on the dashboard and side nav of everyone who pinned it too
    /// </summary>
    /// <exception cref="Kavita.Common.KavitaException">The message is a localization key</exception>
    Task RenameFilter(int userId, int filterId, string name, CancellationToken ct = default);
    /// <summary>
    /// Deletes the user's own filter, and removes it from the dashboard and side nav of everyone who pinned it
    /// </summary>
    /// <exception cref="Kavita.Common.KavitaNotFoundException">Another user owns the filter</exception>
    Task DeleteFilter(int userId, int filterId, CancellationToken ct = default);
    /// <summary>
    /// Shares the user's own filters with everyone, or takes them back. An admin can take back any promoted filter
    /// </summary>
    /// <remarks>Changes nothing when one of the filters is not allowed. The Promote role is checked by the caller</remarks>
    /// <returns>The user's private collections and reading lists that the promoted filters use</returns>
    /// <exception cref="Kavita.Common.KavitaException">The message is a localization key</exception>
    /// <exception cref="Kavita.Common.KavitaNotFoundException">Another user owns one of the filters</exception>
    Task<IList<SmartFilterPrivateListDto>> UpdatePromotion(int userId, bool isAdmin, PromoteSmartFiltersDto dto, CancellationToken ct = default);
    /// <summary>
    /// Gives every other user who pinned one of the owner's filters their own copy, and points their pins at it
    /// </summary>
    /// <remarks>Does not commit, so the caller can delete the owner in the same commit</remarks>
    /// <returns>The users whose pins moved, for <see cref="SendStreamUpdates"/> after the commit</returns>
    Task<IList<int>> HandOverPinnedFilters(int ownerId, CancellationToken ct = default);
    /// <summary>
    /// Tells these users' clients to reload the dashboard and side nav
    /// </summary>
    Task SendStreamUpdates(IEnumerable<int> userIds, CancellationToken ct = default);
}
