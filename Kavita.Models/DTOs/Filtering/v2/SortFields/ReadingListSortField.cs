using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v2.SortFields;

/// <remarks>v3 saved filters store the member name as a key (<c>readingList.itemCount</c>), so renaming a member breaks them</remarks>
public enum ReadingListSortField
{
    [Description("Title")]
    Title = 1,
    [Description("Release Year Start")]
    ReleaseYearStart = 2,
    [Description("Release Year End")]
    ReleaseYearEnd = 3,
    [Description("Item Count")]
    ItemCount = 4,
    [Description("Created")]
    Created = 5,
    [Description("Unread Items")]
    UnreadItems = 6
}
