using Kavita.Models.Entities.Enums;
using Kavita.Models.Images;
using Kavita.Services.Helpers.Kobo;
using Kavita.Services.Images.ImageSteps;

namespace Kavita.Services.Tests.Kobo;

public class KoboSpreadPlannerTests
{
    private const int ScreenWidth = 1264;
    private const int ScreenHeight = 1680;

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
}
