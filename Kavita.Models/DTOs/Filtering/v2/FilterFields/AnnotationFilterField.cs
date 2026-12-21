using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v2.FilterFields;

/// <remarks>v3 saved filters store the member name as a key (<c>annotation.likedBy</c>), so renaming a member breaks them</remarks>
public enum AnnotationFilterField
{
    [Description("Owner")]
    Owner = 1,
    [Description("Library")]
    Library = 2,
    /// <summary>
    /// v3: true matches spoilers. v2: true hides spoilers and false filters nothing
    /// </summary>
    [Description("Spoiler")]
    Spoiler = 3,
    /// <summary>
    /// When used, only returns your own annotations
    /// </summary>
    [Description("Highlight Slot")]
    HighlightSlot = 4,
    /// <summary>
    /// This is the text selected in the book
    /// </summary>
    [Description("Selection")]
    Selection = 5,
    /// <summary>
    /// This is the text the user wrote
    /// </summary>
    [Description("Comment")]
    Comment = 6,
    [Description("Series")]
    Series = 7,
    [Description("Likes")]
    Likes = 8,
    [Description("Liked By")]
    LikedBy = 9,
}
