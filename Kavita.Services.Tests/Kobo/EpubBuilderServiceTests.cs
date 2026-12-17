using System.IO.Compression;
using System.Xml.Linq;
using Kavita.API.Database;
using Kavita.API.Services;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Metadata;
using Kavita.Models.DTOs.Person;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Images;
using Kavita.Models.Kobo;
using Kavita.Services.Helpers;
using Kavita.Services.Images;
using Kavita.Services.Images.ImageSteps;
using Kavita.Services.Kobo;
using Microsoft.Extensions.Logging;
using NetVips;
using NSubstitute;

namespace Kavita.Services.Tests.Kobo;

public class EpubBuilderServiceTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "kavita-epub-builder-" + Guid.NewGuid().ToString("N"));

    public EpubBuilderServiceTests()
    {
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public async Task Build_SplitSpread_WritesTwoSections()
    {
        List<string> pages =
        [
            WritePage("001.png", Image.Black(728, 1003)),
            WritePage("002.png", Image.Black(728, 993).Embed(0, 0, 1456, 993, extend: Enums.Extend.Background, background: [255])),
            WritePage("003.png", Image.Black(728, 1003)),
        ];
        var outputPath = Path.Join(_directory, "out.epub");
        var options = new BuildEpubOptions("Spreads", pages,
            new ImageRender(EncodeFormat.PNG, [new FitWithinStep(1264, 1680)]), ReadingDirection.RightToLeft,
            new ChapterDto { Id = 1, Pages = pages.Count, Language = "en", Files = [] }, outputPath,
            new KoboSpreadSettings(KoboSpreadMode.Split, 1264, 1680));

        await CreateBuilder().BuildEpubAsync(options, 1);

        using var epub = ZipFile.OpenRead(outputPath);
        Assert.Equal(["section1.html", "section2.html", "section2-2.html", "section3.html"], SpineFiles(epub));
        Assert.Equal(["section1.html", "section2.html", "section3.html"], PageListFiles(epub));

        using var firstHalf = Image.NewFromBuffer(ReadEntry(epub, ImageOf(epub, "section2.html")));
        Assert.Equal(255, firstHalf.Min());
    }

    [Theory]
    [MemberData(nameof(HostileText.Indexes), MemberType = typeof(HostileText))]
    public async Task Build_HostileText_WritesReadableMetadata(int index)
    {
        var (_, text) = HostileText.Cases[index];
        List<string> pages = [WritePage("001.png", Image.Black(728, 1003))];
        var outputPath = Path.Join(_directory, $"hostile-{index}.epub");
        var person = new PersonDto { Name = text };
        var chapter = new ChapterDto
        {
            Id = 1, Pages = pages.Count, Language = "en", Files = [], Summary = text,
            Writers = [person], Pencillers = [person], Publishers = [person],
            Genres = [new GenreTagDto { Title = text }], Tags = [new TagDto { Title = text }],
        };
        var options = new BuildEpubOptions(text, pages,
            new ImageRender(EncodeFormat.PNG, [new FitWithinStep(1264, 1680)]), ReadingDirection.LeftToRight,
            chapter, outputPath, new KoboSpreadSettings(KoboSpreadMode.Split, 1264, 1680));

        await CreateBuilder().BuildEpubAsync(options, 1);

        using var epub = ZipFile.OpenRead(outputPath);
        var opf = ReadXml(epub, OpfPath(epub));
        var title = opf.Descendants().Single(e => e.Name.LocalName == "title").Value;
        Assert.False(string.IsNullOrWhiteSpace(title));
    }

    private string WritePage(string name, Image page)
    {
        var path = Path.Join(_directory, name);
        using (page)
        using (var uchar = page.Cast(Enums.BandFormat.Uchar))
        {
            uchar.WriteToFile(path);
        }

        return path;
    }

    private static EpubBuilderService CreateBuilder()
    {
        return new EpubBuilderService(Substitute.For<IUnitOfWork>(), Substitute.For<IDirectoryService>(),
            new ImagePipeline(Substitute.For<ILogger<ImagePipeline>>()), Localization(), Substitute.For<ILogger<EpubBuilderService>>());
    }

    private static ILocalizationService Localization()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.TranslateAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<object[]>()).Returns(ci => ci.ArgAt<string>(1));
        return localization;
    }

    private static XDocument ReadXml(ZipArchive epub, string path)
    {
        using var stream = epub.GetEntry(path)!.Open();
        return XDocument.Load(stream);
    }

    private static byte[] ReadEntry(ZipArchive epub, string path)
    {
        using var stream = epub.GetEntry(path)!.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static string OpfPath(ZipArchive epub)
    {
        var container = ReadXml(epub, "META-INF/container.xml");
        return container.Descendants().First(e => e.Name.LocalName == "rootfile").Attribute("full-path")!.Value;
    }

    private static List<string> SpineFiles(ZipArchive epub)
    {
        var opf = ReadXml(epub, OpfPath(epub));
        var hrefs = opf.Descendants().Where(e => e.Name.LocalName == "item")
            .ToDictionary(e => e.Attribute("id")!.Value, e => e.Attribute("href")!.Value);

        return opf.Descendants().Where(e => e.Name.LocalName == "itemref")
            .Select(e => Path.GetFileName(hrefs[e.Attribute("idref")!.Value]))
            .Where(f => f.StartsWith("section"))
            .ToList();
    }

    private static List<string> PageListFiles(ZipArchive epub)
    {
        var navEntry = epub.Entries.First(e => e.Name.Contains("nav") && e.Name.EndsWith("html"));
        var nav = ReadXml(epub, navEntry.FullName);
        var pageList = nav.Descendants().First(e => e.Name.LocalName == "nav"
            && e.Attributes().Any(a => a.Name.LocalName == "type" && a.Value == "page-list"));

        return pageList.Descendants().Where(e => e.Name.LocalName == "a")
            .Select(e => Path.GetFileName(e.Attribute("href")!.Value))
            .ToList();
    }

    private static string ImageOf(ZipArchive epub, string section)
    {
        var page = ReadXml(epub, $"EPUB/{section}");
        var src = page.Descendants().First(e => e.Name.LocalName == "img").Attribute("src")!.Value;
        return $"EPUB/{src}";
    }

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch (IOException) { }
    }
}
