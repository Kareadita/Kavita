using System;
using System.Collections.Generic;
using System.Linq;
using Kavita.Common;
using Kavita.Database.Extensions.Filters.v3;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v2.Requests;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.Services.Helpers.SmartFilter;

/// <summary>
/// Converts a v2 filter to v3, rewriting the fields v2 applied outside And/Or so the result matches what the user meant
/// </summary>
public static class FilterV2ToV3Converter
{
    private static readonly HashSet<SeriesFilterField> AlwaysAndFields =
        [SeriesFilterField.WantToRead, SeriesFilterField.CollectionTags, SeriesFilterField.Libraries];

    public static FilterV3Dto Convert(IFilterDto filter)
    {
        return filter switch
        {
            SeriesFilterV2Dto series => Convert(series),
            _ => throw new KavitaException("smart-filter-entity-not-supported"),
        };
    }

    public static FilterV3Dto Convert(SeriesFilterV2Dto filter)
    {
        var statements = filter.Statements?.ToList() ?? [];

        var collapseStatement = statements.FirstOrDefault(s => s.Field == SeriesFilterField.CollapseSeriesRelationships);
        bool? collapse = collapseStatement == null ? null : bool.Parse(collapseStatement.Value);

        var rules = new List<ConvertedRule>();
        var librariesAdded = false;
        foreach (var statement in statements)
        {
            if (statement.Field == SeriesFilterField.CollapseSeriesRelationships) continue;

            if (statement.Field == SeriesFilterField.Libraries)
            {
                if (librariesAdded) continue;

                rules.AddRange(MergeLibraryStatements(statements).Select(r => new ConvertedRule(r, true)));
                librariesAdded = true;
                continue;
            }

            rules.Add(new ConvertedRule(ToRule(statement), AlwaysAndFields.Contains(statement.Field)));
        }

        return new FilterV3Dto
        {
            Name = filter.Name,
            Entity = FilterEntityType.Series,
            Root = BuildRoot(filter.Combination, rules),
            Sort = filter.SortOptions == null
                ? null
                : new FilterSortDto
                {
                    Field = SeriesFieldKeys.Sorts[filter.SortOptions.SortField],
                    IsAscending = filter.SortOptions.IsAscending,
                },
            Limit = filter.LimitTo,
            CollapseSeriesRelationships = collapse,
        };
    }

    private static FilterGroupDto BuildRoot(FilterCombination combination, List<ConvertedRule> rules)
    {
        if (combination == FilterCombination.And || !rules.Any(r => r.AlwaysAnd))
        {
            return new FilterGroupDto { Op = combination, Children = [.. rules.Select(r => r.Rule)] };
        }

        // v2 applied these before the Or, so "Or: Want to Read, Horror" meant "Want to Read and Horror"
        var root = new FilterGroupDto { Op = FilterCombination.And, Children = [.. rules.Where(r => r.AlwaysAnd).Select(r => r.Rule)] };
        var others = rules.Where(r => !r.AlwaysAnd).Select(r => r.Rule).ToList();

        if (others.Count == 1)
        {
            root.Children.Add(others[0]);
        }
        else if (others.Count > 1)
        {
            root.Children.Add(new FilterGroupDto { Op = FilterCombination.Or, Children = [.. others] });
        }

        return root;
    }

    private static IEnumerable<FilterRuleDto> MergeLibraryStatements(List<SeriesFilterStatementDto> statements)
    {
        var include = new List<string>();
        var exclude = new List<string>();

        foreach (var statement in statements.Where(s => s.Field == SeriesFilterField.Libraries))
        {
            var ids = statement.Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (statement.Comparison is FilterComparison.Equal or FilterComparison.Contains)
            {
                include.AddRange(ids);
            }
            else
            {
                exclude.AddRange(ids);
            }
        }

        if (include.Count > 0)
        {
            yield return LibraryRule(FilterComparison.Contains, include);
        }

        if (exclude.Count > 0)
        {
            yield return LibraryRule(FilterComparison.NotContains, exclude);
        }
    }

    private static FilterRuleDto LibraryRule(FilterComparison comparison, List<string> ids)
    {
        return new FilterRuleDto
        {
            Field = SeriesFieldKeys.Fields[SeriesFilterField.Libraries],
            Comparison = comparison,
            Value = string.Join(',', ids.Distinct()),
        };
    }

    private static FilterRuleDto ToRule(SeriesFilterStatementDto statement)
    {
        return new FilterRuleDto
        {
            Field = SeriesFieldKeys.Fields[statement.Field],
            Comparison = statement.Comparison,
            Value = statement.Value,
        };
    }

    private sealed record ConvertedRule(FilterRuleDto Rule, bool AlwaysAnd);
}
