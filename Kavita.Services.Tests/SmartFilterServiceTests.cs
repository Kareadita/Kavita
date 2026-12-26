using Kavita.API.Services;
using Kavita.API.Services.SignalR;
using Kavita.Common;
using Kavita.Database;
using Kavita.Database.Tests;
using Kavita.Models;
using Kavita.Models.Builders;
using Kavita.Models.Constants;
using Kavita.Models.DTOs.Dashboard;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.User;
using Kavita.Services.Helpers.SmartFilter;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests;

public class SmartFilterServiceTests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    private static readonly FilterRuleDto Drama = new() { Field = "series.genres", Comparison = FilterComparison.Contains, Value = "1" };
    private static readonly FilterRuleDto Comedy = new() { Field = "series.genres", Comparison = FilterComparison.Contains, Value = "2" };
    private static readonly FilterRuleDto Romance = new() { Field = "series.genres", Comparison = FilterComparison.Contains, Value = "3" };

    private static FilterV3Dto Nested(string name) => new()
    {
        Name = name,
        Root = new FilterGroupDto { Children = [Drama, new FilterGroupDto { Op = FilterCombination.Or, Children = [Comedy, Romance] }] },
    };

    private static SeriesFilterV2Dto FlatV2(string name) => new()
    {
        Name = name,
        Statements = [new SeriesFilterStatementDto { Field = SeriesFilterField.Genres, Comparison = FilterComparison.Contains, Value = "1" }],
    };

    private async Task<TestSetup> Setup()
    {
        var (unitOfWork, context, mapper) = await CreateDatabase();
        var user = new AppUserBuilder("reader", "reader@localhost").Build();
        user.DashboardStreams = Defaults.DefaultStreams.Select(mapper.Map<AppUserDashboardStream, AppUserDashboardStream>).ToList();
        user.SideNavStreams = Defaults.DefaultSideNavStreams.Select(mapper.Map<AppUserSideNavStream, AppUserSideNavStream>).ToList();
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        var streams = new StreamService(unitOfWork, Substitute.For<IEventHub>(), Substitute.For<ILocalizationService>(), Substitute.For<ILogger<StreamService>>());

        return new TestSetup(new SmartFilterService(unitOfWork, mapper, Substitute.For<IEventHub>()), streams, context, user.Id);
    }

    private static async Task<int> AddUser(DataContext context, string name)
    {
        var user = new AppUserBuilder(name, $"{name}@localhost").Build();
        user.DashboardStreams = [new AppUserDashboardStream { Name = "on-deck", IsProvided = true, StreamType = DashboardStreamType.OnDeck }];
        user.SideNavStreams = [new AppUserSideNavStream { Name = "want-to-read", IsProvided = true, StreamType = SideNavStreamType.WantToRead }];
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        return user.Id;
    }

    private static PromoteSmartFiltersDto Promotion(bool promoted, params int[] ids) => new() { SmartFilterIds = ids, Promoted = promoted };

    [Fact]
    public async Task PrivateFilter_OfAnotherUser_CannotBeListedOrPinned()
    {
        var (filters, streams, context, ownerId) = await Setup();
        var otherId = await AddUser(context, "other");
        var filterId = (await filters.SaveFilter(ownerId, Nested("Unread"))).Id;

        Assert.Empty(await filters.GetFiltersV3(otherId));
        await Assert.ThrowsAsync<KavitaNotFoundException>(() => streams.CreateDashboardStreamFromSmartFilter(otherId, filterId));
        await Assert.ThrowsAsync<KavitaNotFoundException>(() => streams.CreateSideNavStreamFromSmartFilter(otherId, filterId));

        await filters.UpdatePromotion(ownerId, false, Promotion(true, filterId));

        var listed = Assert.Single(await filters.GetFiltersV3(otherId));
        Assert.True(listed.Promoted);
        Assert.Equal("reader", listed.Owner);
        await streams.CreateDashboardStreamFromSmartFilter(otherId, filterId);
        await streams.CreateSideNavStreamFromSmartFilter(otherId, filterId);
    }

    [Fact]
    public async Task Promotion_OnlyTheOwnerPromotes_AdminsCanOnlyUnPromote()
    {
        var (filters, _, context, ownerId) = await Setup();
        var otherId = await AddUser(context, "other");
        var filterId = (await filters.SaveFilter(ownerId, Nested("Unread"))).Id;

        await Assert.ThrowsAsync<KavitaNotFoundException>(() => filters.UpdatePromotion(otherId, false, Promotion(true, filterId)));
        await Assert.ThrowsAsync<KavitaNotFoundException>(() => filters.UpdatePromotion(otherId, true, Promotion(true, filterId)));
        await filters.UpdatePromotion(ownerId, false, Promotion(true, filterId));

        await Assert.ThrowsAsync<KavitaNotFoundException>(() => filters.UpdatePromotion(otherId, false, Promotion(false, filterId)));
        await Assert.ThrowsAsync<KavitaNotFoundException>(() => filters.DeleteFilter(otherId, filterId));
        await Assert.ThrowsAsync<KavitaException>(() => filters.RenameFilter(otherId, filterId, "Mine now"));
        await filters.UpdatePromotion(otherId, true, Promotion(false, filterId));

        Assert.False((await context.AppUserSmartFilter.AsNoTracking().SingleAsync()).Promoted);
    }

    [Fact]
    public async Task UnPromote_RemovesOtherUsersPinsAndKeepsTheOwners()
    {
        var (filters, streams, context, ownerId) = await Setup();
        var otherId = await AddUser(context, "other");
        var filterId = (await filters.SaveFilter(ownerId, Nested("Unread"))).Id;
        await filters.UpdatePromotion(ownerId, false, Promotion(true, filterId));
        foreach (var userId in new[] { ownerId, otherId })
        {
            await streams.CreateDashboardStreamFromSmartFilter(userId, filterId);
            await streams.CreateSideNavStreamFromSmartFilter(userId, filterId);
        }

        await filters.UpdatePromotion(ownerId, false, Promotion(false, filterId));

        Assert.Equal(ownerId, (await context.AppUserDashboardStream.AsNoTracking().SingleAsync(s => s.SmartFilter != null)).AppUserId);
        Assert.Equal(ownerId, (await context.AppUserSideNavStream.AsNoTracking().SingleAsync(s => s.SmartFilter != null)).AppUserId);
    }

    [Fact]
    public async Task AdminOnlyRule_CannotBePromotedOrSavedIntoAPromotedFilter()
    {
        var (filters, _, context, _) = await Setup();
        var admin = new AppUserBuilder("admin", "admin@localhost").WithRole(PolicyConstants.AdminRole).Build();
        context.AppUser.Add(admin);
        await context.SaveChangesAsync();
        FilterV3Dto Failed(string name) => new()
        {
            Name = name,
            Root = new FilterGroupDto { Children = [new FilterRuleDto { Field = "series.matchFailed", Comparison = FilterComparison.Equal, Value = "true" }] },
        };
        var failedId = (await filters.SaveFilter(admin.Id, Failed("Failed"))).Id;
        await filters.UpdatePromotion(admin.Id, true, Promotion(true, (await filters.SaveFilter(admin.Id, Nested("Shared"))).Id));

        var promoting = await Assert.ThrowsAsync<KavitaException>(() => filters.UpdatePromotion(admin.Id, true, Promotion(true, failedId)));
        var saving = await Assert.ThrowsAsync<KavitaException>(() => filters.SaveFilter(admin.Id, Failed("Shared")));

        Assert.Equal("smart-filter-promoted-admin-only", promoting.Message);
        Assert.Equal("smart-filter-promoted-admin-only", saving.Message);
    }

    [Fact]
    public async Task Promote_NamesTheOwnersPrivateListsTheFilterUses()
    {
        var (filters, _, context, ownerId) = await Setup();
        var otherId = await AddUser(context, "other");
        var mine = new AppUserCollectionBuilder("Batman Events").Build();
        mine.AppUserId = ownerId;
        var shared = new AppUserCollectionBuilder("Shared", promoted: true).Build();
        shared.AppUserId = ownerId;
        var someoneElses = new AppUserCollectionBuilder("Secret").Build();
        someoneElses.AppUserId = otherId;
        context.AppUserCollection.AddRange(mine, shared, someoneElses);
        var list = new ReadingListBuilder("Reading Order").WithAppUserId(ownerId).Build();
        context.ReadingList.Add(list);
        await context.SaveChangesAsync();
        var filterId = (await filters.SaveFilter(ownerId, new FilterV3Dto
        {
            Name = "Events",
            Root = new FilterGroupDto
            {
                Children =
                [
                    new FilterRuleDto { Field = "series.collectionTags", Comparison = FilterComparison.Contains, Value = $"{mine.Id},{shared.Id},{someoneElses.Id}" },
                    new FilterGroupDto { Children = [new FilterRuleDto { Field = "series.readingLists", Comparison = FilterComparison.Contains, Value = $"{list.Id}" }] },
                ],
            },
        })).Id;

        var privateLists = await filters.UpdatePromotion(ownerId, false, Promotion(true, filterId));

        Assert.Equal(["Batman Events", "Reading Order"], privateLists.Select(l => l.Name));
        Assert.All(privateLists, l => Assert.Equal(filterId, l.SmartFilterId));
    }

    [Fact]
    public async Task DeletingTheOwner_GivesEachUserWhoPinnedTheFilterOneCopy()
    {
        var (filters, streams, context, ownerId) = await Setup();
        var otherId = await AddUser(context, "other");
        var notPinnedId = await AddUser(context, "notpinned");
        await filters.SaveFilter(otherId, FlatV2("unread"));
        var filterId = (await filters.SaveFilter(ownerId, Nested("Unread"))).Id;
        await filters.SaveFilter(ownerId, FlatV2("Not pinned"));
        await filters.UpdatePromotion(ownerId, false, Promotion(true, filterId));
        foreach (var userId in new[] { ownerId, otherId })
        {
            await streams.CreateDashboardStreamFromSmartFilter(userId, filterId);
            await streams.CreateSideNavStreamFromSmartFilter(userId, filterId);
        }
        var stored = (await context.AppUserSmartFilter.AsNoTracking().SingleAsync(f => f.Id == filterId)).Filter;
        context.ChangeTracker.Clear();

        var owner = await context.AppUser.SingleAsync(u => u.Id == ownerId);
        var movedUserIds = await filters.HandOverPinnedFilters(ownerId);
        context.AppUser.Remove(owner);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        Assert.Equal([otherId], movedUserIds);
        Assert.Empty(await filters.GetFiltersV3(notPinnedId));
        var copy = await context.AppUserSmartFilter.SingleAsync(f => f.Name == "Unread (2)");
        Assert.Equal(otherId, copy.AppUserId);
        Assert.Equal(stored, copy.Filter);
        Assert.False(copy.Promoted);
        Assert.Equal(2, await context.AppUserSmartFilter.CountAsync());
        Assert.Equal("Unread (2)", Assert.Single(await streams.GetDashboardStreams(otherId), s => s.SmartFilterId == copy.Id).Name);
        Assert.Equal("Unread (2)", Assert.Single(await streams.GetSidenavStreams(otherId), s => s.SmartFilterId == copy.Id).Name);
    }

    [Fact]
    public async Task SavedThroughV2_IsStoredAsV3AndListedInBoth()
    {
        var (filters, _, context, userId) = await Setup();

        await filters.SaveFilter(userId, FlatV2("Drama"));

        Assert.StartsWith(SmartFilterV3Encoder.Prefix, (await context.AppUserSmartFilter.SingleAsync()).Filter);
        Assert.StartsWith(SmartFilterV3Encoder.Prefix, Assert.Single(await filters.GetFiltersV3(userId)).Filter);
        var v2 = Assert.IsType<SeriesFilterV2Dto>(SmartFilterHelper.Decode(Assert.Single(await filters.GetFilters(userId)).Filter));
        Assert.Equal("1", Assert.Single(v2.Statements).Value);
    }

    [Fact]
    public async Task AdminOnlyField_NonAdmin_CannotSaveThroughV2OrV3()
    {
        var (filters, _, context, userId) = await Setup();
        var v3 = new FilterV3Dto
        {
            Name = "Failed",
            Root = new FilterGroupDto { Children = [new FilterRuleDto { Field = "series.matchFailed", Comparison = FilterComparison.Equal, Value = "true" }] },
        };
        var v2 = new SeriesFilterV2Dto
        {
            Name = "Failed",
            Statements = [new SeriesFilterStatementDto { Field = SeriesFilterField.MatchFailed, Comparison = FilterComparison.Equal, Value = "true" }],
        };

        Assert.Equal("smart-filter-invalid", (await Assert.ThrowsAsync<KavitaException>(() => filters.SaveFilter(userId, v2))).Message);
        Assert.Equal("smart-filter-invalid", (await Assert.ThrowsAsync<KavitaException>(() => filters.SaveFilter(userId, v3))).Message);
        Assert.Empty(context.AppUserSmartFilter);
    }

    [Fact]
    public async Task NestedFilter_IsLeftOutOfTheV2ListAndCannotBeOverwrittenByV2()
    {
        var (filters, _, context, userId) = await Setup();
        await filters.SaveFilter(userId, Nested("Date night"));
        var stored = (await context.AppUserSmartFilter.SingleAsync()).Filter;

        Assert.Empty(await filters.GetFilters(userId));
        Assert.Single(await filters.GetFiltersV3(userId));
        var ex = await Assert.ThrowsAsync<KavitaException>(() => filters.SaveFilter(userId, FlatV2("date night")));

        Assert.Equal("smart-filter-not-editable-in-v2", ex.Message);
        Assert.Equal(stored, (await context.AppUserSmartFilter.AsNoTracking().SingleAsync()).Filter);
    }

    [Fact]
    public async Task NestedFilterOnStreams_GivesV2AFilterThatMatchesNothing()
    {
        var (filters, streams, context, userId) = await Setup();
        await filters.SaveFilter(userId, Nested("Date night"));
        var filterId = (await context.AppUserSmartFilter.SingleAsync()).Id;

        var created = await streams.CreateDashboardStreamFromSmartFilter(userId, filterId);
        await streams.CreateSideNavStreamFromSmartFilter(userId, filterId);

        var dashboard = Assert.Single(await streams.GetDashboardStreams(userId), s => s.SmartFilterId == filterId);
        var sideNav = Assert.Single(await streams.GetSidenavStreams(userId), s => s.SmartFilterId == filterId);
        Assert.Equal(dashboard.SmartFilterEncoded, created.SmartFilterEncoded);
        Assert.Equal(dashboard.SmartFilterV3, created.SmartFilterV3);
        Assert.Equal(2, SmartFilterV3Encoder.Decode(sideNav.SmartFilterV3).Root.Children.Count);

        // An empty string would decode to no rules and show the whole library
        foreach (var encoded in new[] { dashboard.SmartFilterEncoded, sideNav.SmartFilterEncoded })
        {
            var v2 = Assert.IsType<SeriesFilterV2Dto>(SmartFilterHelper.Decode(encoded));
            var statement = Assert.Single(v2.Statements);
            Assert.Equal(SeriesFilterField.Libraries, statement.Field);
            Assert.Equal("0", statement.Value);
        }
    }

    [Fact]
    public async Task RenamedFilter_StringsCarryTheNewName()
    {
        var (filters, _, context, userId) = await Setup();
        await filters.SaveFilter(userId, FlatV2("Old"));
        var row = await context.AppUserSmartFilter.SingleAsync();
        row.Name = "New";
        await context.SaveChangesAsync();

        Assert.Equal("New", SmartFilterHelper.Decode((await filters.GetFilters(userId))[0].Filter).Name);
        Assert.Equal("New", SmartFilterV3Encoder.Decode((await filters.GetFiltersV3(userId))[0].Filter).Name);
    }

    [Fact]
    public async Task SavingAnotherTypeUnderTheSameName_UpdatesTheEntityType()
    {
        var (filters, _, context, userId) = await Setup();
        await filters.SaveFilter(userId, FlatV2("Mine"));

        await filters.SaveFilter(userId, new ReadingListFilterDto { Name = "Mine" });

        Assert.Equal(FilterEntityType.ReadingList, (await context.AppUserSmartFilter.SingleAsync()).EntityType);
        Assert.Equal(FilterEntityType.ReadingList, SmartFilterV3Encoder.Decode(Assert.Single(await filters.GetFiltersV3(userId)).Filter).Entity);
        Assert.Single(await filters.GetFilters(userId));
    }

    private sealed record TestSetup(SmartFilterService Filters, StreamService Streams, DataContext Context, int UserId);
}
