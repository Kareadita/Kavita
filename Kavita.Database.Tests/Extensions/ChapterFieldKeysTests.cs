using System;
using System.Linq;
using Kavita.Database.Extensions.Filters.v3;
using Xunit;

namespace Kavita.Database.Tests.Extensions;

/// <summary>
/// Saved filters store these strings. If renaming an enum member fails a test here, keep the old name
/// </summary>
public class ChapterFieldKeysTests
{
    [Fact]
    public void Fields_KeysNeverChange()
    {
        string[] expected =
        [
            "chapter.averageRating",
            "chapter.characters",
            "chapter.colorist",
            "chapter.coverArtist",
            "chapter.dateAdded",
            "chapter.editor",
            "chapter.genres",
            "chapter.hasBookmark",
            "chapter.imprint",
            "chapter.inker",
            "chapter.isSpecial",
            "chapter.isbn",
            "chapter.language",
            "chapter.letterer",
            "chapter.location",
            "chapter.pages",
            "chapter.penciller",
            "chapter.people",
            "chapter.publisher",
            "chapter.readLast",
            "chapter.readProgress",
            "chapter.readingDate",
            "chapter.readingLists",
            "chapter.releaseDate",
            "chapter.seriesGroup",
            "chapter.storyArc",
            "chapter.summary",
            "chapter.tags",
            "chapter.team",
            "chapter.title",
            "chapter.translators",
            "chapter.userRating",
            "chapter.writers",
        ];

        Assert.Equal(expected, ChapterFieldKeys.Fields.Values.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Sorts_KeysNeverChange()
    {
        string[] expected =
        [
            "chapter.averageRating",
            "chapter.communityRating",
            "chapter.dateAdded",
            "chapter.lastModified",
            "chapter.number",
            "chapter.pages",
            "chapter.random",
            "chapter.readLast",
            "chapter.readingListOrder",
            "chapter.releaseDate",
            "chapter.timeToRead",
            "chapter.userRating",
            "chapter.wordCount",
        ];

        Assert.Equal(expected, ChapterFieldKeys.Sorts.Values.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Table_HasARowForEveryField()
    {
        Assert.Equal(ChapterFieldKeys.Fields.Keys.Order(), ChapterFieldTable.Rows.Keys.Order());
    }
}
