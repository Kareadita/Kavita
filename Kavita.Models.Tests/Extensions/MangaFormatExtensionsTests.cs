using Kavita.Models.DTOs.Kobo;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Extensions;

namespace Kavita.Models.Tests.Extensions;

public class MangaFormatExtensionsTests
{
    [Theory]
    [InlineData(MangaFormat.Archive, true, KoboFormat.Epub3Fl)]
    [InlineData(MangaFormat.Image, true, KoboFormat.Epub3Fl)]
    [InlineData(MangaFormat.Pdf, true, KoboFormat.Epub3Fl)]
    [InlineData(MangaFormat.Epub, true, KoboFormat.Kepub)]
    [InlineData(MangaFormat.Epub, false, KoboFormat.Epub3)]
    public void GetKoboFormat_PageImageFormatsAreFixedLayout(MangaFormat format, bool canKepubify, KoboFormat expected)
    {
        Assert.Equal(expected, format.GetKoboFormat(canKepubify));
    }
}
