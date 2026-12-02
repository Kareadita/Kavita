using System.IO.Compression;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Extensions;
using Kavita.Models.Images;
using Kavita.Services.Images;
using Kavita.Services.Images.ImageSteps;
using Kavita.Services.Scanner;
using Microsoft.Extensions.Logging;
using NetVips;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests.Images;

/// <summary>
/// To look at the output, uncomment the [Fact] on <see cref="GenerateGallery"/>, run it, then open the
/// auto-contrast.html it prints. Pages come from the archives in Test Data/KoboOptimizationService
/// </summary>
public class AutoContrastStepTests(ITestOutputHelper output) : AbstractImageTest
{
    private const int Ink = 38;
    private const int Speck = 10;
    private const int Paper = 235;
    private const int Brightest = 250;

    private static readonly string ArchiveDirectory =
        Path.GetFullPath(Path.Join(Directory.GetCurrentDirectory(), "../../../Test Data/KoboOptimizationService"));

    private readonly ImagePipeline _pipeline = new(Substitute.For<ILogger<ImagePipeline>>());

    protected override string OutputDirectory { get; } = Path.Join(ImageServiceDirectory, "AutoContrast");

    private static readonly (string Key, string Label, ImageRender Render)[] Variants =
    [
        ("contrast", "AutoContrast", new ImageRender(EncodeFormat.PNG, [new AutoContrastStep(false)])),
        ("black-level", "AutoContrast + Black level", new ImageRender(EncodeFormat.PNG, [new AutoContrastStep(true)])),
        ("kobo", "Libra 2: fit, AutoContrast + Black level, grayscale, JPEG 80",
            new ImageRender(EncodeFormat.JPEG, [new FitWithinStep(1264, 1680), new AutoContrastStep(true), new GreyscaleStep()], 80)),
    ];

    [Theory]
    [InlineData(true, 0, 236)]
    [InlineData(false, 29, 239)]
    public void Apply_BlackLevel_SpecksDoNotSetBlackPoint(bool blackLevel, int expectedInk, int expectedPaper)
    {
        using var page = ScannedPage();

        using var result = new AutoContrastStep(blackLevel).Apply(page.CopyMemory());

        Assert.Equal(expectedInk, result.Getpoint(0, 0)[0]);
        Assert.Equal(expectedPaper, result.Getpoint(15, 15)[0]);
    }

    [Fact]
    public void Apply_LowRangePage_Unchanged()
    {
        using var page = Page((x, y) => y < 10 ? 120 : 250);

        using var result = new AutoContrastStep(true).Apply(page.CopyMemory());

        Assert.Equal(120, result.Getpoint(0, 0)[0]);
        Assert.Equal(250, result.Getpoint(15, 15)[0]);
    }

    // [Fact]
    public void GenerateGallery()
    {
        ClearOutputs();

        var pages = ExtractSamplePages();
        var samples = pages
            .Append(FadedCopy(pages.Last()))
            .Concat(GetSamples(CoversDirectory).Where(s => Path.GetFileName(s).StartsWith("comic-normal")));

        var rows = new List<GalleryRow>();
        foreach (var sample in samples)
        {
            var cells = new List<GalleryCell> { Cell("Source", sample, Describe(File.ReadAllBytes(sample))) };
            foreach (var (key, label, render) in Variants)
            {
                var result = _pipeline.Render(new ImageSource.FromFile(sample), render);
                var outputPath = OutputPath(sample, key, render.Format.GetExtension());
                File.WriteAllBytes(outputPath, result.Data);
                cells.Add(Cell(label, outputPath, Describe(result.Data)));
            }

            rows.Add(new GalleryRow(Path.GetFileName(sample), cells));
        }

        output.WriteLine(WriteGallery("auto-contrast.html", "AutoContrast and Black level", rows));
    }

    private List<string> ExtractSamplePages()
    {
        var pages = new List<string>();
        foreach (var archivePath in Directory.EnumerateFiles(ArchiveDirectory, "*.cbz").Where(f => !f.Contains("_output")).Order())
        {
            using var archive = ZipFile.OpenRead(archivePath);
            var entries = archive.Entries.Where(e => Parser.IsImage(e.FullName)).OrderBy(e => e.FullName).ToList();
            int[] picks = [0, 4, entries.Count / 2, entries.Count - 3];

            foreach (var index in picks.Distinct())
            {
                var entry = entries[index];
                var stem = Path.GetFileNameWithoutExtension(archivePath).Replace(' ', '-');
                var path = Path.Join(OutputDirectory, $"{stem}-p{index:000}-page_output{Path.GetExtension(entry.FullName)}");
                entry.ExtractToFile(path, overwrite: true);
                pages.Add(path);
            }
        }

        return pages;
    }

    // The test chapters are clean digital releases already spanning 0 to 255; this stands in for a faded scan
    private string FadedCopy(string page)
    {
        var path = Path.Join(OutputDirectory, "faded-scan-page_output.png");
        using var source = Image.NewFromFile(page);
        using var faded = (source * 0.75 + 40).Cast(Enums.BandFormat.Uchar);
        faded.WriteToFile(path);
        return path;
    }

    private static string Describe(byte[] data)
    {
        using var image = Image.NewFromBuffer(data);
        using var flat = image.HasAlpha() ? image.Flatten(background: [255]) : image.Copy();
        using var gray = flat.Bands >= 3 ? flat.Colourspace(Enums.Interpretation.Bw) : flat.Copy();
        return $"{image.Width}x{image.Height}, {image.Bands} band(s), luminance {gray.Min():0} to {gray.Max():0}, {data.Length / 1024.0:0} KB";
    }

    private static Image ScannedPage()
    {
        return Page((x, y) => (x, y) switch
        {
            (0 or 1, 10) => Speck,
            (19, 19) => Brightest,
            (_, < 10) => Ink,
            _ => Paper,
        });
    }

    private static Image Page(Func<int, int, int> shade)
    {
        var pixels = new int[20, 20];
        for (var y = 0; y < 20; y++)
        {
            for (var x = 0; x < 20; x++)
            {
                pixels[y, x] = shade(x, y);
            }
        }

        return Image.NewFromArray(pixels).Cast(Enums.BandFormat.Uchar);
    }
}
