// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Measures text from its layout (FR-SCN-451, spec 24 section 6.18).</summary>
internal static class TextMetricsBuilder
{
    // Lines that end where their place does must not count because of rounding.
    private const float Tolerance = 0.01f;

    /// <summary>Gets the place of the text in the frame of a layout: its origin is the corner of the text area, and its lines run along x.</summary>
    /// <param name="rectangle">The size of the text rectangle.</param>
    /// <param name="box">The settings with the insets and the direction.</param>
    internal static RectangleF GetAvailable(SizeF rectangle, TextBoxSettings box)
    {
        // Upright text of a shape that is turned closer to a quarter than to a half has the sides of its rectangle exchanged.
        double turn = Math.Abs(Math.IEEERemainder(box.ShapeRotationDegrees, 180));
        SizeF size = box.Upright && turn >= 45 ? new SizeF(rectangle.Height, rectangle.Width) : rectangle;
        float width = Math.Max(0, size.Width - box.InsetLeftPt - box.InsetRightPt);
        float height = Math.Max(0, size.Height - box.InsetTopPt - box.InsetBottomPt);
        return box.VerticalType == LayoutVerticalType.Horizontal ? new RectangleF(0, 0, width, height) : new RectangleF(0, 0, height, width);
    }

    /// <summary>Measures a text.</summary>
    internal static TextMetrics Create(SceneText text)
    {
        TextLayout layout = text.Layout;
        RectangleF available = text.Available;
        RectangleF? content = null;
        int outside = layout.Overflow.HiddenLineCount;
        for (int i = 0; i < layout.Lines.Count; i++)
        {
            if (text.Lines?.Contains(i) == false)
            {
                continue;
            }

            LayoutLine line = layout.Lines[i];
            content = content is { } before ? VisualBounds.Unite(before, line.Bounds) : line.Bounds;
            if (line.Bounds.Bottom > available.Bottom + Tolerance || line.Bounds.Top < available.Top - Tolerance)
            {
                outside++;
            }
        }

        float scale = layout.Autofit?.FontScale ?? 1;
        float smallest = float.PositiveInfinity;
        foreach (PositionedGlyphRun run in layout.GlyphRuns)
        {
            if (text.Lines?.Contains(run.LineIndex) == false)
            {
                continue;
            }

            // Autofit rounds the sizes, which the glyphs of a run without a baseline shift or small capitals show.
            LayoutRunStyle style = run.Style;
            smallest = Math.Min(smallest, style.BaselineShift == 0 && style.Caps != LayoutCaps.Small ? run.Run.EmSize : style.SizePt * scale);
        }

        RectangleF box = content ?? new RectangleF(available.X, available.Y, 0, 0);
        float excess = Math.Max(layout.Overflow.ExcessHeightPt, box.Height - available.Height);
        return new TextMetrics(
            ToPage(box, text),
            ToPage(available, text),
            excess > Tolerance ? excess : 0,
            outside,
            (text.Lines?.Count ?? layout.Lines.Count) + layout.Overflow.HiddenLineCount,
            float.IsFinite(smallest) ? smallest : 0,
            scale);
    }

    private static RectangleF ToPage(RectangleF box, SceneText text)
    {
        return AffineCameraProjector.Project(box, text.Projection is { } view ? text.Transform * view : text.Transform);
    }
}
