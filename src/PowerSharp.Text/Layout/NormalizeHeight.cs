// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// The vertical transform of one glyph: its height above the baseline, in points and upwards, becomes <c>y * ScaleY + RisePt</c>.
/// </summary>
internal readonly record struct GlyphHeightTransform(float ScaleY, float RisePt)
{
    internal static GlyphHeightTransform None { get; } = new(1, 0);
}

/// <summary>Equal character height, <c>normalizeH</c> (FR-LYT-298). Advances do not change.</summary>
internal static class NormalizeHeight
{
    /// <summary>Gets the transform of a glyph of a run with equal character height.</summary>
    /// <param name="face">The face of the glyph.</param>
    /// <param name="glyphId">The glyph.</param>
    /// <param name="emSize">The size in points.</param>
    /// <param name="lineAscentPt">The ascent of the line, which PowerPoint fills.</param>
    /// <param name="rules">Whose rule applies.</param>
    internal static GlyphHeightTransform Get(FontFace face, ushort glyphId, float emSize, float lineAscentPt, TextLayoutRules rules = TextLayoutRules.PowerPoint)
    {
        ArgumentNullException.ThrowIfNull(face);
        RectangleF bounds = face.GetGlyphMetrics(glyphId).Bounds;
        float unit = emSize / face.UnitsPerEm;
        float low = Math.Min(bounds.Top, bounds.Bottom) * unit;
        float high = Math.Max(bounds.Top, bounds.Bottom) * unit;
        if (rules == TextLayoutRules.PowerPoint)
        {
            if (high <= low)
            {
                return GlyphHeightTransform.None;
            }

            float scale = lineAscentPt / (high - low);
            return new GlyphHeightTransform(scale, -low * scale);
        }

        float cap = face.Metrics.CapHeight * unit;
        return high > 0 && cap > 0 ? new GlyphHeightTransform(cap / high, 0) : GlyphHeightTransform.None;
    }
}
#pragma warning restore PSR003
