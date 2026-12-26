using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v3;

/// <summary>
/// How a v3 chapter filter orders its results
/// </summary>
/// <remarks>Saved filters store the member name as a key (<c>chapter.releaseDate</c>), so renaming a member breaks them</remarks>
public enum ChapterSortField
{
    /// <summary>
    /// Series, then volume, then chapter order within the series
    /// </summary>
    [Description("Number")]
    Number = 1,
    [Description("Release Date")]
    ReleaseDate = 2,
    [Description("Date Added")]
    DateAdded = 3,
    [Description("Read Last")]
    ReadLast = 4,
    [Description("User Rating")]
    UserRating = 5,
    [Description("Pages")]
    Pages = 6,
    [Description("Random")]
    Random = 7,
    /// <summary>
    /// The order of the single reading list the filter names. Rejected when it names none or several
    /// </summary>
    [Description("Reading List Order")]
    ReadingListOrder = 8,
    [Description("Last Modified")]
    LastModified = 9,
    [Description("Time to Read")]
    TimeToRead = 10,
    [Description("Word Count")]
    WordCount = 11,
    /// <summary>
    /// Kavita+ external average rating
    /// </summary>
    [Description("Average Rating")]
    AverageRating = 12,
    /// <summary>
    /// Average of every user's rating on this server
    /// </summary>
    [Description("Community Rating")]
    CommunityRating = 13,
}
