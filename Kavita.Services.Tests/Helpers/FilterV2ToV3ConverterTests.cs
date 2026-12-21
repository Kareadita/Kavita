using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.Filtering.v2.SortOptions;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Services.Helpers.SmartFilter;

namespace Kavita.Services.Tests.Helpers;

public class FilterV2ToV3ConverterTests
{
    private static SeriesFilterStatementDto Stmt(SeriesFilterField field, FilterComparison comparison, string value) =>
        new() { Field = field, Comparison = comparison, Value = value };

    private static SeriesFilterV2Dto Filter(FilterCombination combination, params SeriesFilterStatementDto[] statements) =>
        new() { Combination = combination, Statements = [.. statements] };

    private static FilterRuleDto AsRule(FilterNodeDto node) => Assert.IsType<FilterRuleDto>(node);

    [Fact]
    public void And_KeepsRulesInOrder()
    {
        var result = FilterV2ToV3Converter.Convert(Filter(FilterCombination.And,
            Stmt(SeriesFilterField.Genres, FilterComparison.Contains, "1"),
            Stmt(SeriesFilterField.WantToRead, FilterComparison.Equal, "true"),
            Stmt(SeriesFilterField.Writers, FilterComparison.Contains, "9")));

        Assert.Equal(FilterCombination.And, result.Root.Op);
        Assert.Equal(["series.genres", "series.wantToRead", "series.writers"], result.Root.Children.Select(c => AsRule(c).Field));
    }

    [Fact]
    public void Or_WithoutAlwaysAndFields_StaysOr()
    {
        var result = FilterV2ToV3Converter.Convert(Filter(FilterCombination.Or,
            Stmt(SeriesFilterField.Genres, FilterComparison.Contains, "1"),
            Stmt(SeriesFilterField.Tags, FilterComparison.Contains, "2")));

        Assert.Equal(FilterCombination.Or, result.Root.Op);
        Assert.Equal(2, result.Root.Children.Count);
    }

    [Fact]
    public void Or_WantToReadWithOneRule_BecomesAnd()
    {
        var result = FilterV2ToV3Converter.Convert(Filter(FilterCombination.Or,
            Stmt(SeriesFilterField.WantToRead, FilterComparison.Equal, "true"),
            Stmt(SeriesFilterField.Genres, FilterComparison.Contains, "1")));

        Assert.Equal(FilterCombination.And, result.Root.Op);
        Assert.Equal(["series.wantToRead", "series.genres"], result.Root.Children.Select(c => AsRule(c).Field));
    }

    [Fact]
    public void Or_CollectionWithTwoRules_WrapsRulesInOrGroup()
    {
        var result = FilterV2ToV3Converter.Convert(Filter(FilterCombination.Or,
            Stmt(SeriesFilterField.Genres, FilterComparison.Contains, "1"),
            Stmt(SeriesFilterField.CollectionTags, FilterComparison.Contains, "4"),
            Stmt(SeriesFilterField.Tags, FilterComparison.Contains, "2")));

        Assert.Equal(FilterCombination.And, result.Root.Op);
        Assert.Equal("series.collectionTags", AsRule(result.Root.Children[0]).Field);
        var group = Assert.IsType<FilterGroupDto>(result.Root.Children[1]);
        Assert.Equal(FilterCombination.Or, group.Op);
        Assert.Equal(["series.genres", "series.tags"], group.Children.Select(c => AsRule(c).Field));
    }

    [Fact]
    public void WantToReadFalse_StaysFalse()
    {
        var result = FilterV2ToV3Converter.Convert(Filter(FilterCombination.Or,
            Stmt(SeriesFilterField.WantToRead, FilterComparison.Equal, "false"),
            Stmt(SeriesFilterField.Genres, FilterComparison.Contains, "1")));

        Assert.Equal("false", AsRule(result.Root.Children[0]).Value);
    }

