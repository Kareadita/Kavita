using System;
using System.Linq;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.Entities.ReadingLists;

namespace Kavita.Database.Extensions;

public static class ReadingListSortExtensions
{
    /// <summary>
    /// Orders lists by the sort field, then by id. Null sorts by <see cref="ReadingListSortField.Title"/>
    /// </summary>
    public static IQueryable<ReadingList> Sort(this IQueryable<ReadingList> query, ReadingListSortField? field, bool isAscending = true)
    {
        var ordered = field switch
        {
            null or ReadingListSortField.Title => query.OrderByDirection(r => r.Title.ToLower(), isAscending),
            ReadingListSortField.ReleaseYearStart => query.OrderByDirection(r => r.StartingYear, isAscending),
            ReadingListSortField.ReleaseYearEnd => query.OrderByDirection(r => r.EndingYear, isAscending),
            ReadingListSortField.ItemCount => query.OrderByDirection(r => r.Items.Count, isAscending),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };

        return ordered.ThenBy(r => r.Id);
    }
}
