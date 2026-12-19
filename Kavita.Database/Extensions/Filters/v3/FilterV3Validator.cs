using System;
using System.Collections.Generic;
using System.Linq;
using Kavita.Common;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Filtering;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// Rejects filters that cannot be run: unknown fields, a comparison the field does not have, a wrong entity, or too many conditions
/// </summary>
public static class FilterV3Validator
{
    /// <summary>
    /// Or terms become Unions, and some MustContains values Intersects, which EF translates recursively. 400 overflows the stack
    /// and ends the process
    /// </summary>
    public const int MaxTerms = 100;
    public const int MaxDepth = 10;

    /// <param name="request"></param>
    /// <param name="expected">The entity the caller returns. Null accepts any entity a filter can be built for</param>
    /// <exception cref="KavitaException">The message is a localization key</exception>
    public static void Validate(FilterV3RequestDto request, FilterEntityType? expected = null)
    {
        if (expected != null && request.Filter.Entity != expected)
        {
            throw new KavitaException("smart-filter-entity-not-supported");
        }

        Validate(request.Filter, request.Scope);
    }

    /// <exception cref="KavitaException">The message is a localization key</exception>
    public static void Validate(FilterV3Dto filter, IEnumerable<FilterRuleDto>? scope = null)
    {
        if (filter.Version != FilterV3Dto.CurrentVersion)
        {
            throw new KavitaException("smart-filter-invalid");
        }

        if (filter.Entity is not (FilterEntityType.Series or FilterEntityType.Chapter))
        {
            throw new KavitaException("smart-filter-entity-not-supported");
        }

        if (filter.Sort != null && !IsSortKey(filter.Entity, filter.Sort.Field))
        {
            throw new KavitaException("smart-filter-invalid");
        }

        var terms = (scope ?? []).Sum(rule => CountTerms(rule, filter.Entity)) + CountTerms(filter.Root, filter.Entity, 1);
        if (terms > MaxTerms)
        {
            throw new KavitaException("smart-filter-too-large");
        }
    }

    /// <summary>
    /// The row for a rule's key. A Chapter filter also takes Series fields, matched against the chapter's series
    /// </summary>
    public static FilterFieldDefinition? FindRow(FilterEntityType entity, string key)
    {
        if (SeriesFieldTable.ByKey.TryGetValue(key, out var row)) return row;

        return entity == FilterEntityType.Chapter ? ChapterFieldTable.ByKey.GetValueOrDefault(key) : null;
    }

    private static bool IsSortKey(FilterEntityType entity, string key)
    {
        return entity == FilterEntityType.Chapter
            ? ChapterFieldKeys.SortsByKey.ContainsKey(key)
            : SeriesFieldKeys.SortsByKey.ContainsKey(key);
    }

    /// <summary>
    /// The filter names a field or sort that only admins may use
    /// </summary>
    public static bool UsesAdminOnly(FilterV3Dto filter, IEnumerable<FilterRuleDto>? scope = null)
    {
        if (filter.Sort != null && SeriesFieldKeys.SortsByKey.TryGetValue(filter.Sort.Field, out var sort)
                                && SeriesFieldTable.AdminOnlySorts.Contains(sort))
        {
            return true;
        }

        return (scope ?? []).Any(IsAdminOnly) || UsesAdminOnly(filter.Root);
    }

    private static bool UsesAdminOnly(FilterGroupDto? group)
    {
        return group?.Children != null && group.Children.Any(child => child switch
        {
            FilterGroupDto nested => UsesAdminOnly(nested),
            FilterRuleDto rule => IsAdminOnly(rule),
            _ => false,
        });
    }

    private static bool IsAdminOnly(FilterRuleDto rule)
    {
        return rule.Field != null && FindRow(FilterEntityType.Chapter, rule.Field) is { AdminOnly: true };
    }

    private static int CountTerms(FilterGroupDto? group, FilterEntityType entity, int depth)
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
            ? CountTerms(nested, entity, depth + 1)
            : CountTerms(child as FilterRuleDto, entity));
    }

    private static int CountTerms(FilterRuleDto? rule, FilterEntityType entity)
    {
        if (rule?.Field == null || rule.Value == null
            || FindRow(entity, rule.Field) is not { } row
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
