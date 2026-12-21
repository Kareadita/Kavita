using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v2.FilterFields;

/// <remarks>v3 saved filters store the member name as a key (<c>person.seriesCount</c>), so renaming a member breaks them</remarks>
public enum PersonFilterField
{
    [Description("Role")]
    Role = 1,
    [Description("Name")]
    Name = 2,
    [Description("Series Count")]
    SeriesCount = 3,
    [Description("Chapter Count")]
    ChapterCount = 4,
    [Description("Library")]
    Library = 5,
}
