using Kavita.Database.Tests;
using Kavita.Models.Builders;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.Entities.User;
using Kavita.Server.ManualMigrations.v1._0._0;
using Kavita.Services.Helpers.SmartFilter;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Server.Tests.ManualMigrations;

public class ManualMigrateSmartFiltersToV3Tests(ITestOutputHelper testOutputHelper) : AbstractDbTest(testOutputHelper)
{
    private static string SeriesFilter(params SeriesFilterStatementDto[] statements) =>
        SmartFilterHelper.Encode(new SeriesFilterV2Dto { Name = "Any", Combination = FilterCombination.Or, Statements = [.. statements] });

    private static SeriesFilterStatementDto Stmt(SeriesFilterField field, string value) =>
        new() { Field = field, Comparison = FilterComparison.Contains, Value = value };

    [Fact]
    public async Task SeriesRowsBecomeV3_AndABadRowDoesNotStopTheRest()
    {
        var (_, context, _) = await CreateDatabase();
        var user = new AppUserBuilder("reader", "reader@localhost").Build();
        var tooLarge = SeriesFilter([.. Enumerable.Range(1, 101).Select(i => Stmt(SeriesFilterField.Genres, $"{i}"))]);
        var readingList = SmartFilterHelper.Encode(new ReadingListFilterDto { Name = "Lists" });
        user.SmartFilters =
        [
            new AppUserSmartFilter { Name = "Too large", EntityType = FilterEntityType.Series, Filter = tooLarge },
            // Saving a reading list filter over a series one used to leave the type as Series
            new AppUserSmartFilter { Name = "Lists", EntityType = FilterEntityType.Series, Filter = readingList },
            new AppUserSmartFilter
            {
                Name = "Good", EntityType = FilterEntityType.Series,
                Filter = SeriesFilter(Stmt(SeriesFilterField.WantToRead, "true"), Stmt(SeriesFilterField.Genres, "5")),
            },
        ];
        context.AppUser.Add(user);
        await context.SaveChangesAsync();

        await new ManualMigrateSmartFiltersToV3().RunAsync(context, Substitute.For<ILogger<Program>>());
        context.ChangeTracker.Clear();

        var rows = await context.AppUserSmartFilter.AsNoTracking().ToDictionaryAsync(f => f.Name);
        Assert.Equal(tooLarge, rows["Too large"].Filter);
        Assert.Equal(readingList, rows["Lists"].Filter);
        Assert.Equal(FilterEntityType.ReadingList, rows["Lists"].EntityType);

        Assert.StartsWith(SmartFilterV3Encoder.Prefix, rows["Good"].Filter);
        var good = SmartFilterV3Encoder.Decode(rows["Good"].Filter);
        Assert.Equal("Good", good.Name);
        Assert.Equal(FilterCombination.And, good.Root.Op);
        Assert.Equal(2, good.Root.Children.Count);
    }
}
