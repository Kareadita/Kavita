using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v2.FilterFields;

/// <remarks>v3 saved filters store the member name as a key (<c>readingList.writer</c>), so renaming a member breaks them</remarks>
public enum ReadingListFilterField
{
    [Description("Title")]
    Title = 1,
    [Description("Release Year")]
    ReleaseYear = 2,
    [Description("Item Count")]
    ItemCount = 3,
    [Description("Tags")]
    Tags = 4,
    [Description("Writer")]
    Writer = 5,
    /// <summary>
    /// The cover artist credit
    /// </summary>
    [Description("Artist")]
    Artist = 6,
    /// <summary>
    /// Source is either Kavita/Url/File
    /// </summary>
    [Description("Provider")]
    Provider = 7,
    [Description("Missing Item Count")]
    MissingItemCount = 8,
    [Description("Owner")]
    Owner = 9
}
