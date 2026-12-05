using Kavita.Models.Images;
using NetVips;

namespace Kavita.Services.Images.ImageSteps;

// This file was ported with AI from KCC

/// <summary>
/// Above 1 darkens the mid-grays, below 1 lightens them; black and white stay put.
/// Same curve as KCC's gammaCorrectImage: out = 255 * (in / 255) ^ Gamma
/// </summary>
public sealed record GammaStep(float Gamma) : IImageStep
{
    public Image Apply(Image image)
    {
        if (image.Format != Enums.BandFormat.Uchar)
        {
            image = image.Colourspace(image.Bands >= 3 ? Enums.Interpretation.Srgb : Enums.Interpretation.Bw);
        }

        // KCC truncates with int(), so floor rather than round
        using var lut = ((Image.Identity() / 255.0).Math2Const(Enums.OperationMath2.Pow, [Gamma]) * 255).Floor()
            .Cast(Enums.BandFormat.Uchar);

        if (!image.HasAlpha()) return image.Maplut(lut).Copy(interpretation: image.Interpretation);

        var color = image.ExtractBand(0, image.Bands - 1).Maplut(lut).Copy(interpretation: image.Interpretation);
        return color.Bandjoin(image[image.Bands - 1]);
    }
}
