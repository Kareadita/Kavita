using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.Entities.Kobo;
using Kavita.Models.Kobo;

namespace Kavita.API.Repositories;

public interface IKoboDeviceProfileRepository
{
    void Attach(KoboDeviceProfile profile);
    Task<KoboDeviceProfile?> GetByDeviceId(int userId, string deviceId, CancellationToken ct = default);
    Task<KoboDeviceProfile?> GetById(int userId, int profileId, CancellationToken ct = default);
    /// <summary>
    /// Return the User's Kobo Device profile or <see cref="KoboPresets.Unknown"/>. Returns untracked.
    /// </summary>
    Task<KoboDeviceProfile> GetDeviceProfile(int userId, string? koboDeviceId, CancellationToken ct = default);
}
