using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.API.Repositories;
using Kavita.Models.Entities.Kobo;
using Kavita.Models.Kobo;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Repositories;

public class KoboDeviceProfileRepository(DataContext context) : IKoboDeviceProfileRepository
{
    public void Attach(KoboDeviceProfile profile)
    {
        context.Attach(profile);
    }

    public Task<KoboDeviceProfile?> GetByDeviceId(int userId, string deviceId, CancellationToken ct = default)
    {
        return context.KoboDeviceProfile
            .Where(p => p.KoboDeviceId == deviceId && p.AppUserId == userId)
            .FirstOrDefaultAsync(cancellationToken: ct);
    }

    public Task<KoboDeviceProfile?> GetById(int userId, int profileId, CancellationToken ct = default)
    {
        return context.KoboDeviceProfile
            .Where(p => p.Id == profileId && p.AppUserId == userId)
            .FirstOrDefaultAsync(cancellationToken: ct);
    }

    public async Task<KoboDeviceProfile> GetDeviceProfile(int userId, string? koboDeviceId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(koboDeviceId))
        {
            return KoboDeviceProfile.FromPreset(KoboPresets.Unknown, userId);
        }

        return await context.KoboDeviceProfile
            .Where(p => p.KoboDeviceId == koboDeviceId && p.AppUserId == userId)
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken: ct) ?? KoboDeviceProfile.FromPreset(KoboPresets.Unknown, userId);
    }
}
