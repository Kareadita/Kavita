using System;
using System.Linq;
using Kavita.Database.Extensions.Filters.v3;
using Xunit;

namespace Kavita.Database.Tests.Extensions;

/// <summary>
/// Saved filters store these strings. If renaming an enum member fails a test here, keep the old name
/// </summary>
public class PersonFieldKeysTests
{
    [Fact]
    public void Fields_KeysNeverChange()
    {
        string[] expected =
        [
            "person.chapterCount",
            "person.library",
            "person.name",
            "person.role",
            "person.seriesCount",
        ];

        Assert.Equal(expected, PersonFieldKeys.Fields.Values.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Sorts_KeysNeverChange()
    {
        string[] expected =
        [
            "person.chapterCount",
            "person.name",
            "person.seriesCount",
        ];

        Assert.Equal(expected, PersonFieldKeys.Sorts.Values.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Table_HasARowForEveryField()
    {
        Assert.Equal(PersonFieldKeys.Fields.Keys.Order(), PersonFieldTable.Rows.Keys.Order());
    }
}
