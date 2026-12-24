// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Conversion;

/// <summary>The part of an image that its uses show, and the crop that each of them has of that part.</summary>
/// <param name="Region">The part in whole pixels.</param>
/// <param name="SourceRects">The crops, in the order of the uses; <see langword="null"/> for none.</param>
internal sealed record CropPlan(ImagePixelRect Region, IReadOnlyList<RelativeRect?> SourceRects);

/// <summary>Finds what every use of an image crops away (spec 34 section 6.4 step 4, FR-LOW-063).</summary>
internal static class CropApplier
{
    /// <summary>Plans the crop of an image to the union of the regions that its uses show.</summary>
    /// <param name="image">The image with its uses.</param>
    /// <returns>The plan, or <see langword="null"/> when a use shows the whole image or cannot get another crop.</returns>
    public static CropPlan? Plan(AnalyzedImage image)
    {
        int width = image.Image.Info.PixelWidth;
        int height = image.Image.Info.PixelHeight;
        double left = 1, top = 1, right = 0, bottom = 0;
        foreach (ImageUse use in image.Uses)
        {
            if (!use.CanCrop)
            {
                return null;
            }

            // A negative crop is a margin around the image.
            RelativeRect crop = ImageUseAnalyzer.CropOf(use);
            (double l, double t, double r, double b) = (Inside(crop.Left), Inside(crop.Top), 1 - Inside(crop.Right), 1 - Inside(crop.Bottom));
            if (l >= r || t >= b)
            {
                return null;
            }

            (left, top, right, bottom) = (Math.Min(left, l), Math.Min(top, t), Math.Max(right, r), Math.Max(bottom, b));
        }

        // Outwards to whole pixels; what is less than a thousandth of a pixel is an error of the numbers.
        int x = Math.Max(0, (int)Math.Floor((left * width) + 0.001));
        int y = Math.Max(0, (int)Math.Floor((top * height) + 0.001));
        int xEnd = Math.Min(width, (int)Math.Ceiling((right * width) - 0.001));
        int yEnd = Math.Min(height, (int)Math.Ceiling((bottom * height) - 0.001));
        if (x == 0 && y == 0 && xEnd == width && yEnd == height)
        {
            return null;
        }

        var region = new ImagePixelRect(x, y, xEnd - x, yEnd - y);
        var rects = new List<RelativeRect?>(image.Uses.Count);
        foreach (ImageUse use in image.Uses)
        {
            RelativeRect crop = ImageUseAnalyzer.CropOf(use);
            var own = new RelativeRect(
                Side(crop.Left, width, x, region.Width),
                Side(crop.Top, height, y, region.Height),
                Side(crop.Right, width, width - xEnd, region.Width),
                Side(crop.Bottom, height, height - yEnd, region.Height));
            rects.Add(own == RelativeRect.None ? null : own);
        }

        return new CropPlan(region, rects);
    }

    private static double Inside(Ratio side)
    {
        return Math.Max(0, side.Units) / (double)Ratio.UnitsPerWhole;
    }

    // The distance from the side of the old image, less what was cut off there, against the new size. A margin stays the same length.
    private static Ratio Side(Ratio side, int size, int cut, int newSize)
    {
        double pixels = (side.Units / (double)Ratio.UnitsPerWhole * size) - cut;
        return new Ratio((int)Math.Clamp(Math.Round(pixels / newSize * Ratio.UnitsPerWhole, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue));
    }
}
