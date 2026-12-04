using Kavita.Models.Images;
using NetVips;

namespace Kavita.Services.Images.ImageSteps;

/// <summary>
/// Turns the page a quarter turn. Counterclockwise brings the right edge to the top, clockwise the left edge
/// </summary>
public sealed record RotateStep(bool Clockwise) : ISourceStep, IRandomAccessStep
{
    public Image Apply(Image image)
    {
        return image.Rot(Clockwise ? Enums.Angle.D90 : Enums.Angle.D270);
    }
}
