// Ported from KCC (Kindle Comic Converter): kindlecomicconverter/image.py fillCheck, cropMargin and cropPageNumber,
// kindlecomicconverter/page_number_crop_alg.py get_bbox_crop_margin, get_bbox_crop_margin_page_number,
// ignore_pixels_near_edge and merge_boxes, and kindlecomicconverter/common_crop.py group_close_values, at KCC's
// defaults (cropping power 1.0, no preserved margin, no minimum). KCC is under the ISC license:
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
using System.Collections.Generic;
using System.Linq;
using Kavita.Models.Images;
using NetVips;

namespace Kavita.Services.Images.ImageSteps;

/// <summary>
/// Crops the empty margin around the page's content, never more than 10% from a side. Works on pages with a white
/// or a black background; a blank page is left as is.
/// </summary>
/// <param name="PageNumbers">Also crops a page number sitting alone below the art</param>
public sealed record CropMarginsStep(bool PageNumbers) : ICropStep
{
    // KCC's threshold_from_power(1.0): 240 - 1.0 * 64
    private const int ContentThreshold = 176;
    private const double MaxCropPerSide = 0.1;
    private const byte Content = 255;

    // KCC's page number size limits, as a share of the page's width and height. The expressions are KCC's own so the
    // doubles round the same way
    private const double NumberMaxWidth = 0.015 * 3;
    private const double NumberMaxHeight = 0.02;
    private const double NumberMinWidth = 0.003;
    private const double NumberMinHeight = 0.006;
    private const double NumberWindowHeight = NumberMaxHeight * 1.25;
    private const double NumberMaxGapX = 0.01;
    private const double NumberMaxGapY = 0.002;

