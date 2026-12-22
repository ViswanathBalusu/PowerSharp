// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Pictures;

/// <summary>The crops of spec 14 sections 6.4.1 and 6.4.2 (FR-IMG-111, FR-IMG-112), in fractions rounded to 1/100,000.</summary>
internal static class CropMath
{
    /// <summary>Gets the crop that makes the visible part of an image cover a region without distortion (section 6.4.1).</summary>
    /// <param name="imageAspect">The width of the natural size over its height, positive.</param>
    /// <param name="frameAspect">The width of the region over its height, positive.</param>
    /// <param name="focus">The point of the image that stays in view.</param>
    /// <returns>The crop; only one axis is cut.</returns>
    internal static CropInsets Fill(double imageAspect, double frameAspect, FocalPoint focus)
    {
        if (imageAspect > frameAspect)
        {
            double v = frameAspect / imageAspect;
            double left = Math.Clamp(focus.X - (v / 2), 0, 1 - v);
            return new CropInsets(Round(left), Ratio.Zero, Round(1 - v - left), Ratio.Zero);
        }

        double h = imageAspect / frameAspect;
        double top = Math.Clamp(focus.Y - (h / 2), 0, 1 - h);
        return new CropInsets(Ratio.Zero, Round(top), Ratio.Zero, Round(1 - h - top));
    }

    /// <summary>Gets the negative crop that shows the whole image inside a region without distortion (section 6.4.2).</summary>
    /// <param name="imageAspect">The width of the natural size over its height, positive.</param>
    /// <param name="frameAspect">The width of the region over its height, positive.</param>
    /// <returns>The crop; only one axis is padded.</returns>
    internal static CropInsets Fit(double imageAspect, double frameAspect)
    {
        if (imageAspect > frameAspect)
        {
            Ratio pad = Round((1 - (imageAspect / frameAspect)) / 2);
            return new CropInsets(Ratio.Zero, pad, Ratio.Zero, pad);
        }

        Ratio side = Round((1 - (frameAspect / imageAspect)) / 2);
        return new CropInsets(side, Ratio.Zero, side, Ratio.Zero);
    }

    // Each inset from -1 to under 1, and opposite insets under 1 together.
    internal static bool IsValid(double left, double top, double right, double bottom)
    {
        return left is >= -1 and < 1 && top is >= -1 and < 1 && right is >= -1 and < 1 && bottom is >= -1 and < 1 && left + right < 1 && top + bottom < 1;
    }

    /// <summary>Rounds a fraction to the nearest 1/100,000, halves away from zero.</summary>
    /// <param name="fraction">The fraction.</param>
    /// <returns>The ratio, clamped to its range.</returns>
    internal static Ratio Round(double fraction)
    {
        double units = Math.Round(fraction * Ratio.UnitsPerWhole, MidpointRounding.AwayFromZero);
        return new Ratio((int)Math.Clamp(units, int.MinValue, int.MaxValue));
    }
}
