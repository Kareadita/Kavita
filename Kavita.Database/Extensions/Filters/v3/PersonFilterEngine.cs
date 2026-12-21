using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Entities.Person;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// Runs a v3 filter against People
/// </summary>
public static class PersonFilterEngine
{
    /// <summary>
    /// Applies the scope and the rule tree. Rules look only at credits on <paramref name="visibleSeriesIds"/>.
    /// Which people the user may see, sort and limit are the caller's job
    /// </summary>
    public static IQueryable<Person> Apply(IQueryable<Person> query, FilterV3RequestDto request, IQueryable<int> visibleSeriesIds)
    {
        FilterV3Validator.Validate(request, FilterEntityType.Person);

        return FilterQueryBuilder.ApplyTree(query, request, rule => RuleCondition(rule, visibleSeriesIds));
    }

    /// <returns>Null when the rule filters nothing</returns>
    private static Expression<Func<Person, bool>>? RuleCondition(FilterRuleDto rule, IQueryable<int> visibleSeriesIds)
    {
        var field = PersonFieldKeys.FieldsByKey[rule.Field];
        var row = PersonFieldTable.Rows[field];
        var comparison = rule.Comparison;
        var value = FilterQueryBuilder.ConvertValue(row, rule.Value);

        return field switch
        {
            PersonFilterField.Name => PersonFilter.HasName(comparison, (string) value),
            PersonFilterField.Role => PersonFilter.HasRole(comparison, ((IList<int>) value).Select(r => (PersonRole) r).ToList(), visibleSeriesIds),
            PersonFilterField.SeriesCount => PersonFilter.HasSeriesCount(comparison, (float) value, visibleSeriesIds),
            PersonFilterField.ChapterCount => PersonFilter.HasChapterCount(comparison, (float) value, visibleSeriesIds),
            PersonFilterField.Library => PersonFilter.HasLibrary(comparison, (IList<int>) value, visibleSeriesIds),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), $"Unexpected field: {rule.Field}"),
        };
    }
}
