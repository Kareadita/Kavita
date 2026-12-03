using System.IO.Compression;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Images;
using Kavita.Services.Helpers.Kobo;
using Kavita.Services.Images;
using Kavita.Services.Images.ImageSteps;
using Kavita.Services.Tests.Images;
using Microsoft.Extensions.Logging;
using NetVips;
using NSubstitute;
using Xunit.Abstractions;

namespace Kavita.Services.Tests.Kobo;

/// <summary>
/// To look at the output, uncomment the [Fact] on <see cref="GenerateGallery"/>, run it, then open the spreads.html it
/// prints. Spread pages come from the archives in Test Data/KoboOptimizationService
/// </summary>
public class KoboSpreadPlannerTests(ITestOutputHelper output) : AbstractImageTest
{
    private const int ScreenWidth = 1264;
    private const int ScreenHeight = 1680;

    protected override string OutputDirectory { get; } = Path.Join(ImageServiceDirectory, "Spreads");

    private static readonly RegionStep LeftHalf = new(0, 0, 728, 993);
    private static readonly RegionStep RightHalf = new(728, 0, 728, 993);

    public static TheoryData<KoboSpreadMode, ReadingDirection, IImageStep?[]> SpreadCases => new()
    {
        { KoboSpreadMode.Leave, ReadingDirection.RightToLeft, [null] },
        { KoboSpreadMode.Split, ReadingDirection.RightToLeft, [RightHalf, LeftHalf] },
        { KoboSpreadMode.Split, ReadingDirection.LeftToRight, [LeftHalf, RightHalf] },
        { KoboSpreadMode.Rotate, ReadingDirection.RightToLeft, [new RotateStep(Clockwise: false)] },
        { KoboSpreadMode.Rotate, ReadingDirection.LeftToRight, [new RotateStep(Clockwise: true)] },
        { KoboSpreadMode.SplitAndRotate, ReadingDirection.RightToLeft, [RightHalf, LeftHalf, new RotateStep(Clockwise: false)] },
    };

    [Theory]
    [MemberData(nameof(SpreadCases))]
    public void Plan_SpreadPerMode(KoboSpreadMode mode, ReadingDirection direction, IImageStep?[] expected)
    {
        var parts = KoboSpreadPlanner.Plan(1456, 993, ScreenWidth, ScreenHeight, mode, direction);

        Assert.Equal(expected, parts);
    }

    [Theory]
    [InlineData(KoboSpreadMode.Split)]
    [InlineData(KoboSpreadMode.SplitAndRotate)]
    public void Plan_VeryWidePage_RotatesInsteadOfSplitting(KoboSpreadMode mode)
    {
        var parts = KoboSpreadPlanner.Plan(2800, 1200, ScreenWidth, ScreenHeight, mode, ReadingDirection.RightToLeft);

        Assert.Equal([new RotateStep(Clockwise: false)], parts);
    }

    [Fact]
    public void Plan_Rotate_SlightlyWidePageThatFitsTurned_Rotates()
    {
        var parts = KoboSpreadPlanner.Plan(1100, 1000, ScreenWidth, ScreenHeight, KoboSpreadMode.Rotate, ReadingDirection.RightToLeft);

        Assert.Equal([new RotateStep(Clockwise: false)], parts);
    }

    [Theory]
    [InlineData(KoboSpreadMode.Split, 728, 1003)]
    [InlineData(KoboSpreadMode.SplitAndRotate, 728, 1003)]
    [InlineData(KoboSpreadMode.Split, 1100, 1000)]
    public void Plan_NotASpread_PageAsIs(KoboSpreadMode mode, int width, int height)
    {
        var parts = KoboSpreadPlanner.Plan(width, height, ScreenWidth, ScreenHeight, mode, ReadingDirection.RightToLeft);

        Assert.Equal([null], parts);
    }

    // [Fact]
    public void GenerateGallery()
    {
        ClearOutputs();
        var pipeline = new ImagePipeline(Substitute.For<ILogger<ImagePipeline>>());
        var fit = new FitWithinStep(ScreenWidth, ScreenHeight);

        var rows = new List<GalleryRow>();
        foreach (var page in ExtractSamplePages(IsLandscape))
        {
            var direction = Path.GetFileName(page).StartsWith("color-") ? ReadingDirection.LeftToRight : ReadingDirection.RightToLeft;
            var header = pipeline.Inspect(new ImageSource.FromFile(page))!;
            var cells = new List<GalleryCell> { Cell("Source", page) };

            foreach (var mode in Enum.GetValues<KoboSpreadMode>())
            {
                var parts = KoboSpreadPlanner.Plan(header.Width, header.Height, ScreenWidth, ScreenHeight, mode, direction);
                for (var i = 0; i < parts.Count; i++)
                {
                    IReadOnlyList<IImageStep> steps = parts[i] is { } step ? [step, fit] : [fit];
                    var result = pipeline.Render(new ImageSource.FromFile(page), new ImageRender(EncodeFormat.JPEG, steps, 80));
                    var outputPath = OutputPath(page, $"{mode}-{i + 1}", ".jpg");
                    File.WriteAllBytes(outputPath, result.Data);
                    cells.Add(Cell($"{mode} {i + 1} of {parts.Count}, {direction}", outputPath, boxWidth: ScreenWidth, boxHeight: ScreenHeight));
                }
            }

            rows.Add(new GalleryRow(Path.GetFileName(page), cells));
        }

        output.WriteLine(WriteGallery("spreads.html", $"Spreads on a {ScreenWidth}x{ScreenHeight} screen", rows));
    }

    private static bool IsLandscape(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        using var image = Image.NewFromBuffer(memory.ToArray());
        return image.Width > image.Height;
    }
}
