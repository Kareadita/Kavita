using System;
using System.Linq;
using Kavita.Database.Extensions.Filters.v3;
using Xunit;

namespace Kavita.Database.Tests.Extensions;

/// <summary>
/// Saved filters store these strings. If renaming an enum member fails a test here, keep the old name
/// </summary>
public class SeriesFieldKeysTests
{
    [Fact]
    public void Fields_KeysNeverChange()
    {
        string[] expected =
        [
            "series.ageRating",
            "series.averageRating",
            "series.chapterCount",
            "series.characters",
            "series.collectionTags",
            "series.colorist",
            "series.communityRating",
            "series.coverArtist",
            "series.dateAdded",
            "series.editor",
            "series.filePath",
            "series.fileSize",
            "series.formats",
            "series.genres",
            "series.hasExternalReviews",
            "series.hasRecommendations",
            "series.imprint",
            "series.inker",
            "series.isMatched",
            "series.languages",
            "series.lastChapterAdded",
            "series.letterer",
            "series.libraries",
            "series.location",
            "series.matchFailed",
            "series.metadataExpires",
            "series.missing",
            "series.pages",
            "series.path",
            "series.penciller",
            "series.people",
            "series.provider",
            "series.publicationStatus",
            "series.publisher",
            "series.readLast",
            "series.readProgress",
            "series.readTime",
            "series.readingDate",
            "series.readingLists",
            "series.releaseYear",
            "series.series",
            "series.seriesName",
            "series.summary",
            "series.tags",
            "series.team",
            "series.translators",
            "series.userRating",
            "series.wantToRead",
            "series.writers",
        ];

        Assert.Equal(expected, SeriesFieldKeys.Fields.Values.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Sorts_KeysNeverChange()
    {
        string[] expected =
        [
            "series.averageRating",
            "series.chapterCount",
            "series.communityRating",
            "series.createdDate",
            "series.lastChapterAdded",
            "series.lastModifiedDate",
            "series.metadataExpires",
            "series.pages",
            "series.random",
            "series.readProgress",
            "series.releaseYear",
            "series.sortName",
            "series.timeToRead",
            "series.unreadChapterCount",
            "series.userRating",
            "series.wordCount",
        ];

        Assert.Equal(expected, SeriesFieldKeys.Sorts.Values.Order(StringComparer.Ordinal));
    }
}
