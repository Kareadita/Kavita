using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs.Filtering.v2.SortFields;
using Kavita.Models.DTOs.JumpBar;
using Kavita.Models.Entities.ReadingLists;

namespace Kavita.Database.Extensions;

public static class ReadingListSortExtensions
{
    /// <summary>
    /// Orders lists by the sort field, then by id. Null sorts by <see cref="ReadingListSortField.Title"/>
    /// </summary>
    /// <param name="unreadItems">The items <see cref="ReadingListSortField.UnreadItems"/> counts, of any list</param>
    public static IQueryable<ReadingList> Sort(this IQueryable<ReadingList> query, ReadingListSortField? field,
        IQueryable<ReadingListItem> unreadItems, bool isAscending = true)
    {
        var ordered = field switch
        {
            null or ReadingListSortField.Title => query.OrderByDirection(r => r.Title.ToLower(), isAscending),
            ReadingListSortField.ReleaseYearStart => query.OrderByDirection(r => r.StartingYear, isAscending)
                .ThenByDirection(r => r.StartingMonth, isAscending),
            ReadingListSortField.ReleaseYearEnd => query.OrderByDirection(r => r.EndingYear, isAscending)
                .ThenByDirection(r => r.EndingMonth, isAscending),
            ReadingListSortField.ItemCount => query.OrderByDirection(r => r.Items.Count, isAscending),
            ReadingListSortField.Created => query.OrderByDirection(r => r.CreatedUtc, isAscending),
            ReadingListSortField.UnreadItems => query.OrderByDirection(r => unreadItems.Count(i => i.ReadingListId == r.Id), isAscending),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };

        return ordered.ThenBy(r => r.Id);
    }

    /// <summary>
    /// The jump bar for the same list as <see cref="Sort"/>. Each sort groups by exactly the value it orders by, or the positions are wrong
    /// </summary>
    public static async Task<List<JumpKeyDto>> ToJumpKeysAsync(this IQueryable<ReadingList> query, ReadingListSortField? field,
        IQueryable<ReadingListItem> unreadItems, bool isAscending, int limit, CancellationToken ct = default)
    {
        return field switch
        {
            null or ReadingListSortField.Title => await query.Select(r => r.Title).ToJumpKeysAsync(isAscending, limit, ct),
            ReadingListSortField.ReleaseYearStart => await query.Select(r => r.StartingYear).ToJumpKeysAsync(isAscending, limit, ct),
            ReadingListSortField.ReleaseYearEnd => await query.Select(r => r.EndingYear).ToJumpKeysAsync(isAscending, limit, ct),
            ReadingListSortField.ItemCount => await query.Select(r => (float?) r.Items.Count)
                .ToJumpKeysAsync(JumpKeyExtensions.CountSteps, isAscending, limit, ct: ct),
            ReadingListSortField.Created => await query.Select(r => (DateTime?) r.CreatedUtc).ToJumpKeysAsync(isAscending, limit, ct: ct),
            ReadingListSortField.UnreadItems => await query.Select(r => (float?) unreadItems.Count(i => i.ReadingListId == r.Id))
                .ToJumpKeysAsync(JumpKeyExtensions.CountSteps, isAscending, limit, ct: ct),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };
    }

    /// <summary>
    /// Items the user never opened. A started item is not unread
    /// </summary>
    public static IQueryable<ReadingListItem> WhereUnread(this IQueryable<ReadingListItem> query, int userId)
    {
        return query.Where(i => !i.Chapter.UserProgress.Any(p => p.AppUserId == userId && p.PagesRead > 0));
    }
}
