using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.User;
using Kavita.Server.ManualMigrations.v0._9._2;
using Kavita.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Server.Tests.ManualMigrations;

public class ManualMigrateClientDeviceTypesTests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    private const string ChromeUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/145.0.0.0 Safari/537.36";

    [Fact]
    public async Task MigratedRows_MatchTheNextLiveRequest()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var user = new AppUserBuilder("joe", "joe@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var chrome = StoredDevice(user.Id, ChromeUserAgent, ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, null);
        var postman = StoredDevice(user.Id, "PostmanRuntime/7.51.1", ClientDeviceType.Unknown, ClientDevicePlatform.Unknown, "My Postman");
        var koreaderSync = StoredDevice(user.Id, "lua-Spore", ClientDeviceType.Unknown, ClientDevicePlatform.Unknown, null);
        var opdsScript = StoredDevice(user.Id, "python-requests/2.32.3", ClientDeviceType.OpdsClient, ClientDevicePlatform.Unknown, null);
        var opdsReader = StoredDevice(user.Id, "Chunky/2.6", ClientDeviceType.OpdsClient, ClientDevicePlatform.Unknown, null);
        context.ClientDevice.AddRange(chrome, postman, koreaderSync, opdsScript, opdsReader);
        await context.SaveChangesAsync();

        await new ManualMigrateClientDeviceTypes().RunAsync(context, Substitute.For<ILogger<Program>>());
        context.ChangeTracker.Clear();

        var rows = await context.ClientDevice.AsNoTracking().ToDictionaryAsync(d => d.Id);
        Assert.Equal("Chrome on Windows", rows[chrome.Id].FriendlyName);
        Assert.Equal(ClientDeviceType.Tooling, rows[postman.Id].CurrentClientInfo.ClientType);
        Assert.Equal("My Postman", rows[postman.Id].FriendlyName);
        Assert.Equal(ClientDeviceType.KoReader, rows[koreaderSync.Id].CurrentClientInfo.ClientType);
        Assert.Equal(ClientDeviceType.Tooling, rows[opdsScript.Id].CurrentClientInfo.ClientType);
        Assert.Equal(ClientDeviceType.OpdsClient, rows[opdsReader.Id].CurrentClientInfo.ClientType);

        // What ClientInfoMiddleware builds for the same Chrome after the upgrade
        var liveRequest = new ClientInfoData
        {
            UserAgent = ChromeUserAgent,
            ClientType = ClientDeviceType.WebBrowser,
            Platform = ClientDevicePlatform.Windows,
            Browser = "Chrome",
            BrowserVersion = "145",
            DeviceType = string.Empty,
        };
        var service = new ClientDeviceService(context, unitOfWork, Substitute.For<ILogger<ClientDeviceService>>());
        var matched = await service.IdentifyOrRegisterDeviceAsync(user.Id, liveRequest, null);

        Assert.Equal(chrome.Id, matched.Id);
        Assert.Equal(5, await context.ClientDevice.CountAsync());
    }

    private static ClientDevice StoredDevice(int userId, string userAgent, ClientDeviceType type,
        ClientDevicePlatform platform, string? userSetName)
    {
        var info = new ClientInfoData
        {
            UserAgent = userAgent,
            ClientType = type,
            Platform = platform,
            DeviceType = string.Empty,
        };

        return new ClientDevice
        {
            AppUserId = userId,
            UiFingerprint = string.Empty,
            DeviceFingerprint = ClientDeviceService.GenerateDeviceFingerprint(info),
            FriendlyName = userSetName ?? ClientDeviceService.GenerateFriendlyName(info),
            CurrentClientInfo = info,
            FirstSeenUtc = DateTime.UtcNow.AddDays(-90),
            // Past the 30-day fuzzy match window, so only the fingerprint hash can find the row
            LastSeenUtc = DateTime.UtcNow.AddDays(-60),
            IsActive = true,
        };
    }
}
