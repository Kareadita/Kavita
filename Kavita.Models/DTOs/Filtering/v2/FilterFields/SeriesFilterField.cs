using System.ComponentModel;
using Kavita.Models.Entities.User;

namespace Kavita.Models.DTOs.Filtering.v2;

/// <summary>
/// Represents the field which will dictate the value type and the Extension used for filtering
/// </summary>
public enum SeriesFilterField
{
    Summary = 0,
    SeriesName = 1,
    PublicationStatus = 2,
    Languages = 3,
    AgeRating = 4,
    UserRating = 5,
    Tags = 6,
    CollectionTags = 7,
    Translators = 8,
    Characters = 9,
    Publisher = 10,
    Editor = 11,
    CoverArtist = 12,
    Letterer = 13,
    Colorist = 14,
    Inker = 15,
    Penciller = 16,
    Writers = 17,
    Genres = 18,
    Libraries = 19,
    ReadProgress = 20,
    Formats = 21,
    ReleaseYear = 22,
    ReadTime = 23,
    /// <summary>
    /// Series Folder
    /// </summary>
    Path = 24,
    /// <summary>
    /// File path
    /// </summary>
    FilePath = 25,
    /// <summary>
    /// On Want To Read or Not
    /// </summary>
    WantToRead = 26,
    /// <summary>
    /// Last time User Read
    /// </summary>
    ReadingDate = 27,
    /// <summary>
    /// Average rating from Kavita+ - Not usable for non-licensed users
    /// </summary>
    AverageRating = 28,
    Imprint = 29,
    Team = 30,
    Location = 31,
    /// <summary>
    /// Last time User Read
    /// </summary>
    ReadLast = 32,
    /// <summary>
    /// Total filesize accross all files for all chapters of the series
    /// </summary>
    FileSize = 33,
    /// <summary>
    /// If presents in the filter overwrites <see cref="AppUserPreferences.CollapseSeriesRelationships"/>
    /// </summary>
    CollapseSeriesRelationships = 34,
    /// <summary>
    /// The value lists other field keys; matches series where those fields are empty
    /// </summary>
    /// <remarks>v3 only</remarks>
    [Description("Missing")]
    Missing = 35,
    /// <summary>
    /// Average of every user's rating on this server
    /// </summary>
    /// <remarks>v3 only</remarks>
    [Description("Community Rating")]
    CommunityRating = 36,
    /// <remarks>v3 only</remarks>
    [Description("Is Matched")]
    IsMatched = 37,
    /// <summary>
    /// The metadata provider a matched series was matched on
    /// </summary>
    /// <remarks>v3 only</remarks>
    [Description("Provider")]
    Provider = 38,
    /// <remarks>v3 only</remarks>
    [Description("Has External Reviews")]
    HasExternalReviews = 39,
    /// <remarks>v3 only</remarks>
    [Description("Has Recommendations")]
    HasRecommendations = 40,
    /// <summary>
    /// Kavita+ could not match the series and it was not excluded from matching
    /// </summary>
    /// <remarks>v3 only, admin only</remarks>
    [Description("Match Failed")]
    MatchFailed = 41,
    /// <summary>
    /// When the series' Kavita+ metadata is next refreshed
    /// </summary>
    /// <remarks>v3 only, admin only</remarks>
    [Description("Metadata Expires")]
    MetadataExpires = 42,
    /// <summary>
    /// A chapter of the series is in the reading list. Only the user's own and promoted lists count
    /// </summary>
    /// <remarks>v3 only</remarks>
    [Description("Reading Lists")]
    ReadingLists = 43,
    /// <remarks>v3 only</remarks>
    [Description("Series")]
    Series = 44,
    /// <summary>
    /// Every chapter of the series, specials included
    /// </summary>
    /// <remarks>v3 only</remarks>
    [Description("Chapter Count")]
    ChapterCount = 45,
    /// <summary>
    /// A credit in any role
    /// </summary>
    /// <remarks>v3 only</remarks>
    [Description("People")]
    People = 46,
    /// <remarks>v3 only</remarks>
    [Description("Date Added")]
    DateAdded = 47,
    /// <summary>
    /// When the series last had a chapter added to it
    /// </summary>
    /// <remarks>v3 only</remarks>
    [Description("Last Chapter Added")]
    LastChapterAdded = 48,
    /// <remarks>v3 only</remarks>
    [Description("Pages")]
    Pages = 49,
}






