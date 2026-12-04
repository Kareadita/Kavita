using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Kobo;
using Kavita.Models.Kobo;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Repositories;

public class KoboSyncPointRepositoryTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    [Fact]
    public async Task DeleteOthersForDeviceId_KeepsProfile()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var userId = await AddUser(context);

        var oldSyncPoint = SyncPoint(userId, "kobo-1");
        var newSyncPoint = SyncPoint(userId, "kobo-1");
        context.KoboSyncPoints.AddRange(oldSyncPoint, newSyncPoint);
        context.KoboDeviceProfile.Add(Profile(userId, "kobo-1"));
        await context.SaveChangesAsync();

        await unitOfWork.KoboSyncPointRepository.DeleteOthersForDeviceId(newSyncPoint.Id, "kobo-1", CancellationToken.None);

        Assert.Equal([newSyncPoint.Id], await context.KoboSyncPoints.Select(sp => sp.Id).ToListAsync());
        Assert.Single(await context.KoboDeviceProfile.ToListAsync());
    }

    [Fact]
    public async Task DeleteSyncPointAsync_RemovesItsDevicesProfileOnly()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var userId = await AddUser(context);

        var removed = SyncPoint(userId, "kobo-1");
        context.KoboSyncPoints.AddRange(removed, SyncPoint(userId, "kobo-2"));
        context.KoboDeviceProfile.AddRange(Profile(userId, "kobo-1"), Profile(userId, "kobo-2"));
        await context.SaveChangesAsync();

        await unitOfWork.KoboSyncPointRepository.DeleteSyncPointAsync(userId, removed.Id, CancellationToken.None);

        Assert.Equal(["kobo-2"], await context.KoboDeviceProfile.Select(p => p.KoboDeviceId).ToListAsync());
    }

    [Fact]
    public async Task GetDeviceProfile_ImageProcessingOff_StepsComeBackOffButStayStored()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var userId = await AddUser(context);

        var profile = Profile(userId, "kobo-1");
        profile.ImageSteps.Quality = 90;
        profile.ImageSteps.Spreads = KoboSpreadMode.Split;
        context.KoboDeviceProfile.Add(profile);
        await context.SaveChangesAsync();
        await unitOfWork.SettingsRepository.UpdateSettingAsync(ServerSettingKey.DefaultKoboOptimizations,
            JsonSerializer.Serialize(new KoboServerDefaultsDto { DisableImageProcessing = true }));

        var read = await unitOfWork.KoboDeviceProfileRepository.GetDeviceProfile(userId, "kobo-1");

        Assert.Equal((false, KoboCropMode.Off, KoboSpreadMode.Leave, 90),
            (read.ImageSteps.AutoContrast, read.ImageSteps.CropMargins, read.ImageSteps.Spreads, read.ImageSteps.Quality));
        var stored = await context.KoboDeviceProfile.AsNoTracking().SingleAsync();
        Assert.Equal((true, KoboSpreadMode.Split), (stored.ImageSteps.AutoContrast, stored.ImageSteps.Spreads));
    }

    private static async Task<int> AddUser(DataContext context)
    {
        var user = new AppUserBuilder("amelia", "amelia@example.com").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();
        return user.Id;
    }

    private static KoboSyncPoint SyncPoint(int userId, string koboDeviceId)
    {
        return new KoboSyncPoint
        {
            UserId = userId,
            KoboDeviceId = koboDeviceId,
            ChapterSyncTime = DateTime.MinValue,
            ProgressSyncTime = DateTime.MinValue,
        };
    }

    private static KoboDeviceProfile Profile(int userId, string koboDeviceId)
    {
        var profile = KoboDeviceProfile.FromPreset(KoboPresets.Unknown, userId, new KoboImageStep());
        profile.KoboDeviceId = koboDeviceId;
        return profile;
    }
}
