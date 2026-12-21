using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v2.SortFields;

/// <remarks>v3 saved filters store the member name as a key (<c>person.seriesCount</c>), so renaming a member breaks them</remarks>
public enum PersonSortField
{
    [Description("Name")]
    Name = 1,
    [Description("Series Count")]
    SeriesCount = 2,
    [Description("Chapter Count")]
    ChapterCount = 3
}
