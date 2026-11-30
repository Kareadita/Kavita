using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.Entities.Kobo;

namespace Kavita.API.Repositories;

public interface IKoboDeviceProfileRepository
{
    void Attach(KoboDeviceProfile profile);
    Task<KoboDeviceProfile?> GetByDeviceId(int userId, string deviceId, CancellationToken ct = default);
}