    [Fact]
    public void Libraries_MergedIntoOneIncludeAndOneExclude()
    {
        var result = FilterV2ToV3Converter.Convert(Filter(FilterCombination.Or,
            Stmt(SeriesFilterField.Libraries, FilterComparison.Equal, "1"),
            Stmt(SeriesFilterField.Genres, FilterComparison.Contains, "5"),
            Stmt(SeriesFilterField.Libraries, FilterComparison.Contains, "2,1"),
            Stmt(SeriesFilterField.Libraries, FilterComparison.NotContains, "3")));

        Assert.Equal(FilterCombination.And, result.Root.Op);
        Assert.Equal(3, result.Root.Children.Count);

        var include = AsRule(result.Root.Children[0]);
        Assert.Equal("series.libraries", include.Field);
        Assert.Equal(FilterComparison.Contains, include.Comparison);
        Assert.Equal("1,2", include.Value);

        var exclude = AsRule(result.Root.Children[1]);
        Assert.Equal(FilterComparison.NotContains, exclude.Comparison);
        Assert.Equal("3", exclude.Value);

        Assert.Equal("series.genres", AsRule(result.Root.Children[2]).Field);
    }

    [Fact]
    public void Collapse_BecomesSettingNotRule()
    {
        var result = FilterV2ToV3Converter.Convert(Filter(FilterCombination.And,
            Stmt(SeriesFilterField.CollapseSeriesRelationships, FilterComparison.Equal, "true"),
            Stmt(SeriesFilterField.Genres, FilterComparison.Contains, "1")));

        Assert.True(result.CollapseSeriesRelationships);
        Assert.Equal("series.genres", AsRule(Assert.Single(result.Root.Children)).Field);
    }

    [Fact]
    public void Collapse_Missing_IsNullSoUserPreferenceApplies()
    {
        var result = FilterV2ToV3Converter.Convert(Filter(FilterCombination.And,
            Stmt(SeriesFilterField.Genres, FilterComparison.Contains, "1")));

        Assert.Null(result.CollapseSeriesRelationships);
    }

    [Fact]
    public void SortAndLimit_Carried()
    {
        var filter = Filter(FilterCombination.And);
        filter.SortOptions = new SeriesSortOptionDto { SortField = SeriesSortField.LastChapterAdded, IsAscending = false };
        filter.LimitTo = 10;
        filter.Name = "Recent";

        var result = FilterV2ToV3Converter.Convert(filter);

        Assert.Equal("series.lastChapterAdded", result.Sort!.Field);
        Assert.False(result.Sort.IsAscending);
        Assert.Equal(10, result.Limit);
        Assert.Equal("Recent", result.Name);
    }

    [Fact]
    public void Sort_Missing_IsNull()
    {
        Assert.Null(FilterV2ToV3Converter.Convert(Filter(FilterCombination.And)).Sort);
    }

    [Fact]
    public void Person_RoleNames_BecomeIds()
    {
        var result = FilterV2ToV3Converter.Convert(new PersonFilterDto
        {
            Statements = [new PersonFilterStatementDto { Field = PersonFilterField.Role, Comparison = FilterComparison.Contains, Value = "Writer, 8" }],
        });

        Assert.Equal("3,8", AsRule(Assert.Single(result.Root.Children)).Value);
    }

    [Fact]
    public void Annotation_V2SpoilerHidesSpoilers_FalseFiltersNothing()
    {
        var result = FilterV2ToV3Converter.Convert(new AnnotationFilterDto
        {
            Statements =
            [
                new AnnotationFilterStatementDto { Field = AnnotationFilterField.Spoiler, Comparison = FilterComparison.Equal, Value = "true" },
                new AnnotationFilterStatementDto { Field = AnnotationFilterField.Spoiler, Comparison = FilterComparison.Equal, Value = "false" },
            ],
        });

        var rule = AsRule(Assert.Single(result.Root.Children));
        Assert.Equal(("annotation.spoiler", "false"), (rule.Field, rule.Value));
    }
}
