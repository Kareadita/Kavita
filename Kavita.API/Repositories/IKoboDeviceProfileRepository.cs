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
    /// The user's profile for this Kobo, untracked. Without a device id or a row: <see cref="KoboPresets.Unknown"/>
    /// with the server's default image steps, not saved. With image processing off, its processing steps come back off
    /// </summary>
    Task<KoboDeviceProfile> GetDeviceProfile(int userId, string? koboDeviceId, CancellationToken ct = default);
}
