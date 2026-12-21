using System;
using System.Linq;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.Entities.User;

namespace Kavita.Database.Extensions;

public static class AnnotationSortExtensions
{
    /// <summary>
    /// Orders annotations by the sort field, then by id. Null sorts by <see cref="AnnotationSortField.Created"/>
    /// </summary>
    public static IQueryable<AppUserAnnotation> Sort(this IQueryable<AppUserAnnotation> query, AnnotationSortField? field, bool isAscending = true)
    {
        var ordered = field switch
        {
            null or AnnotationSortField.Created => query.OrderByDirection(a => a.CreatedUtc, isAscending),
            AnnotationSortField.Owner => query.OrderByDirection(a => a.AppUser.UserName, isAscending),
            AnnotationSortField.LastModified => query.OrderByDirection(a => a.LastModifiedUtc, isAscending),
            AnnotationSortField.Color => query.OrderByDirection(a => a.SelectedSlotIndex, isAscending),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };

        return ordered.ThenBy(a => a.Id);
    }
}
