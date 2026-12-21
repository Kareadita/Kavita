using System;
using System.Linq;
using Kavita.Database.Extensions.Filters.v3;
using Xunit;

namespace Kavita.Database.Tests.Extensions;

/// <summary>
/// Saved filters store these strings. If renaming an enum member fails a test here, keep the old name
/// </summary>
public class AnnotationFieldKeysTests
{
    [Fact]
    public void Fields_KeysNeverChange()
    {
        string[] expected =
        [
            "annotation.comment",
            "annotation.highlightSlot",
            "annotation.library",
            "annotation.likedBy",
            "annotation.likes",
            "annotation.owner",
            "annotation.selection",
            "annotation.series",
            "annotation.spoiler",
        ];

        Assert.Equal(expected, AnnotationFieldKeys.Fields.Values.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Sorts_KeysNeverChange()
    {
        string[] expected =
        [
            "annotation.color",
            "annotation.created",
            "annotation.lastModified",
            "annotation.owner",
        ];

        Assert.Equal(expected, AnnotationFieldKeys.Sorts.Values.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Table_HasARowForEveryField()
    {
        Assert.Equal(AnnotationFieldKeys.Fields.Keys.Order(), AnnotationFieldTable.Rows.Keys.Order());
    }
}
