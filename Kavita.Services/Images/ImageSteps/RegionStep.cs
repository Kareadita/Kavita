using Kavita.Models.Images;
using NetVips;

namespace Kavita.Services.Images.ImageSteps;

/// <summary>
/// Keeps one rectangle of the source page, in source pixels. Used to cut a two-page spread into its halves
/// </summary>
public sealed record RegionStep(int Left, int Top, int Width, int Height) : ISourceStep
{
    public Image Apply(Image image)
    {
        return image.Crop(Left, Top, Width, Height);
    }
}
