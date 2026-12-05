// Ported from KCC (Kindle Comic Converter), kindlecomicconverter/image.py autocontrastImage and autolevelImage,
// which uses Pillow's ImageOps.autocontrast(preserve_tone=True). KCC is under the ISC license:
//
// Copyright (c) 2012-2025 Ciro Mattia Gonano <ciromattia@gmail.com>
// Copyright (c) 2013-2019 Paweł Jastrzębski <pawelj@iosphe.re>
// Copyright (c) 2021-2023 Darodi (https://github.com/darodi)
// Copyright (c) 2023-2025 Alex Xu (https://github.com/axu2)
//
// Permission to use, copy, modify, and/or distribute this software for any purpose with or without fee is hereby
// granted, provided that the above copyright notice and this permission notice appear in all copies.
//
// THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH REGARD TO THIS SOFTWARE INCLUDING ALL
// IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT,
// INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN
// AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION WITH THE USE OR
// PERFORMANCE OF THIS SOFTWARE.

// This file was ported with AI

using System;
using Kavita.Models.Images;
using NetVips;

namespace Kavita.Services.Images.ImageSteps;

/// <summary>
/// Stretches the page so its darkest pixel becomes 0 and its brightest 255, measured on luminance so colors keep
/// their hue. With <paramref name="BlackLevel"/>, the most common shade from 0 to 63 is taken as black first, so a few
/// specks darker than the ink do not set the black point. A page whose luminance range is under 159 is left as is.
/// </summary>
public sealed record AutoContrastStep(bool BlackLevel) : IRandomAccessStep
{
    // KCC: "if image is extremely low contrast, that was probably intentional" (255 - 32 * 3)
    private const int MinLuminanceRange = 159;
    private const int DarkBandEnd = 64;

    public Image Apply(Image image)
    {
        if (image.Format != Enums.BandFormat.Uchar)
        {
            image = image.Colourspace(image.Bands >= 3 ? Enums.Interpretation.Srgb : Enums.Interpretation.Bw);
        }

        var alpha = image.HasAlpha() ? image[image.Bands - 1] : null;
        var color = alpha == null ? image : image.ExtractBand(0, image.Bands - 1);

        var luminance = PillowLuminance.Of(color);
        var histogram = LuminanceHistogram.Of(luminance);
        if (histogram.High - histogram.Low < MinLuminanceRange) return image;

        Image working = color;
        if (BlackLevel)
        {
            var blackPoint = histogram.MostCommonDarkShade;

            // Raising luminance by d raises R, G and B by d each, the same as KCC's round trip through YCbCr
            var lift = (luminance < blackPoint).Ifthenelse(blackPoint - luminance, 0);
            working = (working + lift).Cast(Enums.BandFormat.Uchar);
            histogram = LuminanceHistogram.Of(PillowLuminance.Of(working));
        }

        var low = histogram.Low;
        var high = histogram.High;
        if (high > low)
        {
            var scale = 255.0 / (high - low);
            // Pillow truncates with int(), so floor rather than round to match KCC's output
            working = (working * scale - low * scale).Floor().Cast(Enums.BandFormat.Uchar);
        }

        working = working.Copy(interpretation: color.Interpretation);
        return alpha == null ? working : working.Bandjoin(alpha);
    }

    private readonly record struct LuminanceHistogram(int Low, int High, int MostCommonDarkShade)
    {
        public static LuminanceHistogram Of(Image luminance)
        {
            using var histogram = luminance.HistFind();
            var counts = histogram.WriteToMemory<uint>();

            var low = Array.FindIndex(counts, c => c > 0);
            var high = Array.FindLastIndex(counts, c => c > 0);

            // On a tie the lowest shade wins, as KCC's h.index(max(h[:64])) does
            var darkest = 0;
            for (var shade = 1; shade < DarkBandEnd; shade++)
            {
                if (counts[shade] > counts[darkest])
                {
                    darkest = shade;
                }
            }

            return new LuminanceHistogram(low, high, darkest);
        }
    }
}
