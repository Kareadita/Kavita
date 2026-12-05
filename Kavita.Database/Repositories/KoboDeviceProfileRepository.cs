using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Kavita.API.Repositories;
using Kavita.Models.Entities.Kobo;
using Kavita.Models.Kobo;
using Microsoft.EntityFrameworkCore;

namespace Kavita.Database.Repositories;

public class KoboDeviceProfileRepository(DataContext context, IMapper mapper, ISettingsRepository settingsRepository)
    : IKoboDeviceProfileRepository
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
        var defaults = await settingsRepository.GetKoboServerDefaultsAsync(ct);
        var profile = string.IsNullOrEmpty(koboDeviceId)
            ? null
            : await context.KoboDeviceProfile
                .Where(p => p.KoboDeviceId == koboDeviceId && p.AppUserId == userId)
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellationToken: ct);
        profile ??= KoboDeviceProfile.FromPreset(KoboPresets.Unknown, userId, mapper.Map<KoboImageStep>(defaults.ImageSteps));

        if (defaults.DisableImageProcessing)
        {
            profile.ImageSteps = profile.ImageSteps.WithoutProcessing();
        }

        return profile;
    }
}
