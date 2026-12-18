using System;
using System.Collections.Generic;
using System.Linq;
using Kavita.Common;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// Rejects filters that cannot be run: unknown fields, a comparison the field does not have, a wrong entity, or too many conditions
/// </summary>
public static class FilterV3Validator
{
    /// <summary>
    /// Each term becomes one Intersect or Union, which EF translates recursively. 400 overflows the stack and ends the process
    /// </summary>
    public const int MaxTerms = 100;
    public const int MaxDepth = 10;

    /// <exception cref="KavitaException">The message is a localization key</exception>
    public static void Validate(FilterV3RequestDto request)
    {
        Validate(request.Filter, request.Scope);
    }

    /// <inheritdoc cref="Validate(FilterV3RequestDto)"/>
    public static void Validate(FilterV3Dto filter, IEnumerable<FilterRuleDto>? scope = null)
    {
        if (filter.Version != FilterV3Dto.CurrentVersion)
        {
            throw new KavitaException("smart-filter-invalid");
        }

        if (filter.Entity != FilterEntityType.Series)
        {
            throw new KavitaException("smart-filter-entity-not-supported");
        }

        if (filter.Sort != null && !SeriesFieldKeys.SortsByKey.ContainsKey(filter.Sort.Field))
        {
            throw new KavitaException("smart-filter-invalid");
        }

        var terms = (scope ?? []).Sum(CountTerms) + CountTerms(filter.Root, 1);
        if (terms > MaxTerms)
        {
            throw new KavitaException("smart-filter-too-large");
        }
    }

    private static int CountTerms(FilterGroupDto? group, int depth)
    {
        if (group?.Children == null)
        {
            throw new KavitaException("smart-filter-invalid");
        }

        if (depth > MaxDepth)
        {
            throw new KavitaException("smart-filter-too-large");
        }

        return group.Children.Sum(child => child is FilterGroupDto nested
            ? CountTerms(nested, depth + 1)
            : CountTerms(child as FilterRuleDto));
    }

    private static int CountTerms(FilterRuleDto? rule)
    {
        if (rule?.Field == null || rule.Value == null
            || !SeriesFieldTable.ByKey.TryGetValue(rule.Field, out var row)
            || !row.Comparisons.Contains(rule.Comparison))
        {
            throw new KavitaException("smart-filter-invalid");
        }

        if (row.ValueType == FilterValueType.FieldList)
        {
            var fields = SplitList(rule.Value);
            if (!fields.All(SeriesFieldTable.MissingOptions.Contains))
            {
                throw new KavitaException("smart-filter-invalid");
            }

            return fields.Length;
        }

        return rule.Comparison == FilterComparison.MustContains ? rule.Value.AsSpan().Count(',') + 1 : 1;
    }

    // TODO: Move these splits into a common extension
    internal static string[] SplitList(string value)
    {
        return value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
