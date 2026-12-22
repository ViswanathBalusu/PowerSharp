// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Turns the runs of vertical text whose glyphs stand upright into vertical glyph runs (FR-SCN-132, spec 24 section 6.6.1). The frame of vertical
/// text is turned by 90 degrees and its lines run along x, so these runs are drawn in a space that is turned back.
/// </summary>
internal static class VerticalTextEmitter
{
    /// <summary>The matrix from the space of upright glyphs, whose y axis runs down the column, to the frame of the layout.</summary>
    internal static Matrix3x2 UprightToFrame => new(0, -1, 1, 0, 0, 0);

    /// <summary>Gets the run in the space of upright glyphs.</summary>
    internal static GlyphRun Create(PositionedGlyphRun positioned)
    {
        GlyphRun run = positioned.Run;
        int count = run.GlyphCount;
        double size = run.EmSize;
        double ascent = run.Face.Metrics.Ascender;
        var offsets = new PointF[count];
        for (int i = 0; i < count; i++)
        {
            // Layout gives the vertical origin of glyphs with vertical metrics and the baseline origin of those in cells. A vertical glyph run puts
            // the baseline origin half an advance to the left of its pen and the ascent of the face below it.
            uint glyph = run.GetGlyphId(i);
            PointF offset = run.Positions.GetOffset(i);
            double halfAdvance = size * run.Face.GetHorizontalAdvance(glyph) / 2;
            double originY = 0;
            if (positioned.HasVerticalMetrics && run.Face is FontFace face)
            {
                originY = size * face.GetGlyphMetrics((ushort)glyph, positioned.Coordinates, vertical: true).OriginY / face.UnitsPerEm;
                halfAdvance = 0;
            }

            offsets[i] = new PointF((float)(-offset.Y + halfAdvance), (float)(offset.X + originY - (size * ascent)));
        }

        return GlyphRun.Create(
            run.Face,
            run.EmSize,
            run.GlyphIds,
            GlyphPositions.Create(run.Positions.Advances, offsets),
            new PointF(-run.Origin.Y, run.Origin.X),
            GlyphOrientation.Vertical,
            run.BidiLevel,
            run.Language,
            run.SourceText,
            run.Clusters,
            new VerticalGlyphForm[count],
            run.SyntheticStyle);
    }
}
