using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v2.SortFields;

public enum SeriesSortField
{
    /// <summary>
    /// Sort Name of Series
    /// </summary>
    SortName = 1,
    /// <summary>
    /// Date entity was created/imported into Kavita
    /// </summary>
    CreatedDate = 2,
    /// <summary>
    /// Date entity was last modified (tag update, etc)
    /// </summary>
    LastModifiedDate = 3,
    /// <summary>
    /// Date series had a chapter added to it
    /// </summary>
    LastChapterAdded = 4,
    /// <summary>
    /// Time it takes to read. Uses Average.
    /// </summary>
    TimeToRead = 5,
    /// <summary>
    /// Release Year of the Series
    /// </summary>
    ReleaseYear = 6,
    /// <summary>
    /// Last time the user had any reading progress
    /// </summary>
    ReadProgress = 7,
    /// <summary>
    /// Kavita+ Only - External Average Rating
    /// </summary>
    AverageRating = 8,
    /// <summary>
    /// Randomise the order
    /// </summary>
    Random = 9,
    /// <summary>
    /// By user rating
    /// </summary>
    UserRating = 10,
    /// <summary>
    /// Number of unread chaptersa
    /// </summary>
    UnreadChapterCount = 11,
    /// <summary>
    /// Average of every user's rating on this server
    /// </summary>
    /// <remarks>v3 only</remarks>
    [Description("Community Rating")]
    CommunityRating = 12,
    /// <summary>
    /// When the series' Kavita+ metadata is next refreshed
    /// </summary>
    /// <remarks>v3 only, admin only</remarks>
    [Description("Metadata Expires")]
    MetadataExpires = 13,
    /// <remarks>v3 only</remarks>
    [Description("Pages")]
    Pages = 14,
    /// <remarks>v3 only</remarks>
    [Description("Word Count")]
    WordCount = 15,
    /// <summary>
    /// Every issue, specials included
    /// </summary>
    /// <remarks>v3 only</remarks>
    [Description("Chapter Count")]
    ChapterCount = 16,
}


