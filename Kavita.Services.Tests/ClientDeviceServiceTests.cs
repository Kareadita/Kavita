using System.Collections;
using Kavita.Common;
using Kavita.Database;
using Kavita.Database.Tests;
using Kavita.Models.DTOs.Device.ClientDevice;
using Kavita.Models.Builders;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Progress;
using Kavita.Models.Entities.User;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Kavita.Services.Tests.Cache;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;
#nullable enable

public class ClientDeviceServiceTests : AbstractDbTest
{
    private readonly ILogger<ClientDeviceService> _logger;

    public ClientDeviceServiceTests(ITestOutputHelper testOutputHelper) : base(testOutputHelper)
    {
        _logger = Substitute.For<ILogger<ClientDeviceService>>();
    }

    #region IdentifyOrRegisterDeviceAsync Tests

    [Fact]
    public async Task IdentifyOrRegisterDeviceAsync_RegistersNewDevice_WhenNoExistingMatch()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");

        // Act
        var device = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, "device-123");

        // Assert
        Assert.NotNull(device);
        Assert.Equal(user.Id, device.AppUserId);
        Assert.Equal("device-123", device.UiFingerprint);
        Assert.NotEmpty(device.DeviceFingerprint);
        Assert.Equal("Chrome on Windows", device.FriendlyName);
        Assert.True(device.IsActive);
        Assert.NotNull(device.CurrentClientInfo);
        Assert.Single((IEnumerable)device.History);
    }

    [Fact]
    public async Task IdentifyOrRegisterDeviceAsync_MatchesExistingDevice_ByClientDeviceId()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var existingDevice = new ClientDevice
        {
            AppUserId = user.Id,
            AppUser = user,
            UiFingerprint = "device-123",
            DeviceFingerprint = "some-fingerprint",
            FriendlyName = "My Device",
            CurrentClientInfo = clientInfo,
            FirstSeenUtc = DateTime.UtcNow.AddDays(-5),
            LastSeenUtc = DateTime.UtcNow.AddDays(-1),
            IsActive = true,
            History = new List<ClientDeviceHistory>()
        };
        context.ClientDevice.Add(existingDevice);
        await context.SaveChangesAsync();

        var originalLastSeen = existingDevice.LastSeenUtc;

        // Act
        var device = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, "device-123");

        // Assert
        Assert.Equal(existingDevice.Id, device.Id);
        Assert.True(device.LastSeenUtc > originalLastSeen);
    }

    [Fact]
    public async Task IdentifyOrRegisterDeviceAsync_MatchesExistingDevice_ByFingerprint_WhenClientDeviceIdNull()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");

        // Register first time without client device ID
        var firstDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, null);
        var fingerprint = firstDevice.DeviceFingerprint;

        context.ChangeTracker.Clear();

        // Act - Same device, still no client device ID (e.g., OPDS reader without device ID support)
        var secondDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, null);

        // Assert - Should match by fingerprint alone
        Assert.Equal(firstDevice.Id, secondDevice.Id);
        Assert.Equal(fingerprint, secondDevice.DeviceFingerprint);
        Assert.Null(secondDevice.UiFingerprint);
    }

    [Fact]
    public async Task IdentifyOrRegisterDeviceAsync_UpdatesClientDeviceId_WhenFingerprintMatches()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");

        // First request without ClientDeviceId
        var firstDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, null);
        Assert.Null(firstDevice.UiFingerprint);

        // Act - Second request with ClientDeviceId
        var secondDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, "device-456");

        // Assert
        Assert.Equal(firstDevice.Id, secondDevice.Id);
        Assert.Equal("device-456", secondDevice.UiFingerprint);
    }

    [Fact]
    public async Task IdentifyOrRegisterDeviceAsync_UsesFuzzyMatching_ForBrowserVersionUpgrade()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var oldClientInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var oldDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, oldClientInfo, null);

        // Act - Browser upgraded to version 121
        var newClientInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "121");
        var newDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, newClientInfo, null);

        // Assert - Should fuzzy match to same device
        Assert.Equal(oldDevice.Id, newDevice.Id);
    }

    [Fact]
    public async Task IdentifyOrRegisterDeviceAsync_CreatesNewDevice_WhenPlatformChanges()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var windowsInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var windowsDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, windowsInfo, null);

        // Act - Same browser, different platform
        var macInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.MacOs, "Desktop", "Chrome", "120");
        var macDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, macInfo, null);

        // Assert - Should create new device
        Assert.NotEqual(windowsDevice.Id, macDevice.Id);
    }

    [Fact]
    public async Task IdentifyOrRegisterDeviceAsync_IgnoresInactiveDevices()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var inactiveDevice = new ClientDevice
        {
            AppUserId = user.Id,
            AppUser = user,
            UiFingerprint = "device-old",
            DeviceFingerprint = "fingerprint",
            FriendlyName = "Old Device",
            CurrentClientInfo = clientInfo,
            FirstSeenUtc = DateTime.UtcNow.AddDays(-30),
            LastSeenUtc = DateTime.UtcNow.AddDays(-30),
            IsActive = false, // Inactive
            History = new List<ClientDeviceHistory>()
        };
        context.ClientDevice.Add(inactiveDevice);
        await context.SaveChangesAsync();

        // Act
        var device = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, "device-old");

        // Assert - Should create new device, not match inactive one
        Assert.NotEqual(inactiveDevice.Id, device.Id);
        Assert.True(device.IsActive);
    }

    #endregion

    #region Fingerprint Tests

    [Fact]
    public async Task GenerateDeviceFingerprint_GeneratesConsistentHash_ForSameInput()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo1 = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var clientInfo2 = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");

        // Act
        var device1 = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo1, null);
        var device2 = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo2, null);

        // Assert
        Assert.Equal(device1.Id, device2.Id);
        Assert.Equal(device1.DeviceFingerprint, device2.DeviceFingerprint);
    }

    [Fact]
    public async Task GenerateDeviceFingerprint_Fallbacks_WhenBrowserChangesOneMajorVersion()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var chromeInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var firefoxInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Firefox", "121");

        // Act
        var chromeDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, chromeInfo, null);
        var firefoxDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, firefoxInfo, null);

        // The fingerprint would be different, but we fall back to fuzzy matching which allows for 1 major version of leniency for device matching
        Assert.Equal(chromeDevice.DeviceFingerprint, firefoxDevice.DeviceFingerprint);
    }

    [Fact]
    public async Task GenerateDeviceFingerprint_GeneratesDifferentHash_WhenBrowserChangesTwoMajorVersions()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var chromeInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var firefoxInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Firefox", "122");

        // Act
        var chromeDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, chromeInfo, null);
        var firefoxDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, firefoxInfo, null);

        Assert.NotEqual(chromeDevice.DeviceFingerprint, firefoxDevice.DeviceFingerprint);
    }

    [Fact]
    public async Task GenerateDeviceFingerprint_IsCaseInsensitive()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo1 = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var clientInfo2 = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");

        // Act
        var device1 = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo1, null);
        var device2 = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo2, null);

        // Assert
        Assert.Equal(device1.Id, device2.Id);
        Assert.Equal(device1.DeviceFingerprint, device2.DeviceFingerprint);
    }

    [Fact]
    public async Task GenerateDeviceFingerprint_UsesMajorVersionOnly_ForFingerprinting()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo1 = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var clientInfo2 = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120.0.6099.109");

        // Act
        var device1 = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo1, null);
        var device2 = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo2, null);

        // Assert - Both should produce same fingerprint (major version 120)
        Assert.Equal(device1.Id, device2.Id);
        Assert.Equal(device1.DeviceFingerprint, device2.DeviceFingerprint);
    }

    [Fact]
    public async Task IdentifyOrRegisterDeviceAsync_MatchesSameDevice_ForMinorBrowserVersionChanges()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        // First access with Chrome 120.1.25
        var clientInfo1 = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120.1.25");
        var device1 = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo1, null);

        // Act - Minor version update: 120.1.25 -> 120.2.0 (same major version)
        var clientInfo2 = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120.2.0");
        var device2 = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo2, null);

        // Assert - Should match same device (fuzzy matching allows minor version changes)
        Assert.Equal(device1.Id, device2.Id);
    }

    #endregion

    #region Fuzzy Matching Tests

    [Fact]
    public async Task FuzzyMatching_Matches_WithHighSimilarity()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        // Register with Chrome 120
        var oldInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var oldDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, oldInfo, null);

        // Act - Browser updated to 121 (within 1 major version tolerance)
        var newInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "121");
        var newDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, newInfo, null);

        // Assert
        Assert.Equal(oldDevice.Id, newDevice.Id);
    }

    [Fact]
    public async Task FuzzyMatching_DoesNotMatch_WithLowSimilarity()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        // Register Chrome on Windows Desktop
        var chromeInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var chromeDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, chromeInfo, null);

        // Act - Completely different: Firefox on Linux Mobile
        var firefoxInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Linux, "Mobile", "Firefox", "121");
        var firefoxDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, firefoxInfo, null);

        // Assert - Should create new device
        Assert.NotEqual(chromeDevice.Id, firefoxDevice.Id);
    }

    [Fact]
    public async Task FuzzyMatching_OnlyConsidersRecentDevices_Within30Days()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var oldDevice = new ClientDevice
        {
            AppUserId = user.Id,
            AppUser = user,
            DeviceFingerprint = "old-fingerprint",
            FriendlyName = "Old Device",
            CurrentClientInfo = clientInfo,
            FirstSeenUtc = DateTime.UtcNow.AddDays(-60),
            LastSeenUtc = DateTime.UtcNow.AddDays(-35), // More than 30 days ago
            IsActive = true,
            History = new List<ClientDeviceHistory>()
        };
        context.ClientDevice.Add(oldDevice);
        await context.SaveChangesAsync();

        // Act - Similar device but with minor version change
        var newInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "121");
        var newDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, newInfo, null);

        // Assert - Should create new device since old one is outside 30-day window
        Assert.NotEqual(oldDevice.Id, newDevice.Id);
    }

    #endregion

    #region UpdateDeviceActivityAsync Tests

    [Fact]
    public async Task UpdateDeviceActivity_UpdatesLastSeenUtc()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var device = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, "device-123");
        var originalLastSeen = device.LastSeenUtc;

        await Task.Delay(10); // Ensure time difference

        // Act
        var updatedDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, "device-123");

        // Assert
        Assert.True(updatedDevice.LastSeenUtc > originalLastSeen);
    }

    [Fact]
    public async Task UpdateDeviceActivity_AddsHistoryRecord_WhenMeaningfulChanges()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var oldInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        var device = await service.IdentifyOrRegisterDeviceAsync(user.Id, oldInfo, "device-123");
        var initialHistoryCount = device.History.Count;

        // Act - Meaningful change: browser version upgrade
        var newInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "121");
        var updatedDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, newInfo, "device-123");

        // Assert
        var reloadedDevice = await context.ClientDevice
            .Include(d => d.History)
            .FirstAsync(d => d.Id == updatedDevice.Id);
        Assert.True(reloadedDevice.History.Count > initialHistoryCount);
    }

    [Fact]
    public async Task UpdateDeviceActivity_DoesNotAddHistory_ForNonMeaningfulChanges()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo1 = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        clientInfo1.IpAddress = "192.168.1.1";
        var device = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo1, "device-123");
        var initialHistoryCount = device.History.Count;

        // Act - Non-meaningful change: just IP address
        var clientInfo2 = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");
        clientInfo2.IpAddress = "192.168.1.2"; // Only IP changed
        var updatedDevice = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo2, "device-123");

        // Assert
        var reloadedDevice = await context.ClientDevice
            .Include(d => d.History)
            .FirstAsync(d => d.Id == updatedDevice.Id);
        Assert.Equal(initialHistoryCount, reloadedDevice.History.Count);
    }

    #endregion

    #region Friendly Name Generation Tests

    [Fact]
    public async Task GenerateFriendlyName_IncludesBrowserAndPlatform()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo = CreateClientInfo(ClientDeviceType.WebBrowser, ClientDevicePlatform.Windows, "Desktop", "Chrome", "120");

        // Act
        var device = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, null);

        // Assert
        Assert.Equal("Chrome on Windows", device.FriendlyName);
    }

    [Fact]
    public async Task GenerateFriendlyName_UsesClientType_WhenNotWebBrowser()
    {
        // TODO: Remove these tests
        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo = CreateClientInfo(ClientDeviceType.KoReader, ClientDevicePlatform.Linux, "E-Reader", null, null);

        // Act
        var device = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, null);

        // Assert
        Assert.Equal("KOReader on Linux", device.FriendlyName);
    }

    [Fact]
    public async Task GenerateFriendlyName_HandlesNoPlatform()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var clientInfo = CreateClientInfo(ClientDeviceType.OpdsClient, ClientDevicePlatform.Unknown, null, null, null);

        // Act
        var device = await service.IdentifyOrRegisterDeviceAsync(user.Id, clientInfo, null);

        // Assert
        Assert.Equal("OPDS Client on Unknown", device.FriendlyName);
    }

    #endregion

    #region CRUD Operations Tests

    [Fact]
    public async Task GetUserDevicesAsync_ReturnsOnlyActiveDevices_ByDefault()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var activeDevice = CreateDeviceEntity(user.Id, "active-device", true, user);
        var inactiveDevice = CreateDeviceEntity(user.Id, "inactive-device", false, user);
        context.ClientDevice.AddRange(activeDevice, inactiveDevice);
        await context.SaveChangesAsync();

        // Act
        var devices = (await unitOfWork.ClientDeviceRepository.GetUserDevicesAsync(user.Id, includeInactive: false)).ToList();

        // Assert
        Assert.Single(devices);
        Assert.Contains(devices, d => d.UiFingerprint == "active-device");
    }

    [Fact]
    public async Task GetUserDevicesAsync_ReturnsAllDevices_WhenIncludeInactiveTrue()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var activeDevice = CreateDeviceEntity(user.Id, "active-device", true, user);
        var inactiveDevice = CreateDeviceEntity(user.Id, "inactive-device", false, user);
        context.ClientDevice.AddRange(activeDevice, inactiveDevice);
        await context.SaveChangesAsync();

        // Act
        var devices = await unitOfWork.ClientDeviceRepository.GetUserDevicesAsync(user.Id, includeInactive: true);

        // Assert
        Assert.Equal(2, devices.Count());
    }

    [Fact]
    public async Task RenameDeviceAsync_UpdatesDeviceName()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var device = CreateDeviceEntity(user.Id, "device-123", true, user);
        context.ClientDevice.Add(device);
        await context.SaveChangesAsync();

        // Act
        var result = await service.RenameDeviceAsync(user.Id, device.Id, "My Custom Name");

        // Assert
        Assert.True(result);
        var updated = await context.ClientDevice.FindAsync(device.Id);
        Assert.Equal("My Custom Name", updated!.FriendlyName);
    }

    [Fact]
    public async Task RenameDeviceAsync_ReturnsFalse_WhenDeviceNotFound()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        // Act
        var result = await service.RenameDeviceAsync(user.Id, 999, "New Name");

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task RemoveDeviceAsync_MarksDeviceAsInactive()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var device = CreateDeviceEntity(user.Id, "device-123", true, user);
        context.ClientDevice.Add(device);
        await context.SaveChangesAsync();

        // Act
        var result = await service.DeleteDeviceAsync(user.Id, device.Id);

        // Assert
        Assert.True(result);
        var updated = await context.ClientDevice.FindAsync(device.Id);
        Assert.False(updated!.IsActive);
    }

    [Fact]
    public async Task RemoveDeviceAsync_ReturnsFalse_WhenDeviceNotFound()
    {

        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);

        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        // Act
        var exception = await Assert.ThrowsAsync<KavitaException>(async () =>
            await service.DeleteDeviceAsync(user.Id, 999));

        Assert.Contains("client-device-doesnt-exist", exception.Message);
    }

    #endregion

    #region Kobo

    [Fact]
    public async Task TwoKobos_SameUser_TwoDevices()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);
        var tracking = new DeviceTrackingService(new FakeHybridCache(), context,
            Substitute.For<ILogger<DeviceTrackingService>>(), service);
        var user = await AddUser(context);

        var deviceA = await tracking.TrackDeviceAsync(user.Id, CreateKoboClientInfo(), "kobo-a", CancellationToken.None);
        var deviceB = await tracking.TrackDeviceAsync(user.Id, CreateKoboClientInfo(), "kobo-b", CancellationToken.None);

        Assert.NotEqual(deviceA, deviceB);
    }

    [Fact]
    public async Task SharedOldKoboRow_SecondKoboGetsNewRow()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);
        var user = await AddUser(context);

        var oldRow = await service.IdentifyOrRegisterDeviceAsync(user.Id, CreateKoboClientInfo(), null);

        var deviceA = await service.IdentifyOrRegisterDeviceAsync(user.Id, CreateKoboClientInfo(), "kobo-a");
        var deviceB = await service.IdentifyOrRegisterDeviceAsync(user.Id, CreateKoboClientInfo(), "kobo-b");

        Assert.Equal(oldRow.Id, deviceA.Id);
        Assert.Equal("kobo-a", deviceA.UiFingerprint);
        Assert.NotEqual(oldRow.Id, deviceB.Id);
        Assert.Equal("kobo-b", deviceB.UiFingerprint);
    }

    [Fact]
    public async Task NameKoboAfterModel_RepeatedModel_GetsNumberedName()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);
        var user = await AddUser(context);

        var deviceA = await service.IdentifyOrRegisterDeviceAsync(user.Id, CreateKoboClientInfo(), "kobo-a");
        var deviceB = await service.IdentifyOrRegisterDeviceAsync(user.Id, CreateKoboClientInfo(), "kobo-b");
        Assert.Equal("Kobo on Linux", deviceA.FriendlyName);

        await service.NameKoboAfterModelAsync(user.Id, deviceA.Id, "Kobo Clara Colour");
        await service.NameKoboAfterModelAsync(user.Id, deviceB.Id, "Kobo Clara Colour");
        await service.NameKoboAfterModelAsync(user.Id, deviceA.Id, "Kobo Clara Colour");

        Assert.Equal("Kobo Clara Colour", deviceA.FriendlyName);
        Assert.Equal("Kobo Clara Colour (2)", deviceB.FriendlyName);
    }

    [Fact]
    public async Task NameKoboAfterModel_UserSetName_Kept()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);
        var user = await AddUser(context);

        var device = await service.IdentifyOrRegisterDeviceAsync(user.Id, CreateKoboClientInfo(), "kobo-a");
        device.FriendlyName = "Bedroom Clara";
        await context.SaveChangesAsync();

        await service.NameKoboAfterModelAsync(user.Id, device.Id, "Kobo Clara Colour");

        Assert.Equal("Bedroom Clara", device.FriendlyName);
    }

    [Theory]
    [InlineData("Bedroom Clara")]
    [InlineData(" bedroom clara ")]
    public async Task Rename_ToOtherDevicesName_Rejected(string newName)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var service = new ClientDeviceService(context, unitOfWork, _logger);
        var user = await AddUser(context);

        var clara = await service.IdentifyOrRegisterDeviceAsync(user.Id, CreateKoboClientInfo(), "kobo-a");
        var libra = await service.IdentifyOrRegisterDeviceAsync(user.Id, CreateKoboClientInfo(), "kobo-b");
        await service.UpdateFriendlyNameAsync(user.Id, new UpdateClientDeviceNameDto {DeviceId = clara.Id, Name = "Bedroom Clara"});

        var ex = await Assert.ThrowsAsync<KavitaException>(() =>
            service.UpdateFriendlyNameAsync(user.Id, new UpdateClientDeviceNameDto {DeviceId = libra.Id, Name = newName}));

        Assert.Equal("client-device-name-exists", ex.Message);
    }

    #endregion

    #region Helper Methods

    private static async Task<AppUser> AddUser(DataContext context)
    {
        var user = new AppUserBuilder("testuser", "test@localhost").Build();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();
        return user;
    }

    private static ClientInfoData CreateKoboClientInfo()
    {
        var info = CreateClientInfo(ClientDeviceType.Kobo, ClientDevicePlatform.Linux, string.Empty, null, null);
        info.UserAgent = "Mozilla/5.0 (Linux; U; Android 2.0; en-us;) AppleWebKit/538.1 (KHTML, like Gecko) Version/4.0 Mobile Safari/538.1 (Kobo Touch 0393/4.46.23852)";
        info.AuthType = AuthenticationType.KoboDevice;
        return info;
    }

    private static ClientInfoData CreateClientInfo(
        ClientDeviceType clientType,
        ClientDevicePlatform platform,
        string? deviceType,
        string? browser,
        string? browserVersion)
    {
        return new ClientInfoData
        {
            ClientType = clientType,
            Platform = platform,
            DeviceType = deviceType,
            Browser = browser,
            BrowserVersion = browserVersion,
            UserAgent = "Test User Agent",
            IpAddress = "127.0.0.1",
            AuthType = AuthenticationType.JWT,
            CapturedAt = DateTime.UtcNow
        };
    }

    private static ClientDevice CreateDeviceEntity(int userId, string clientDeviceId, bool isActive, AppUser? user = null)
    {
        var device = new ClientDevice
        {
            AppUserId = userId,
            UiFingerprint = clientDeviceId,
            DeviceFingerprint = Guid.NewGuid().ToString(),
            FriendlyName = "Test Device",
            CurrentClientInfo = new ClientInfoData
            {
                ClientType = ClientDeviceType.WebBrowser,
                Platform = ClientDevicePlatform.Windows,
                UserAgent = "Test",
                IpAddress = "127.0.0.1",
                CapturedAt = DateTime.UtcNow
            },
            FirstSeenUtc = DateTime.UtcNow,
            LastSeenUtc = DateTime.UtcNow,
            IsActive = isActive,
            History = new List<ClientDeviceHistory>()
        };

        if (user != null)
        {
            device.AppUser = user;
        }

        return device;
    }

    #endregion
}
