using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Common.Helpers;
using Kavita.Models.DTOs.Dashboard;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Entities.User;

namespace Kavita.API.Repositories;

public interface IAppUserSmartFilterRepository
{
    void Update(AppUserSmartFilter filter);
    void Attach(AppUserSmartFilter filter);
    void Delete(AppUserSmartFilter filter);
    /// <summary>
    /// The user's own filters, then the ones other users promoted
    /// </summary>
    Task<IList<SmartFilterDto>> GetAllDtosByUserId(int userId, CancellationToken ct = default);
    /// <inheritdoc cref="GetAllDtosByUserId"/>
    Task<PagedList<SmartFilterDto>> GetPagedDtosByUserIdAsync(int userId, IEnumerable<FilterEntityType> filterEntityTypes, UserParams userParams, CancellationToken ct = default);
    Task<AppUserSmartFilter?> GetById(int smartFilterId, CancellationToken ct = default);
    Task<IList<AppUserSmartFilter>> GetByIds(IList<int> smartFilterIds, CancellationToken ct = default);
    /// <summary>
    /// Only filters these users own
    /// </summary>
    Task<IList<AppUserSmartFilter>> GetByOwnerIds(IList<int> userIds, CancellationToken ct = default);
}
