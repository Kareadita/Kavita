using NetVips;

namespace Kavita.Services.Images.ImageSteps;

/// <summary>
/// Pillow's convert('L'), which the KCC ports measure pages with: ITU-R 601 weights, rounded.
/// libvips' own Bw conversion weighs differently, so its numbers would not match KCC's
/// </summary>
internal static class PillowLuminance
{
    /// <param name="image">Uchar, one band or three, no alpha</param>
    public static Image Of(Image image)
    {
        if (image.Bands == 1) return image;

        return (image.Recomb(Image.NewFromArray(new[,] { { 0.299, 0.587, 0.114 } })) + 0.5).Cast(Enums.BandFormat.Uchar);
    }
}
