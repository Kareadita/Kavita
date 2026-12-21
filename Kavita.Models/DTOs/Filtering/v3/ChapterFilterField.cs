using System.ComponentModel;

namespace Kavita.Models.DTOs.Filtering.v3;

/// <summary>
/// A field of a chapter (issue) in a v3 filter
/// </summary>
/// <remarks>Saved filters store the member name as a key (<c>chapter.storyArc</c>), so renaming a member breaks them</remarks>
public enum ChapterFilterField
{
    [Description("Title")]
    Title = 0,
    [Description("Summary")]
    Summary = 1,
    [Description("Release Date")]
    ReleaseDate = 2,
    [Description("Language")]
    Language = 3,
    [Description("Pages")]
    Pages = 4,
    [Description("Is Special")]
    IsSpecial = 5,
    [Description("ISBN")]
    Isbn = 6,
    [Description("Date Added")]
    DateAdded = 7,
    [Description("Writers")]
    Writers = 8,
    [Description("Penciller")]
    Penciller = 9,
    [Description("Inker")]
    Inker = 10,
    [Description("Colorist")]
    Colorist = 11,
    [Description("Letterer")]
    Letterer = 12,
    [Description("Cover Artist")]
    CoverArtist = 13,
    [Description("Editor")]
    Editor = 14,
    [Description("Translators")]
    Translators = 15,
    [Description("Publisher")]
    Publisher = 16,
    [Description("Imprint")]
    Imprint = 17,
    [Description("Characters")]
    Characters = 18,
    [Description("Team")]
    Team = 19,
    [Description("Location")]
    Location = 20,
    [Description("Story Arc")]
    StoryArc = 21,
    [Description("Series Group")]
    SeriesGroup = 22,
    [Description("Genres")]
    Genres = 23,
    [Description("Tags")]
    Tags = 24,
    [Description("Reading Lists")]
    ReadingLists = 25,
    [Description("User Rating")]
    UserRating = 26,
    [Description("Average Rating")]
    AverageRating = 27,
    [Description("Read Progress")]
    ReadProgress = 28,
    [Description("Reading Date")]
    ReadingDate = 29,
    [Description("Read Last")]
    ReadLast = 30,
    [Description("Has Bookmark")]
    HasBookmark = 31,
    /// <summary>
    /// A credit in any role
    /// </summary>
    [Description("People")]
    People = 32,
}
