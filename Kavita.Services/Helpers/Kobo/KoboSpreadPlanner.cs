using System.Collections.Generic;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Images;
using Kavita.Services.Images.ImageSteps;

namespace Kavita.Services.Helpers.Kobo;

// Ported from KCC (Kindle Comic Converter): kindlecomicconverter/image.py ComicPage.splitPage, the spread test, the
// 1.8 bisect threshold and the rotate-only branch. KCC rotates counterclockwise unless --rotateright; here the
// direction follows the reading direction. KCC is under the ISC license:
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

// This was ported with AI

public static class KoboSpreadPlanner
{
    private const float SpreadRatio = 1.16f;
    private const float BisectRatio = 1.8f;

    /// <summary>
    /// The pages one source page becomes, in reading order. Each entry is the step that runs before the render's steps;
    /// null keeps the page as it is
    /// </summary>
    /// <example>A 1456x993 spread on a 1264x1680 screen, Split, right to left: [right half, left half]</example>
    public static IReadOnlyList<IImageStep?> Plan(int width, int height, int screenWidth, int screenHeight,
        KoboSpreadMode mode, ReadingDirection direction)
    {
        if (mode == KoboSpreadMode.Leave) return [null];

        var oppositeShape = width > height != screenWidth > screenHeight;
        if (!oppositeShape) return [null];

        var rotate = new RotateStep(Clockwise: direction != ReadingDirection.RightToLeft);

        if (mode == KoboSpreadMode.Rotate && width <= screenHeight && height <= screenWidth) return [rotate];

        var ratio = (float) width / height;
        if (ratio <= SpreadRatio) return [null];

        var parts = new List<IImageStep?>(3);
        if (mode != KoboSpreadMode.Rotate && ratio < BisectRatio)
        {
            var halves = Halves(width, height);
            parts.AddRange(direction == ReadingDirection.RightToLeft ? [halves[1], halves[0]] : halves);
        }

        if (mode != KoboSpreadMode.Split || ratio >= BisectRatio)
        {
            parts.Add(rotate);
        }

        return parts;
    }

    /// <summary>
    /// Left then right for a landscape page, top then bottom for a portrait one
    /// </summary>
    private static RegionStep[] Halves(int width, int height)
    {
        if (width > height)
        {
            var half = width / 2;
            return [new RegionStep(0, 0, half, height), new RegionStep(half, 0, width - half, height)];
        }

        var halfHeight = height / 2;
        return [new RegionStep(0, 0, width, halfHeight), new RegionStep(0, halfHeight, width, height - halfHeight)];
    }
}
