using System.Buffers.Text;
using System.Text;
using Kavita.Common;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Services.Helpers.SmartFilter;

namespace Kavita.Services.Tests.Helpers;

public class SmartFilterV3EncoderTests
{
    private static string EncodeJson(string json) => SmartFilterV3Encoder.Prefix + Base64Url.EncodeToString(Encoding.UTF8.GetBytes(json));

    private static FilterRuleDto Rule(string field, FilterComparison comparison, string value) =>
        new() { Field = field, Comparison = comparison, Value = value };

    [Fact]
    public void Encode_Decode_RoundTrips_KeepingChildOrder()
    {
        var filter = new FilterV3Dto
        {
            Name = "Unread Tom King",
            Root = new FilterGroupDto
            {
                Op = FilterCombination.And,
                Children =
                [
                    Rule("series.genres", FilterComparison.Contains, "12"),
                    new FilterGroupDto
                    {
                        Op = FilterCombination.Or,
                        Children = [Rule("series.writers", FilterComparison.Contains, "381"), Rule("series.writers", FilterComparison.Contains, "77")],
                    },
                    Rule("series.readProgress", FilterComparison.Equal, "0"),
                ],
            },
            Sort = new FilterSortDto { Field = "series.sortName", IsAscending = false },
            Limit = 20,
        };

        var decoded = SmartFilterV3Encoder.Decode(SmartFilterV3Encoder.Encode(filter));

        Assert.Equal("Unread Tom King", decoded.Name);
        Assert.Equal(20, decoded.Limit);
        Assert.Equal("series.sortName", decoded.Sort!.Field);
        Assert.False(decoded.Sort.IsAscending);
        Assert.Null(decoded.CollapseSeriesRelationships);

        var children = decoded.Root.Children;
        Assert.Equal(3, children.Count);
        Assert.Equal("series.genres", Assert.IsType<FilterRuleDto>(children[0]).Field);
        var group = Assert.IsType<FilterGroupDto>(children[1]);
        Assert.Equal(FilterCombination.Or, group.Op);
        Assert.Equal(2, group.Children.Count);
        Assert.Equal("series.readProgress", Assert.IsType<FilterRuleDto>(children[2]).Field);
    }

    [Fact]
    public void Encode_WritesEnumsAsCamelCaseNames()
    {
        var filter = new FilterV3Dto { Root = new FilterGroupDto { Children = [Rule("series.genres", FilterComparison.MustContains, "1")] } };

        var json = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(SmartFilterV3Encoder.Encode(filter).AsSpan(SmartFilterV3Encoder.Prefix.Length)));

        Assert.Contains("\"v\":3", json);
        Assert.Contains("\"entity\":\"series\"", json);
        Assert.Contains("\"op\":\"and\"", json);
        Assert.Contains("\"type\":\"rule\"", json);
        Assert.Contains("\"comparison\":\"mustContains\"", json);
    }

    [Fact]
    public void Decode_TypeAfterOtherProperties_Reads()
    {
        var encoded = EncodeJson("""{"v":3,"entity":"series","root":{"op":"or","children":[{"field":"series.genres","comparison":"contains","value":"1","type":"rule"}]}}""");

        var filter = SmartFilterV3Encoder.Decode(encoded);

        Assert.Equal("series.genres", Assert.IsType<FilterRuleDto>(Assert.Single(filter.Root.Children)).Field);
    }

    [Theory]
    [InlineData("""{"v":3,"root":{"op":"and","children":[{"field":"series.genres","comparison":"contains","value":"1"}]}}""")]
    [InlineData("""{"v":3,"root":{"op":"and","children":[{"type":"rule","field":"series.genres","comparison":5,"value":"1"}]}}""")]
    [InlineData("""{"v":3,"root":{"op":"and","children":[{"type":"banana"}]}}""")]
    [InlineData("""{"v":4,"root":{"op":"and","children":[]}}""")]
    public void Decode_InvalidJson_ThrowsInvalidFilter(string json)
    {
        var ex = Assert.Throws<KavitaException>(() => SmartFilterV3Encoder.Decode(EncodeJson(json)));
        Assert.Equal("smart-filter-invalid", ex.Message);
    }

    [Fact]
    public void Decode_Truncated_ThrowsInvalidFilter()
    {
        var filter = new FilterV3Dto { Root = new FilterGroupDto { Children = [Rule("series.genres", FilterComparison.Contains, "1")] } };
        var encoded = SmartFilterV3Encoder.Encode(filter);

        var ex = Assert.Throws<KavitaException>(() => SmartFilterV3Encoder.Decode(encoded[..(encoded.Length / 2)]));
        Assert.Equal("smart-filter-invalid", ex.Message);
    }

    [Fact]
    public void Decode_V2String_ConvertsToV3()
    {
        const string v2 = "name=Starts%20with%20D&entityType=Series&stmts=comparison%253D10%25C2%25A6field%253D1%25C2%25A6value%253DD&sortOptions=sortField%3D8%C2%A6isAscending%3DTrue&limitTo=0&combination=1";

        var filter = SmartFilterV3Encoder.Decode(v2);

        Assert.Equal("Starts with D", filter.Name);
        Assert.Equal(FilterEntityType.Series, filter.Entity);
        Assert.Equal(FilterCombination.And, filter.Root.Op);
        var rule = Assert.IsType<FilterRuleDto>(Assert.Single(filter.Root.Children));
        Assert.Equal("series.seriesName", rule.Field);
        Assert.Equal(FilterComparison.BeginsWith, rule.Comparison);
        Assert.Equal("D", rule.Value);
        Assert.Equal("series.averageRating", filter.Sort!.Field);
    }

    [Fact]
    public void Decode_V2ReadingListString_ConvertsToV3()
    {
        const string v2 = "name=Generated%20Lists&entityType=ReadingList&stmts=comparison%253D9%25C2%25A6field%253D3%25C2%25A6value%253D0&sortOptions=sortField%3D1%C2%A6isAscending%3DTrue&limitTo=0&combination=1";

        var filter = SmartFilterV3Encoder.Decode(v2);

        Assert.Equal(FilterEntityType.ReadingList, filter.Entity);
        var rule = Assert.IsType<FilterRuleDto>(Assert.Single(filter.Root.Children));
        Assert.Equal(("readingList.itemCount", FilterComparison.NotEqual, "0"), (rule.Field, rule.Comparison, rule.Value));
        Assert.Equal("readingList.title", filter.Sort?.Field);
    }
}
