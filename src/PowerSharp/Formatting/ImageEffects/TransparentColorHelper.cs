// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>Makes one color of a picture transparent (FR-FMT-171).</summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public static class TransparentColorHelper
{
    /// <summary>The largest tolerance: it takes 27 effects, and the next one would use up the 64 that a picture may have.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    private const int MaxTolerance = 4;

    /// <summary>Makes the opaque pixels of one color transparent.</summary>
    /// <remarks>
    /// The effect of the file format (<c>a:clrChange</c>) has no tolerance; PowerPoint matches every channel within 1 level. A larger tolerance is therefore made of several
    /// effects with neighboring colors, 8 for the default of 2, which PowerPoint draws the same. Only an sRGB color without transforms has neighbors; any other gets one effect.
    /// The effects come before those that the picture has, because these can change its colors.
    /// </remarks>
    /// <param name="blip">The picture.</param>
    /// <param name="color">The color.</param>
    /// <param name="tolerance">The largest difference of a channel in levels of 0 to 255; at most 4. A tolerance of 0 has the result of 1.</param>
    /// <returns>A copy of the picture with the effects.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="blip"/> or <paramref name="color"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is less than 0 or greater than 4.</exception>
    public static Blip WithTransparentColor(this Blip blip, ColorSpec color, int tolerance = 2)
    {
        ArgumentNullException.ThrowIfNull(blip);
        ArgumentNullException.ThrowIfNull(color);
        ArgumentOutOfRangeException.ThrowIfNegative(tolerance);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tolerance, MaxTolerance);
        var effects = new List<ImageEffect>();
        if (color.Kind == ColorKind.Srgb && color.Transforms.Count == 0)
        {
            Rgb24 center = color.Srgb;
            foreach (byte red in GetCenters(center.R, tolerance))
            {
                foreach (byte green in GetCenters(center.G, tolerance))
                {
                    foreach (byte blue in GetCenters(center.B, tolerance))
                    {
                        effects.Add(ToTransparent(ColorSpec.FromSrgb(red, green, blue)));
                    }
                }
            }
        }
        else
        {
            effects.Add(ToTransparent(color));
        }

        effects.AddRange(blip.Effects);
        return blip.WithEffects(effects);
    }

    private static ColorChangeEffect ToTransparent(ColorSpec color)
    {
        return new ColorChangeEffect(color, color.WithAlpha(default));
    }

    /// <summary>Gets the fewest levels that have every level within the tolerance at most 1 away.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    private static List<byte> GetCenters(byte level, int tolerance)
    {
        int first = Math.Max(level - tolerance, 0);
        int last = Math.Min(level + tolerance, 255);
        var centers = new List<byte>();
        for (int next = first; next <= last; next += 3)
        {
            centers.Add((byte)Math.Min(next + 1, Math.Max(last - 1, first)));
        }

        return centers;
    }
}
