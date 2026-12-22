// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene.Warp;

/// <summary>Draws the glyph runs of bent text invisibly over its outlines, so that exports stay searchable (FR-SCN-145).</summary>
internal static class InvisibleTextEmitter
{
    /// <summary>Draws each run stretched to the box around its bent outline. The space of the outlines is current.</summary>
    internal static void Emit(DisplayListBuilder builder, IReadOnlyList<Piece> pieces, TextElementMarkers? markers)
    {
        foreach (Piece piece in pieces)
        {
            if (piece.Run is not { } positioned)
            {
                continue;
            }

            RectangleF from = GlyphRunGeometry.GetOutline(positioned.Run).Bounds;
            RectangleF to = piece.Outline.Bounds;
            float x = GetScale(from.Width, to.Width);
            float y = GetScale(from.Height, to.Height);
            using BuilderScope scope = builder.Transform(new Matrix3x2(x, 0, 0, y, to.X - (from.X * x), to.Y - (from.Y * y)));
            if (markers is not { MarksRuns: true })
            {
                builder.DrawGlyphRun(builder.AddGlyphRun(positioned.Run));
                continue;
            }

            foreach ((PositionedGlyphRun part, int unit) in markers.Split(positioned))
            {
                using BuilderScope marker = builder.Element(markers.GetRun(part.ParagraphIndex, unit));
                builder.DrawGlyphRun(builder.AddGlyphRun(part.Run));
            }
        }
    }

    private static float GetScale(float from, float to)
    {
        return from > 0 && to > 0 ? to / from : 1;
    }
}
