using Kavita.Models.Entities.Enums;
using Kavita.Models.Extensions;
using Kavita.Models.Images;
using Kavita.Services.Images;
using Kavita.Services.Images.ImageSteps;
using Microsoft.Extensions.Logging;
using NetVips;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests.Images;

/// <summary>
/// To look at the output, uncomment the [Fact] on <see cref="GenerateGallery"/>, run it, then open the
/// crop-margins.html it prints. Pages come from the archives in Test Data/KoboOptimizationService
/// </summary>
public class CropMarginsStepTests(ITestOutputHelper output) : AbstractImageTest
{
    private readonly ImagePipeline _pipeline = new(Substitute.For<ILogger<ImagePipeline>>());

    protected override string OutputDirectory { get; } = Path.Join(ImageServiceDirectory, "CropMargins");

    private static readonly (string Key, string Label, ImageRender Render)[] Variants =
    [
        ("fit", "Libra 2 fit", new ImageRender(EncodeFormat.JPEG, [new FitWithinStep(1264, 1680)], 80)),
        ("crop", "Libra 2 crop margins, then fit",
            new ImageRender(EncodeFormat.JPEG, [new FitWithinStep(1264, 1680), new CropMarginsStep(false)], 80)),
        ("numbers", "Libra 2 crop margins and page numbers, then fit",
            new ImageRender(EncodeFormat.JPEG, [new FitWithinStep(1264, 1680), new CropMarginsStep(true)], 80)),
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Apply_WideMargins_CropsAtMost10PercentASide(bool blackBackground)
    {
        var (paper, ink) = blackBackground ? (0, 255) : (255, 0);
        using var page = (Image.Black(20, 20) + ink).Cast(Enums.BandFormat.Uchar)
            .Embed(90, 90, 200, 200, extend: Enums.Extend.Background, background: [paper]);

        using var result = new CropMarginsStep(false).Apply(page.CopyMemory());

        Assert.Equal((160, 160), (result.Width, result.Height));
    }

    [Theory]
    [InlineData(false, 1317)]
    [InlineData(true, 1251)]
    public void Apply_PageNumberBelowArt_CroppedOnlyWhenAsked(bool pageNumbers, int expectedHeight)
    {
        using var art = Image.Black(800, 1200).Cast(Enums.BandFormat.Uchar)
            .Embed(100, 100, 1000, 1500, extend: Enums.Extend.Background, background: [255]);
        using var number = Image.Black(20, 15).Cast(Enums.BandFormat.Uchar);
        using var page = art.Insert(number, 490, 1400);

        using var result = new CropMarginsStep(pageNumbers).Apply(page.CopyMemory());

        Assert.Equal(expectedHeight, result.Height);
    }

    // [Fact]
    public void GenerateGallery()
    {
        ClearOutputs();

        var rows = new List<GalleryRow>();
        foreach (var sample in ExtractSamplePages())
        {
            var cells = new List<GalleryCell> { Cell("Source", sample, Describe(File.ReadAllBytes(sample))) };
            foreach (var (key, label, render) in Variants)
            {
                var result = _pipeline.Render(new ImageSource.FromFile(sample), render);
                var outputPath = OutputPath(sample, key, render.Format.GetExtension());
                File.WriteAllBytes(outputPath, result.Data);
                cells.Add(Cell(label, outputPath, Describe(result.Data), 1264, 1680));
            }

            rows.Add(new GalleryRow(Path.GetFileName(sample), cells));
        }

        output.WriteLine(WriteGallery("crop-margins.html", "Crop margins", rows));
    }

    private static string Describe(byte[] data)
    {
        using var image = Image.NewFromBuffer(data);
        return $"{image.Width}x{image.Height}";
    }
}
