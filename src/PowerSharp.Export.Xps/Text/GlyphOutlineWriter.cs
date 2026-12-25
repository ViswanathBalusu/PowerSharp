// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Text;

/// <summary>
/// Draws glyphs as outline paths: stroked and restricted runs, and glyph 0 (spec 28 FR-XPS-067, FR-XPS-071, FR-XPS-075). Glyph clips are the emitter's
/// (FR-XPS-076). Color glyphs (FR-XPS-074) are paths and images of the display list already, with an unpainted run over them that becomes transparent text.
/// </summary>
internal static class GlyphOutlineWriter
{
    public static bool HasMissing(IndexedGlyph[] glyphs, TextCluster cluster)
    {
        for (int g = 0; g < cluster.GlyphCount; g++)
        {
            if (glyphs[cluster.FirstGlyph + g].GlyphId is 0 or > ushort.MaxValue)
            {
                return true;
            }
        }

        return false;
    }

    public static void WriteRun(XpsPageEmitter emitter, GlyphRun run, Paint? fill, StrokeStyle? stroke, Paint? strokePaint)
    {
        Path outline = GlyphRunGeometry.GetOutline(run);
        if (fill is not null)
        {
            emitter.FillShape(outline, FillRule.NonZero, fill);
        }

        if (stroke is not null && strokePaint is not null)
        {
            emitter.StrokeShape(outline, stroke, strokePaint);
        }
    }

    public static void WriteGlyph(XpsPageEmitter emitter, GlyphRun run, IndexedGlyph glyph, Paint fill, XpsSyntheticBold bold)
    {
        Path outline = run.Face.GetOutline(glyph.GlyphId);
        if (outline.IsEmpty)
        {
            return;
        }

        // With the other mode the outlines of the whole run are stroked afterwards (FR-XPS-066); the simulation of the consumer reaches Glyphs elements only.
        if (run.SyntheticStyle.IsBold && bold == XpsSyntheticBold.StyleSimulation)
        {
            outline = SyntheticStyle.EmboldenOutline(outline, run.SyntheticStyle.BoldWidth);
        }

        var transforms = new Matrix3x2[run.GlyphCount];
        GlyphRunGeometry.CopyGlyphTransforms(run, run.SyntheticStyle, transforms);
        emitter.FillTransformed(outline, transforms[glyph.Visual], fill);
    }
}
