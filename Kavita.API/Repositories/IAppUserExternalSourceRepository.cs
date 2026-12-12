using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.SideNav;
using Kavita.Models.Entities.User;

namespace Kavita.API.Repositories;

public interface IAppUserExternalSourceRepository
{
    void Update(AppUserExternalSource source);
    void Delete(AppUserExternalSource source);
    Task<AppUserExternalSource?> GetById(int externalSourceId, CancellationToken ct = default);
    Task<IList<ExternalSourceDto>> GetExternalSources(int userId, CancellationToken ct = default);
    /// <summary>
    /// True when another of the user's sources has this name or host, ignoring case
    /// </summary>
    /// <param name="normalizedHost">Host as it is stored: starts with http(s) and ends with a slash</param>
    /// <param name="excludeId">The source being edited, so it doesn't match itself</param>
    Task<bool> ExternalSourceExists(int userId, string name, string normalizedHost, int excludeId = 0, CancellationToken ct = default);
}
