using System;
using System.Linq;
using Kavita.Database.Extensions.Filters.v3;
using Xunit;

namespace Kavita.Database.Tests.Extensions;

/// <summary>
/// Saved filters store these strings. If renaming an enum member fails a test here, keep the old name
/// </summary>
public class ReadingListFieldKeysTests
{
    [Fact]
    public void Fields_KeysNeverChange()
    {
        string[] expected =
        [
            "readingList.artist",
            "readingList.itemCount",
            "readingList.missingItemCount",
            "readingList.owner",
            "readingList.provider",
            "readingList.releaseYear",
            "readingList.tags",
            "readingList.title",
            "readingList.writer",
        ];

        Assert.Equal(expected, ReadingListFieldKeys.Fields.Values.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Sorts_KeysNeverChange()
    {
        string[] expected =
        [
            "readingList.created",
            "readingList.itemCount",
            "readingList.releaseYearEnd",
            "readingList.releaseYearStart",
            "readingList.title",
            "readingList.unreadItems",
        ];

        Assert.Equal(expected, ReadingListFieldKeys.Sorts.Values.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Table_HasARowForEveryField()
    {
        Assert.Equal(ReadingListFieldKeys.Fields.Keys.Order(), ReadingListFieldTable.Rows.Keys.Order());
    }
}