    public Image Apply(Image image)
    {
        if (image.Format != Enums.BandFormat.Uchar)
        {
            image = image.Colourspace(image.Bands >= 3 ? Enums.Interpretation.Srgb : Enums.Interpretation.Bw);
        }

        var color = image.HasAlpha() ? image.ExtractBand(0, image.Bands - 1) : image;
        var gray = PillowLuminance.Of(color);
        var width = gray.Width;
        var height = gray.Height;
        var pixels = gray.WriteToMemory<byte>();

        if (HasBlackBackground(pixels, width, height))
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte) (255 - pixels[i]);
            }
        }

        StretchWithCutoff(pixels);
        var blurred = BoxBlur(pixels, width, height);
        var mask = MarkContent(blurred);
        IgnorePixelsNearEdge(mask, width, height);

        var box = ContentBox(mask, width, height);
        if (PageNumbers && box is { } content)
        {
            box = ContentAbovePageNumber(blurred, mask, width, height, content);
        }

        if (box is not { } found) return image;

        return CropWithinLimit(image, found, width, height);
    }

    private static Image CropWithinLimit(Image image, Box box, int width, int height)
    {

        var left = (int) Math.Round(Math.Min(MaxCropPerSide * width, box.Left));
        var top = (int) Math.Round(Math.Min(MaxCropPerSide * height, box.Top));
        var right = (int) Math.Round(Math.Max((1 - MaxCropPerSide) * width, box.Right));
        var bottom = (int) Math.Round(Math.Max((1 - MaxCropPerSide) * height, box.Bottom));
        if (left == 0 && top == 0 && right == width && bottom == height) return image;

        return image.Crop(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// KCC's fillCheck: compares the bounding boxes of the dark and the light pixels; when they are about the same
    /// size, counts 5px strips that are all dark against strips that are all light
    /// </summary>
    private static bool HasBlackBackground(byte[] pixels, int width, int height)
    {
        var light = BoundingBox(pixels, width, height, p => p >= 128);
        var dark = BoundingBox(pixels, width, height, p => p < 128);

        if (light is { } l && dark is { } d)
        {
            double lightArea = l.Area;
            double darkArea = d.Area;
            var difference = (Math.Max(lightArea, darkArea) - Math.Min(lightArea, darkArea)) / Math.Min(lightArea, darkArea) * 100;
            if (difference > 0.5) return darkArea > lightArea;
        }

        var fill = 0;
        for (var start = 0; start < height; start += 5)
        {
            var y = Math.Max(0, Math.Min(start, height - 5));
            fill += StripFill(pixels, width, 0, y, width, Math.Min(5, height));
            start = y;
        }

        for (var start = 0; start < width; start += 5)
        {
            var x = Math.Max(0, Math.Min(start, width - 5));
            fill += StripFill(pixels, width, x, 0, Math.Min(5, width), height);
            start = x;
        }

        return fill > 0;
    }

    // KCC's getImageHistogram: -1 for a strip with no dark pixel, 1 for one with no light pixel
    private static int StripFill(byte[] pixels, int width, int x, int y, int stripWidth, int stripHeight)
    {
        bool anyDark = false, anyLight = false;
        for (var row = y; row < y + stripHeight; row++)
        {
            for (var column = x; column < x + stripWidth; column++)
            {
                if (pixels[row * width + column] < 128)
                {
                    anyDark = true;
                }
                else
                {
                    anyLight = true;
                }
            }
        }

        if (!anyDark) return -1;
        if (!anyLight) return 1;
        return 0;
    }

    /// <summary>
    /// Pillow's ImageOps.autocontrast(img, cutoff=1): drops the darkest and lightest 1% of pixels, then stretches
    /// </summary>
    private static void StretchWithCutoff(byte[] pixels)
    {
        var histogram = new long[256];
        foreach (var pixel in pixels)
        {
            histogram[pixel]++;
        }

        long cut = pixels.Length / 100;
        for (var low = 0; low < 256 && cut > 0; low++)
        {
            var removed = Math.Min(cut, histogram[low]);
            histogram[low] -= removed;
            cut -= removed;
        }

        cut = pixels.Length / 100;
        for (var high = 255; high >= 0 && cut > 0; high--)
        {
            var removed = Math.Min(cut, histogram[high]);
            histogram[high] -= removed;
            cut -= removed;
        }

        var lo = Array.FindIndex(histogram, c => c > 0);
        var hi = Array.FindLastIndex(histogram, c => c > 0);
        if (hi <= lo) return;

        var scale = 255.0 / (hi - lo);
        var lut = new byte[256];
        for (var shade = 0; shade < 256; shade++)
        {
            lut[shade] = (byte) Math.Clamp((int) Math.Truncate(shade * scale - lo * scale), 0, 255);
        }

        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = lut[pixels[i]];
        }
    }

    /// <summary>
    /// Pillow's ImageFilter.BoxBlur(1): a 3-pixel mean across, then down, edges repeated, with Pillow's fixed-point rounding
    /// </summary>
    private static byte[] BoxBlur(byte[] pixels, int width, int height)
    {
        const long weight = (1L << 24) / 3;
        const long half = 1L << 23;

        var across = new byte[pixels.Length];
        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            for (var x = 0; x < width; x++)
            {
                long sum = pixels[row + Math.Max(x - 1, 0)] + pixels[row + x] + pixels[row + Math.Min(x + 1, width - 1)];
                across[row + x] = (byte) ((sum * weight + half) >> 24);
            }
        }

        var blurred = new byte[pixels.Length];
        for (var y = 0; y < height; y++)
        {
            var above = Math.Max(y - 1, 0) * width;
            var row = y * width;
            var below = Math.Min(y + 1, height - 1) * width;
            for (var x = 0; x < width; x++)
            {
                long sum = across[above + x] + across[row + x] + across[below + x];
                blurred[row + x] = (byte) ((sum * weight + half) >> 24);
            }
        }

        return blurred;
    }

    private static byte[] MarkContent(byte[] pixels)
    {
        var mask = new byte[pixels.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            mask[i] = pixels[i] <= ContentThreshold ? Content : (byte) 0;
        }

        return mask;
    }

    /// <summary>
    /// KCC's ignore_pixels_near_edge: a few specks in the outer 2% of a side (a scanner edge, a dirty glass) are dropped
    /// when the band just inside them is nearly empty, so they do not stop the crop
    /// </summary>
    private static void IgnorePixelsNearEdge(byte[] mask, int width, int height)
    {
        // KCC skips this on pages too small for the 2% and 2.5% bands to differ
        if ((int) (0.02 * height) == (int) (0.025 * height)) return;
        if ((int) (0.02 * width) == (int) (0.025 * width)) return;

        Box[] edges =
        [
            new(0, 0, width, (int) (0.02 * height)),
            new(0, (int) (0.98 * height), width, height),
            new(0, 0, (int) (0.02 * width), height),
            new((int) (0.98 * width), 0, width, height),
        ];
        Box[] inners =
        [
            new((int) (0.02 * width), (int) (0.02 * height), (int) (0.98 * width), (int) (0.025 * height)),
            new((int) (0.02 * width), (int) (0.975 * height), (int) (0.98 * width), (int) (0.98 * height)),
            new((int) (0.02 * width), (int) (0.02 * height), (int) (0.025 * width), (int) (0.98 * height)),
            new((int) (0.975 * width), (int) (0.02 * height), (int) (0.98 * width), (int) (0.98 * height)),
        ];

        for (var side = 0; side < edges.Length; side++)
        {
            var inner = inners[side];
            var imperfections = (double) Count(mask, width, inner) / inner.Area;

            if (imperfections is > 0 and < 0.001)
            {
                Clear(mask, width, inner);
            }

            if (imperfections < 0.001 && Count(mask, width, edges[side]) > 0)
            {
                Clear(mask, width, edges[side]);
            }
        }
    }

    private static long Count(byte[] mask, int width, Box box)
    {
        long count = 0;
        for (var y = box.Top; y < box.Bottom; y++)
        {
            for (var x = box.Left; x < box.Right; x++)
            {
                if (mask[y * width + x] == Content)
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static void Clear(byte[] mask, int width, Box box)
    {
        for (var y = box.Top; y < box.Bottom; y++)
        {
            Array.Clear(mask, y * width + box.Left, box.Right - box.Left);
        }
    }

    /// <summary>
    /// KCC's get_bbox_crop_margin_page_number: looks for shapes in a band 2.5% of the page tall at the bottom of the
    /// content. When the lowest of them is the only one at its height and is number-sized, the content box is
    /// measured again above it. Null means nothing is left to keep, so the page is not cropped
    /// </summary>
    private static Box? ContentAbovePageNumber(byte[] blurred, byte[] mask, int width, int height, Box content)
    {
        var windowHeight = (int) (height * NumberWindowHeight);
        var windowTop = content.Bottom - windowHeight;
        var maxGapX = width * NumberMaxGapX;
        var maxGapY = height * NumberMaxGapY;

        var shapes = new List<Shape>();
        var columns = new List<int>();
        for (var row = 0; row < windowHeight; row++)
        {
            var y = windowTop + row;
            columns.Clear();
            for (var x = content.Left; x < content.Right; x++)
            {
                // Pillow's crop fills rows above the page with 0, which reads as content
                var shade = y < 0 ? 0 : blurred[y * width + x];
                if (shade <= ContentThreshold)
                {
                    columns.Add(x - content.Left);
                }
            }

            AddRowShapes(columns, row, maxGapX, shapes);
        }

        var candidates = MergeCloseShapes(shapes, maxGapX, maxGapY)
            .Where(s => s.Right - s.Left >= width * NumberMinWidth && s.Bottom - s.Top >= height * NumberMinHeight)
            .ToList();

        var lowest = candidates.Where(s => s.Bottom == windowHeight - 1).ToList();
        var lowestTop = lowest.Count > 0 ? lowest.Min(s => s.Top) : 0;
        var sameHeight = candidates.Where(s => s.Bottom >= lowestTop).ToList();

        if (sameHeight is not [var number]) return content;
        if (number.Right - number.Left > width * NumberMaxWidth) return content;
        if (number.Bottom - number.Top > Math.Max(height * NumberMaxHeight, 3)) return content;

        // KCC also drops the row just above the number
        var keepRows = content.Bottom - (windowHeight - number.Top + 1);
        if (keepRows <= 0) return content;

        return BoundingBox(mask, width, keepRows, p => p == Content);
    }

    /// <summary>
    /// KCC's group_close_values: joins the content columns of one row into runs no more than maxGap apart
    /// </summary>
    private static void AddRowShapes(List<int> columns, int row, double maxGap, List<Shape> shapes)
    {
        int start = -1, end = 0;
        foreach (var x in columns)
        {
            if (start == -1)
            {
                start = x;
                end = x;
            }
            else if (x - end <= maxGap)
            {
                end = x;
            }
            else
            {
                // KCC drops the column that opens a gap, the next run starts from the column after it
                shapes.Add(new Shape(start, end, row, row));
                start = -1;
                end = -1;
            }
        }

        if (start != -1)
        {
            shapes.Add(new Shape(start, end, row, row));
        }
    }

    /// <summary>
    /// KCC's merge_boxes: merges shapes within the gap of each other until none are, in KCC's order, as the result
    /// depends on it
    /// </summary>
    private static List<Shape> MergeCloseShapes(List<Shape> shapes, double maxGapX, double maxGapY)
    {
        var j = 0;
        while (j < shapes.Count - 1)
        {
            var first = shapes[j];
            var close = new List<Shape> { first };
            var others = new List<Shape>();
            for (var i = j + 1; i < shapes.Count; i++)
            {
                var other = shapes[i];
                var isClose = !(other.Left - maxGapX > first.Right || other.Right + maxGapX < first.Left ||
                                other.Top - maxGapY > first.Bottom || other.Bottom + maxGapY < first.Top);
                (isClose ? close : others).Add(other);
            }

            if (close.Count == 1)
            {
                j++;
                continue;
            }

            var merged = new Shape(close.Min(s => s.Left), close.Max(s => s.Right), close.Min(s => s.Top), close.Max(s => s.Bottom));
            shapes = [..shapes.Take(j), ..others, merged];
            j = 0;
        }

        return shapes;
    }

    private static Box? ContentBox(byte[] mask, int width, int height) =>
        BoundingBox(mask, width, height, p => p == Content);

    // Pillow's getbbox: right and bottom are exclusive
    private static Box? BoundingBox(byte[] pixels, int width, int height, Func<byte, bool> include)
    {
        int left = width, top = height, right = -1, bottom = -1;
        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            for (var x = 0; x < width; x++)
            {
                if (!include(pixels[row + x])) continue;

                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = y;
            }
        }

        return right < 0 ? null : new Box(left, top, right + 1, bottom + 1);
    }

    private readonly record struct Box(int Left, int Top, int Right, int Bottom)
    {
        public long Area => (long) (Right - Left) * (Bottom - Top);
    }

    // All four edges inclusive, as KCC's boxes are
    private readonly record struct Shape(int Left, int Right, int Top, int Bottom);
}
