using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.Builders;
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
        var profile = KoboDeviceProfile.FromPreset(KoboPresets.Unknown, userId);
        profile.KoboDeviceId = koboDeviceId;
        return profile;
    }
}
