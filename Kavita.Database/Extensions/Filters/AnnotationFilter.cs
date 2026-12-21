using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Kavita.Models.DTOs.Filtering.v2;
using Kavita.Models.Entities.User;
using Microsoft.EntityFrameworkCore;
using static Kavita.Database.Extensions.Filters.FilterQueryBuilder;

namespace Kavita.Database.Extensions.Filters;

public static class AnnotationFilter
{
    public static Expression<Func<AppUserAnnotation, bool>>? IsOwnedBy(FilterComparison comparison, IList<int> ownerIds)
    {
        return HasId(a => a.AppUserId, comparison, ownerIds);
    }

    public static Expression<Func<AppUserAnnotation, bool>>? IsInLibrary(FilterComparison comparison, IList<int> libraryIds)
    {
        return HasId(a => a.LibraryId, comparison, libraryIds);
    }

    public static Expression<Func<AppUserAnnotation, bool>>? HasSeries(FilterComparison comparison, IList<int> seriesIds)
    {
        return HasId(a => a.SeriesId, comparison, seriesIds);
    }

    /// <remarks>Slots are per user, so only <paramref name="userId"/>'s annotations match, whatever the comparison</remarks>
    public static Expression<Func<AppUserAnnotation, bool>>? IsUsingHighlights(FilterComparison comparison, IList<int> slots, int userId)
    {
        var slotCondition = HasId(a => a.SelectedSlotIndex, comparison, slots);
        if (slotCondition == null) return null;

        return AndAlso(a => a.AppUserId == userId, slotCondition);
    }

    public static Expression<Func<AppUserAnnotation, bool>> IsSpoiler(bool isSpoiler)
    {
        return a => a.ContainsSpoiler == isSpoiler;
    }

    public static Expression<Func<AppUserAnnotation, bool>>? HasSelected(FilterComparison comparison, string value)
    {
        if (string.IsNullOrEmpty(value)) return null;

        return CompareText<AppUserAnnotation>(a => a.SelectedText, comparison, value);
    }

    public static Expression<Func<AppUserAnnotation, bool>>? HasCommented(FilterComparison comparison, string value)
    {
        if (string.IsNullOrEmpty(value)) return null;

        return CompareText<AppUserAnnotation>(a => a.CommentPlainText, comparison, value);
    }

    public static Expression<Func<AppUserAnnotation, bool>> HasLikes(FilterComparison comparison, float count)
    {
        return CompareNumber<AppUserAnnotation>(a => a.Likes.Count, comparison, count);
    }

    public static Expression<Func<AppUserAnnotation, bool>>? IsLikedBy(FilterComparison comparison, IList<int> userIds)
    {
        if (userIds.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => a => a.Likes.Any(l => EF.Parameter(userIds).Contains(l)),
            FilterComparison.NotEqual or FilterComparison.NotContains => a => !a.Likes.Any(l => EF.Parameter(userIds).Contains(l)),
            FilterComparison.MustContains => AllOf<AppUserAnnotation, int>(userIds, userId => a => a.Likes.Contains(userId)),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }

    private static Expression<Func<AppUserAnnotation, bool>>? HasId(Expression<Func<AppUserAnnotation, int>> column,
        FilterComparison comparison, IList<int> ids)
    {
        if (ids.Count == 0) return null;

        return comparison switch
        {
            FilterComparison.Equal or FilterComparison.Contains => Compose(column, id => EF.Parameter(ids).Contains(id)),
            FilterComparison.NotEqual or FilterComparison.NotContains => Compose(column, id => !EF.Parameter(ids).Contains(id)),
            FilterComparison.MustContains => AllOf(ids, wanted => Compose(column, id => id == wanted)),
            _ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, null),
        };
    }
}
