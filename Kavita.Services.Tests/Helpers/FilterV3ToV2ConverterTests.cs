using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v2.SortOptions;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Services.Helpers.SmartFilter;

namespace Kavita.Services.Tests.Helpers;

public class FilterV3ToV2ConverterTests
{
    private static SeriesFilterStatementDto Stmt(SeriesFilterField field, FilterComparison comparison, string value) =>
        new() { Field = field, Comparison = comparison, Value = value };

    private static FilterRuleDto Rule(string field, string value, FilterComparison comparison = FilterComparison.Contains) =>
        new() { Field = field, Comparison = comparison, Value = value };

    private static FilterGroupDto Group(FilterCombination op, params FilterNodeDto[] children) => new() { Op = op, Children = [.. children] };

    public static TheoryData<SeriesFilterV2Dto> V2Filters()
    {
        var genre = Stmt(SeriesFilterField.Genres, FilterComparison.Contains, "1");
        var tag = Stmt(SeriesFilterField.Tags, FilterComparison.MustContains, "2,3");
        var wantToRead = Stmt(SeriesFilterField.WantToRead, FilterComparison.Equal, "true");
        var library = Stmt(SeriesFilterField.Libraries, FilterComparison.Equal, "1");
        var otherLibrary = Stmt(SeriesFilterField.Libraries, FilterComparison.Equal, "2");
        var notLibrary = Stmt(SeriesFilterField.Libraries, FilterComparison.NotContains, "3");
        var noCollection = Stmt(SeriesFilterField.CollectionTags, FilterComparison.IsEmpty, "");
        var collapse = Stmt(SeriesFilterField.CollapseSeriesRelationships, FilterComparison.Equal, "false");

        var data = new TheoryData<SeriesFilterV2Dto>();
        foreach (var combination in new[] { FilterCombination.And, FilterCombination.Or })
        {
            foreach (var statements in new SeriesFilterStatementDto[][]
                     {
                         [], [genre], [wantToRead], [genre, tag], [genre, wantToRead], [genre, wantToRead, tag],
                         [library, genre, otherLibrary, tag, notLibrary], [noCollection, genre, tag], [collapse, genre, tag],
                     })
            {
                data.Add(new SeriesFilterV2Dto
                {
                    Name = "Test",
                    Combination = combination,
                    Statements = [.. statements],
                    SortOptions = new SeriesSortOptionDto { SortField = SeriesSortField.LastChapterAdded, IsAscending = false },
                    LimitTo = 12,
                });
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(V2Filters))]
    public void FilterThatStartedAsV2_GoesBackAndForth(SeriesFilterV2Dto original)
    {
        var v3 = FilterV2ToV3Converter.Convert(original);

        var v2 = FilterV3ToV2Converter.Convert(v3);

        Assert.NotNull(v2);
        Assert.Equal(SmartFilterV3Encoder.Encode(v3), SmartFilterV3Encoder.Encode(FilterV2ToV3Converter.Convert(v2)));
    }

    public static TheoryData<FilterGroupDto> V3OnlyFilters() =>
    [
        // Drama and (Romance or Comedy) has two kinds of And members, but Genres is not one v2 keeps outside the Or
        Group(FilterCombination.And, Rule("series.genres", "1"), Group(FilterCombination.Or, Rule("series.genres", "2"), Rule("series.genres", "3"))),
        // v2 reads Or with Want to Read, a collection or a library as And
        Group(FilterCombination.Or, Rule("series.wantToRead", "true", FilterComparison.Equal), Rule("series.genres", "1")),
        // v2 merges library rules into "in either"
        Group(FilterCombination.And, Rule("series.libraries", "1"), Rule("series.libraries", "2")),
        Group(FilterCombination.Or, Rule("series.tags", "1"), Group(FilterCombination.And, Rule("series.genres", "2"), Rule("series.genres", "3"))),
        // Old clients do not know the field
        Group(FilterCombination.And, Rule("series.genres", "1"), Rule("series.missing", "series.tags")),
        Group(FilterCombination.And, Rule("series.isMatched", "true", FilterComparison.Equal)),
    ];

    [Fact]
    public void V3OnlySort_ReturnsNull()
    {
        var v3 = new FilterV3Dto { Root = Group(FilterCombination.And), Sort = SeriesFieldKeys.Sort(SeriesSortField.CommunityRating) };

        Assert.Null(FilterV3ToV2Converter.Convert(v3));
    }

    [Theory]
    [MemberData(nameof(V3OnlyFilters))]
    public void FilterV2WouldReadDifferently_ReturnsNull(FilterGroupDto root)
    {
        Assert.Null(FilterV3ToV2Converter.Convert(new FilterV3Dto { Root = root }));
    }

    [Fact]
    public void GroupsThatChangeNothing_AreFlattened()
    {
        var v2 = FilterV3ToV2Converter.Convert(new FilterV3Dto
        {
            Root = Group(FilterCombination.And, Rule("series.libraries", "1", FilterComparison.Equal), Group(FilterCombination.Or),
                Group(FilterCombination.Or, Rule("series.genres", "1")), Group(FilterCombination.And, Rule("series.tags", "2"), Rule("series.tags", "3"))),
        });

        var series = Assert.IsType<SeriesFilterV2Dto>(v2);
        Assert.Equal(FilterCombination.And, series.Combination);
        Assert.Equal([SeriesFilterField.Libraries, SeriesFilterField.Genres, SeriesFilterField.Tags, SeriesFilterField.Tags], series.Statements.Select(s => s.Field));
    }
}
