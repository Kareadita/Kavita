using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.DTOs.Filtering.v2.FilterFields;
using Kavita.Models.DTOs.Filtering.v3;
using Kavita.Models.Entities.User;

namespace Kavita.Database.Extensions.Filters.v3;

/// <summary>
/// Runs a v3 filter against Annotations
/// </summary>
public static class AnnotationFilterEngine
{
    /// <summary>
    /// Applies the scope and the rule tree. Which annotations the user may see, sort and limit are the caller's job
    /// </summary>
    public static IQueryable<AppUserAnnotation> Apply(IQueryable<AppUserAnnotation> query, FilterV3RequestDto request, int userId)
    {
        FilterV3Validator.Validate(request, FilterEntityType.Annotation);

        return FilterQueryBuilder.ApplyTree(query, request, rule => RuleCondition(rule, userId));
    }

    /// <returns>Null when the rule filters nothing</returns>
    private static Expression<Func<AppUserAnnotation, bool>>? RuleCondition(FilterRuleDto rule, int userId)
    {
        var field = AnnotationFieldKeys.FieldsByKey[rule.Field];
        var row = AnnotationFieldTable.Rows[field];
        var comparison = rule.Comparison;
        var value = FilterQueryBuilder.ConvertValue(row, rule.Value);

        return field switch
        {
            AnnotationFilterField.Owner => AnnotationFilter.IsOwnedBy(comparison, (IList<int>) value),
            AnnotationFilterField.Library => AnnotationFilter.IsInLibrary(comparison, (IList<int>) value),
            AnnotationFilterField.Series => AnnotationFilter.HasSeries(comparison, (IList<int>) value),
            AnnotationFilterField.HighlightSlot => AnnotationFilter.IsUsingHighlights(comparison, (IList<int>) value, userId),
            AnnotationFilterField.Spoiler => AnnotationFilter.IsSpoiler((bool) value),
            AnnotationFilterField.Selection => AnnotationFilter.HasSelected(comparison, (string) value),
            AnnotationFilterField.Comment => AnnotationFilter.HasCommented(comparison, (string) value),
            AnnotationFilterField.Likes => AnnotationFilter.HasLikes(comparison, (float) value),
            AnnotationFilterField.LikedBy => AnnotationFilter.IsLikedBy(comparison, (IList<int>) value),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), $"Unexpected field: {rule.Field}"),
        };
    }
}
