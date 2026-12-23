using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Kobo;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Kobo;
using Kavita.Models.Entities.User;
using Kavita.Models.Kobo;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Repositories;

public class KoboSyncPointRepositoryTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    [Fact]
    public async Task GetSyncPoints_ProjectsProfilesForTheRequestedUser()
    {
        var (unitOfWork, context) = await CreateDatabase();
        var userId = await AddUser(context);
        var otherUserId = await AddUser(context, new AppUserKoboSyncPreferences(), "other");

        var profile = Profile(userId, "kobo-1");
        profile.ImageSteps.Quality = 90;
        profile.ImageSteps.Spreads = KoboSpreadMode.Split;
        context.KoboDeviceProfile.AddRange(profile, Profile(otherUserId, "kobo-2"));
        context.KoboSyncPoints.AddRange(SyncPoint(userId, "kobo-1"), SyncPoint(userId, "kobo-2"));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var syncPoints = await unitOfWork.KoboSyncPointRepository.GetSyncPoints(userId, CancellationToken.None);
        var withProfile = syncPoints.Single(point => point.DeviceId == "kobo-1");
        Assert.NotNull(withProfile.Profile);
        Assert.Equal(profile.Id, withProfile.Profile.Id);
        Assert.Equal(90, withProfile.Profile.ImageSteps.Quality);
        Assert.Equal(KoboSpreadMode.Split, withProfile.Profile.ImageSteps.Spreads);
        Assert.Null(syncPoints.Single(point => point.DeviceId == "kobo-2").Profile);
    }

    [Fact]
    public async Task DeleteOthersForDeviceId_KeepsProfile()
    {
        var (unitOfWork, context) = await CreateDatabase();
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
        var (unitOfWork, context) = await CreateDatabase();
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
        var (unitOfWork, context) = await CreateDatabase();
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

    [Fact]
    public async Task GetSyncSourcesAsync_NoKobo_ReturnsNothing()
    {
        var (unitOfWork, context) = await CreateDatabase();
        var userId = await AddUser(context, new AppUserKoboSyncPreferences { CollectionSyncEnabled = true, ReadingListSyncEnabled = true });
        await AddCollection(context, userId);
        await AddReadingList(context, userId);

        var sources = await unitOfWork.KoboSyncPointRepository.GetSyncSourcesAsync(userId, CancellationToken.None);

        Assert.Empty(sources.CollectionIds);
        Assert.Empty(sources.ReadingListIds);
    }

    [Fact]
    public async Task GetSyncSourcesAsync_NothingSelected_OwnAndPromotedCollectionsAndOwnReadingLists()
    {
        var (unitOfWork, context) = await CreateDatabase();
        var userId = await AddUser(context, new AppUserKoboSyncPreferences { CollectionSyncEnabled = true, ReadingListSyncEnabled = true });
        var otherId = await AddUser(context, new AppUserKoboSyncPreferences(), "other");
        context.KoboSyncPoints.Add(SyncPoint(userId, "kobo-1"));

        var own = await AddCollection(context, userId);
        var otherPromoted = await AddCollection(context, otherId, promoted: true);
        await AddCollection(context, otherId);
        var ownList = await AddReadingList(context, userId);
        await AddReadingList(context, otherId);

        var sources = await unitOfWork.KoboSyncPointRepository.GetSyncSourcesAsync(userId, CancellationToken.None);

        Assert.Equal([own, otherPromoted], sources.CollectionIds.Order());
        Assert.Equal([ownList], sources.ReadingListIds);
    }

    [Fact]
    public async Task GetSyncSourcesAsync_SyncOff_SelectionIgnoredButManagedCollectionKept()
    {
        var (unitOfWork, context) = await CreateDatabase();
        var preferences = new AppUserKoboSyncPreferences();
        var userId = await AddUser(context, preferences);
        context.KoboSyncPoints.Add(SyncPoint(userId, "kobo-1"));

        var selected = await AddCollection(context, userId);
        var managed = await AddCollection(context, userId);
        var selectedList = await AddReadingList(context, userId);

        var user = await context.AppUser.Include(u => u.UserPreferences).SingleAsync(u => u.Id == userId);
        user.UserPreferences.KoboSyncPreferences = new AppUserKoboSyncPreferences
        {
            SyncCollections = [selected],
            SyncReadingLists = [selectedList],
            ManagedCollection = managed,
        };
        await context.SaveChangesAsync();

        var sources = await unitOfWork.KoboSyncPointRepository.GetSyncSourcesAsync(userId, CancellationToken.None);

        Assert.Equal([managed], sources.CollectionIds);
        Assert.Empty(sources.ReadingListIds);
    }

    [Fact]
    public async Task GetSyncSourcesAsync_Selected_OnlyThose()
    {
        var (unitOfWork, context) = await CreateDatabase();
        var userId = await AddUser(context, new AppUserKoboSyncPreferences());
        context.KoboSyncPoints.Add(SyncPoint(userId, "kobo-1"));

        var selected = await AddCollection(context, userId);
        await AddCollection(context, userId);
        var selectedList = await AddReadingList(context, userId);
        await AddReadingList(context, userId);

        var user = await context.AppUser.Include(u => u.UserPreferences).SingleAsync(u => u.Id == userId);
        user.UserPreferences.KoboSyncPreferences = new AppUserKoboSyncPreferences
        {
            CollectionSyncEnabled = true,
            SyncCollections = [selected],
            ReadingListSyncEnabled = true,
            SyncReadingLists = [selectedList],
        };
        await context.SaveChangesAsync();

        var sources = await unitOfWork.KoboSyncPointRepository.GetSyncSourcesAsync(userId, CancellationToken.None);

        Assert.Equal([selected], sources.CollectionIds);
        Assert.Equal([selectedList], sources.ReadingListIds);
    }

    private static async Task<int> AddUser(DataContext context)
    {
        var user = new AppUserBuilder("amelia", "amelia@example.com").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();
        return user.Id;
    }

    private static async Task<int> AddUser(DataContext context, AppUserKoboSyncPreferences koboPreferences, string name = "amelia")
    {
        var user = new AppUserBuilder(name, $"{name}@example.com").Build();
        user.UserPreferences.KoboSyncPreferences = koboPreferences;
        context.AppUser.Add(user);
        await context.SaveChangesAsync();
        return user.Id;
    }

    private static async Task<int> AddCollection(DataContext context, int userId, bool promoted = false)
    {
        var collection = new AppUserCollectionBuilder($"collection {Guid.NewGuid():N}", promoted).Build();
        collection.AppUserId = userId;
        context.AppUserCollection.Add(collection);
        await context.SaveChangesAsync();
        return collection.Id;
    }

    private static async Task<int> AddReadingList(DataContext context, int userId)
    {
        var readingList = new ReadingListBuilder($"list {Guid.NewGuid():N}").WithAppUserId(userId).Build();
        context.ReadingList.Add(readingList);
        await context.SaveChangesAsync();
        return readingList.Id;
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
