using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.Entities.Kobo;

namespace Kavita.API.Repositories;

public interface IKoboDeviceProfileRepository
{
    void Attach(KoboDeviceProfile profile);
    Task<KoboDeviceProfile?> GetByDeviceId(string deviceId, int userId, CancellationToken ct = default);
}
