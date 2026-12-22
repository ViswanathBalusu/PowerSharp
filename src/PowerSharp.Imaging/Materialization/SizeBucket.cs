// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Geometry;

namespace PowerSharp.Imaging;

/// <summary>The size of a materialized image (spec 14 FR-IMG-632).</summary>
internal static class SizeBucket
{
    /// <summary>Gets the size of the cropped image divided by the largest power of two that keeps both directions at the target.</summary>
    internal static Size2I Get(Size2I cropped, Size2I target)
    {
        int shift = 0;
        while (shift < 30 && cropped.Width >= (long)target.Width << (shift + 1) && cropped.Height >= (long)target.Height << (shift + 1))
        {
            shift++;
        }

        long half = (1L << shift) - 1;
        return new Size2I((int)((cropped.Width + half) >> shift), (int)((cropped.Height + half) >> shift));
    }
}
