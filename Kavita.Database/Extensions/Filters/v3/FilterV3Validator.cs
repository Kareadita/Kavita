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

        if (filter.Entity is not (FilterEntityType.Series or FilterEntityType.Chapter or FilterEntityType.ReadingList or FilterEntityType.Person or FilterEntityType.Annotation))
        {
            throw new KavitaException("smart-filter-entity-not-supported");
        }

        if (filter.Sort != null && !IsSortKey(filter.Entity, filter.Sort.Field))
        {
            throw new KavitaException("smart-filter-invalid");
        }

        if (filter.Sort?.Field == ChapterFieldKeys.Sorts[ChapterSortField.ReadingListOrder]
            && OrderingReadingListId(filter, scope) == null)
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
        return entity switch
        {
            FilterEntityType.Series => SeriesFieldTable.ByKey.GetValueOrDefault(key),
            FilterEntityType.Chapter => SeriesFieldTable.ByKey.GetValueOrDefault(key) ?? ChapterFieldTable.ByKey.GetValueOrDefault(key),
            FilterEntityType.ReadingList => ReadingListFieldTable.ByKey.GetValueOrDefault(key),
            FilterEntityType.Person => PersonFieldTable.ByKey.GetValueOrDefault(key),
            FilterEntityType.Annotation => AnnotationFieldTable.ByKey.GetValueOrDefault(key),
            _ => null,
        };
    }

    /// <summary>
    /// The reading list that <see cref="ChapterSortField.ReadingListOrder"/> sorts by
    /// </summary>
    /// <returns>
    /// The list id when a <c>chapter.readingLists contains 12</c> rule sits in the scope or directly under an And root,
    /// so every result is in list 12. Null when no list is named that way, or when two different lists are
    /// </returns>
    public static int? OrderingReadingListId(FilterV3Dto filter, IEnumerable<FilterRuleDto>? scope = null)
    {
        var ids = NamedReadingLists(filter, scope);

        return ids.Count == 1 && int.TryParse(ids[0], out var id) ? id : null;
    }

    /// <summary>
    /// Every result sits in a reading list the filter names, so there are never more results than those lists hold
    /// </summary>
    public static bool IsWithinReadingLists(FilterV3Dto filter, IEnumerable<FilterRuleDto>? scope = null)
    {
        return NamedReadingLists(filter, scope).Count > 0;
    }

    private static List<string> NamedReadingLists(FilterV3Dto filter, IEnumerable<FilterRuleDto>? scope)
    {
        var listKey = ChapterFieldKeys.Fields[ChapterFilterField.ReadingLists];
        var rootRules = filter.Root?.Op == FilterCombination.And
            ? filter.Root.Children.OfType<FilterRuleDto>()
            : [];

        return (scope ?? [])
            .Concat(rootRules)
            .Where(rule => rule.Field == listKey && rule.Comparison is FilterComparison.Contains or FilterComparison.Equal)
            .SelectMany(rule => SplitList(rule.Value ?? string.Empty))
            .Distinct()
            .ToList();
    }

    private static bool IsSortKey(FilterEntityType entity, string key)
    {
        return entity switch
        {
            FilterEntityType.Series => SeriesFieldKeys.SortsByKey.ContainsKey(key),
            FilterEntityType.Chapter => ChapterFieldKeys.SortsByKey.ContainsKey(key),
            FilterEntityType.ReadingList => ReadingListFieldKeys.SortsByKey.ContainsKey(key),
            FilterEntityType.Person => PersonFieldKeys.SortsByKey.ContainsKey(key),
            FilterEntityType.Annotation => AnnotationFieldKeys.SortsByKey.ContainsKey(key),
            _ => false,
        };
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

        return (scope ?? []).Concat(Rules(filter.Root)).Any(rule => IsAdminOnly(filter.Entity, rule));
    }

    /// <summary>
    /// Every rule in the group and the groups inside it
    /// </summary>
    public static IEnumerable<FilterRuleDto> Rules(FilterGroupDto? group)
    {
        return (group?.Children ?? []).SelectMany(child => child switch
        {
            FilterGroupDto nested => Rules(nested),
            FilterRuleDto rule => [rule],
            _ => [],
        });
    }

    private static bool IsAdminOnly(FilterEntityType entity, FilterRuleDto rule)
    {
        return rule.Field != null && FindRow(entity, rule.Field) is { AdminOnly: true };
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
    public static string[] SplitList(string value)
    {
        return value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
