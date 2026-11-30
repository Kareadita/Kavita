using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Repositories;
using Kavita.Models.Entities.Kobo;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Repositories;

public class KoboDeviceProfileRepository(DataContext context) : IKoboDeviceProfileRepository
{
    public void Attach(KoboDeviceProfile profile)
    {
        context.Attach(profile);
    }

    public Task<KoboDeviceProfile?> GetByDeviceId(string deviceId, int userId, CancellationToken ct = default)
    {
        return context.KoboDeviceProfile
            .Where(p => p.KoboDeviceId == deviceId && p.AppUserId == userId)
            .FirstOrDefaultAsync(cancellationToken: ct);
    }
}
