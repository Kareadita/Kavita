using Kavita.API.Services;
using Kavita.API.Services.SignalR;
using Kavita.Common;
using Kavita.Database;
using Kavita.Database.Tests;
using Kavita.Models;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;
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

        return new TestSetup(new SmartFilterService(unitOfWork), streams, context, user.Id);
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
