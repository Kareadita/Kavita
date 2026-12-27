using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.ReadingLists;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// Runs a v3 filter against Reading Lists
/// </summary>
public static class ReadingListFilterEngine
{
    /// <summary>
    /// Applies the scope and the rule tree. Which lists the user may see, sort and limit are the caller's job
    /// </summary>
    public static IQueryable<ReadingList> Apply(IQueryable<ReadingList> query, FilterV3RequestDto request)
    {
        FilterV3Validator.Validate(request, FilterEntityType.ReadingList);

        return FilterQueryBuilder.ApplyTree(query, request, RuleCondition);
    }

    /// <returns>Null when the rule filters nothing</returns>
    private static Expression<Func<ReadingList, bool>>? RuleCondition(FilterRuleDto rule)
    {
        var field = ReadingListFieldKeys.FieldsByKey[rule.Field];
        var row = ReadingListFieldTable.Rows[field];
        var comparison = rule.Comparison;
        var value = FilterQueryBuilder.ConvertValue(row, rule.Value);

        return field switch
        {
            ReadingListFilterField.Title => ReadingListFilter.HasTitle(comparison, (string) value),
            ReadingListFilterField.ReleaseYear => ReadingListFilter.HasReleaseYear(comparison, (int) value),
            ReadingListFilterField.ItemCount => ReadingListFilter.HasItemCount(comparison, (float) value),
            ReadingListFilterField.MissingItemCount => ReadingListFilter.HasMissingCount(comparison, (float) value),
            ReadingListFilterField.Provider => ReadingListFilter.HasProvider(comparison, (IList<int>) value),
            ReadingListFilterField.Owner => ReadingListFilter.IsOwnedBy(comparison, (IList<int>) value),
            ReadingListFilterField.Tags => ReadingListFilter.HasTags(comparison, (IList<int>) value),
            _ when row.Role is { } role => ReadingListFilter.HasPeople(comparison, (IList<int>) value, role),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), $"Unexpected field: {rule.Field}"),
        };
    }
}
