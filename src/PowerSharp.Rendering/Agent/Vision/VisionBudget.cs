// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Vision;

/// <summary>The most pixels that a vision model takes without scaling an image down itself (FR-AIX-170, FR-AIX-176).</summary>
/// <param name="MaxLongEdge">The most pixels of the longer side.</param>
/// <param name="MaxPixels">The most pixels of the image.</param>
public readonly record struct VisionBudget(int MaxLongEdge, long MaxPixels)
{
    private const int LargestEdge = 16_384;
    private const long MostPixels = 67_108_864;

    /// <summary>Checks the values.</summary>
    internal void Validate()
    {
        if (MaxLongEdge is < 1 or > LargestEdge)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxLongEdge), MaxLongEdge, FormattableString.Invariant($"The long edge must be from 1 to {LargestEdge} pixels."));
        }

        if (MaxPixels is < 1 or > MostPixels)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxPixels), MaxPixels, FormattableString.Invariant($"The number of pixels must be from 1 to {MostPixels}."));
        }
    }

    /// <summary>Gets the largest scale, in pixels per point, at which an area keeps to both limits.</summary>
    internal double GetScale(SizeF area)
    {
        double longest = Math.Max(area.Width, area.Height);
        return Math.Min(MaxLongEdge / longest, Math.Sqrt(MaxPixels / ((double)area.Width * area.Height)));
    }

    /// <summary>Gets the size of the image of an area: the scaled sides rounded down, so that both limits hold, and at least 1.</summary>
    internal (int Width, int Height) Fit(SizeF area)
    {
        double scale = GetScale(area);
        int width = Side(area.Width * scale, MaxLongEdge);
        int height = Side(area.Height * scale, MaxLongEdge);

        // A side that was raised to 1 can break the limit of pixels.
        return (long)width * height <= MaxPixels ? (width, height) : (Side(width, MaxPixels / height), Side(height, MaxPixels));
    }

    private static int Side(double pixels, double most)
    {
        // The small addition keeps a whole number that the division made a little smaller.
        return (int)Math.Clamp(Math.Floor(pixels + 1e-6), 1, Math.Max(most, 1));
    }
}
