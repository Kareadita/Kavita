using Kavita.Models.DTOs.KavitaPlus.License;
using Kavita.Models.DTOs.Stats.V3;
using Kavita.Models.Entities;

namespace Kavita.Services.Tests;

public class StatsServiceTests
{
    [Theory]
    [InlineData(KavitaPlusSubscriptionState.Active, KavitaPlusState.Active)]
    [InlineData(KavitaPlusSubscriptionState.Cancelled, KavitaPlusState.Expired)]
    [InlineData(KavitaPlusSubscriptionState.Paused, KavitaPlusState.Paused)]
    [InlineData(KavitaPlusSubscriptionState.Cancelling, KavitaPlusState.Cancelling)]
    [InlineData(KavitaPlusSubscriptionState.Expired, KavitaPlusState.Expired)]
    public void ToStatsKavitaPlusState_MapsByName(KavitaPlusSubscriptionState state, KavitaPlusState expected)
    {
        Assert.Equal(expected, StatsService.ToStatsKavitaPlusState(state));
    }

    [Theory]
    [InlineData("Kobo Libra 2", "Kobo Libra 2")]
    [InlineData("Kobo Clara Colour", "Kobo Clara Colour")]
    [InlineData("Joe's Kobo at 12 Main St", "Redacted")]
    [InlineData("Kobo 0123456789012345678901234567890123456789", "Redacted")]
    [InlineData("unknown", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void KoboModelForStats_FiltersFreeText(string? model, string? expected)
    {
        Assert.Equal(expected, StatsService.KoboModelForStats(model));
    }

    [Fact]
    public void OnNetworkMountForStats_NoMountsDetected_IsNullNotFalse()
    {
        Assert.Null(StatsService.OnNetworkMountForStats(new LibraryFolderWatchState()));
    }

    [Theory]
    [InlineData(LibraryFolderWatchState.MountResult.Network, true)]
    [InlineData(LibraryFolderWatchState.MountResult.Watching, false)]
    [InlineData(LibraryFolderWatchState.MountResult.Failed, false)]
    public void OnNetworkMountForStats_DetectedMount(LibraryFolderWatchState.MountResult result, bool expected)
    {
        var state = new LibraryFolderWatchState { Mounts = [new LibraryFolderWatchState.MountEntry { Fingerprint = "a", Result = result }] };

        Assert.Equal(expected, StatsService.OnNetworkMountForStats(state));
    }

    [Fact]
    public void OnNetworkMountForStats_OneNetworkRootAmongLocal_IsTrue()
    {
        var state = new LibraryFolderWatchState
        {
            Mounts =
            [
                new LibraryFolderWatchState.MountEntry { Fingerprint = "a", Result = LibraryFolderWatchState.MountResult.Watching },
                new LibraryFolderWatchState.MountEntry { Fingerprint = "b", Result = LibraryFolderWatchState.MountResult.Network },
            ]
        };

        Assert.True(StatsService.OnNetworkMountForStats(state));
    }
}
