using Kavita.Common.Extensions;

namespace Kavita.Common.Tests.Extensions;

public class StringExtensionsTests
{
    #region RemoveInvalidXmlChars

    [Theory]
    [InlineData("\u6d4b\u8bd5\u6807\u9898\0", "\u6d4b\u8bd5\u6807\u9898")] // UTF-16 PDF string with trailing NUL
    [InlineData("\fJohn\bDoe", "JohnDoe")]
    [InlineData("A\u0001\u001FB", "AB")]
    [InlineData("Line\tone\r\nLine two", "Line\tone\r\nLine two")] // Tab, CR and LF are valid XML
    [InlineData("Valid \U0001F600 emoji", "Valid \U0001F600 emoji")]
    [InlineData("\uFFFE\uFFFF", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void RemoveInvalidXmlChars_Test(string? input, string expected)
    {
        Assert.Equal(expected, input.RemoveInvalidXmlChars());
    }

    [Fact]
    public void RemoveInvalidXmlChars_DropsLoneSurrogates()
    {
        // Built in code: xUnit cannot round-trip lone surrogates through InlineData
        var input = "Lone " + (char) 0xD83D + " high, lone " + (char) 0xDE00 + " low";
        Assert.Equal("Lone  high, lone  low", input.RemoveInvalidXmlChars());
    }

    [Fact]
    public void RemoveInvalidXmlChars_ReturnsSameInstanceWhenClean()
    {
        const string input = "Nothing to clean here";
        Assert.Same(input, input.RemoveInvalidXmlChars());
    }

    #endregion
}
