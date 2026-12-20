using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Filtering;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace Kavita.Database.Tests.Extensions;

public class FilterEngineTests(ITestOutputHelper outputHelper) : AbstractDbTest(outputHelper)
{
    private const int Copies = 6;

    /// <summary>
    /// Every field with every comparison it allows, on Series and Chapter, and every series field inside a chapter filter.
    /// A rule EF cannot turn into SQL fails here rather than on a user's filter
    /// </summary>
    [Fact]
    public async Task EveryFieldAndComparison_RunsAsSql()
    {
        var (_, context, _) = await CreateDatabase();
        var failures = new List<string>();

        foreach (var (entity, row, comparison) in Cases())
        {
            var request = Request(entity, Group(FilterCombination.And, Rule(row, comparison)));
            try
            {
                await Ids(context, request).ToListAsync();
            }
            catch (Exception ex)
            {
                failures.Add($"{entity} {row.Key} {comparison}: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    /// <summary>
    /// A rule that reads the query it is given more than once doubles the SQL with each rule after it, and a dozen rules
    /// no longer finish. The SQL for 6 copies of a rule must stay within 12 times the SQL for one; doubling would be 32 or more
    /// </summary>
    [Fact]
    public async Task ChainedRules_GrowSqlLinearly()
    {
        var (_, context, _) = await CreateDatabase();
        var failures = new List<string>();

        foreach (var (entity, row, comparison) in Cases())
        {
            var rule = Rule(row, comparison);
            var one = Sql(context, Request(entity, Group(FilterCombination.And, rule)));
            var chained = Sql(context, Request(entity, Group(FilterCombination.And, [.. Enumerable.Repeat(rule, Copies)])));
            var orPairs = Sql(context, Request(entity, Group(FilterCombination.And,
                [.. Enumerable.Repeat(Group(FilterCombination.Or, rule, rule), Copies / 2)])));

            if (chained > one * Copies * 2 || orPairs > one * Copies * 2)
            {
                failures.Add($"{entity} {row.Key} {comparison}: one rule {one} chars, {Copies} chained {chained}, {Copies / 2} Or pairs {orPairs}");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static IEnumerable<(FilterEntityType Entity, FilterFieldDefinition Row, FilterComparison Comparison)> Cases()
    {
        var rows = SeriesFieldTable.Rows.Values.Select(r => (FilterEntityType.Series, r))
            .Concat(ChapterFieldTable.Rows.Values.Select(r => (FilterEntityType.Chapter, r)))
            .Concat(SeriesFieldTable.Rows.Values.Select(r => (FilterEntityType.Chapter, r)));

        return rows.SelectMany(pair => pair.r.Comparisons.Select(comparison => (pair.Item1, pair.r, comparison)));
    }

    private static int Sql(DataContext context, FilterV3RequestDto request)
    {
        return Ids(context, request).ToQueryString().Length;
    }

    private static IQueryable<int> Ids(DataContext context, FilterV3RequestDto request)
    {
        return request.Filter.Entity == FilterEntityType.Chapter
            ? ChapterFilterEngine.Apply(context.Chapter, request, context, 1).Select(c => c.Id)
            : SeriesFilterEngine.Apply(context.Series, request, context, 1).Select(s => s.Id);
    }

    private static FilterRuleDto Rule(FilterFieldDefinition row, FilterComparison comparison)
    {
        var value = row.ValueType switch
        {
            FilterValueType.Text => "a",
            FilterValueType.TextList => "en,ja",
            FilterValueType.IdList => "1,2",
            FilterValueType.EnumList => "1,2",
            FilterValueType.Number => "3",
            FilterValueType.Year => "2015",
            FilterValueType.Days => "30",
            FilterValueType.Date => "2020-01-01",
            FilterValueType.Boolean => "true",
            FilterValueType.FileSize => "1 MB",
            FilterValueType.FieldList => $"{SeriesFieldKeys.Fields[SeriesFilterField.Summary]},{SeriesFieldKeys.Fields[SeriesFilterField.Genres]}",
            _ => throw new ArgumentOutOfRangeException(nameof(row), row.ValueType, null),
        };

        return new FilterRuleDto { Field = row.Key, Comparison = comparison, Value = value };
    }

    private static FilterGroupDto Group(FilterCombination op, params FilterNodeDto[] children)
    {
        return new FilterGroupDto { Op = op, Children = [.. children] };
    }

    private static FilterV3RequestDto Request(FilterEntityType entity, FilterGroupDto root)
    {
        return new FilterV3RequestDto { Filter = new FilterV3Dto { Entity = entity, Root = root } };
    }
}
