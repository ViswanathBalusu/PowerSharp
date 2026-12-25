// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws one path with the compound type and the alignment of a line (FR-SCN-102, FR-SCN-103), for shapes and for the outlines of text.</summary>
internal static class StrokeEmitter
{
    /// <summary>Tells whether a line needs more than one stroke centered on the path.</summary>
    internal static bool IsPlain(LineProperties line, StrokeStyle style)
    {
        return style.IsHairline || ((line.Compound ?? CompoundLine.Single) == CompoundLine.Single && line.Alignment != PenAlignment.Inset);
    }

    /// <summary>Draws the line.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="path">The path.</param>
    /// <param name="style">The stroke style of <paramref name="line"/>.</param>
    /// <param name="line">The line.</param>
    /// <param name="paint">Its paint.</param>
    /// <param name="fillRule">What is inside of the path, for an inset line.</param>
    internal static void Draw(DisplayListBuilder builder, Path path, StrokeStyle style, LineProperties line, PaintId paint, FillRule fillRule)
    {
        style = StartDashes(path, style, line);
        if (IsPlain(line, style))
        {
            builder.StrokePath(builder.AddPath(path), builder.AddStroke(style), paint);
            return;
        }

        CompoundLine compound = line.Compound ?? CompoundLine.Single;
        bool isInset = line.Alignment == PenAlignment.Inset;
        if (compound == CompoundLine.Single && InsetStrokeEmitter.CanClip(path))
        {
            InsetStrokeEmitter.Emit(builder, path, style, paint, fillRule);
            return;
        }

        // PowerPoint also moves the line of an open path to the right of its direction, by half the width.
        foreach (Path band in CompoundLineExpander.Expand(path, style, compound, isInset ? -style.Width / 2 : 0))
        {
            if (!band.IsEmpty)
            {
                builder.FillPath(builder.AddPath(band), paint, FillRule.NonZero);
            }
        }
    }

    /// <summary>
    /// Moves the dashes of a closed outline that have round caps: as measured in PowerPoint, the first one starts a width behind the start of the outline,
    /// where that of an open line starts at the end of the line.
    /// </summary>
    private static StrokeStyle StartDashes(Path path, StrokeStyle style, LineProperties line)
    {
        if (style.Cap != StrokeCap.Round || style.DashArray.IsEmpty || !InsetStrokeEmitter.CanClip(path))
        {
            return style;
        }

        float period = 0;
        foreach (float length in style.DashArray)
        {
            period += length;
        }

        float start = line.Alignment == PenAlignment.Inset ? 2 * style.Width : style.Width;
        return new StrokeStyle(style.Width, style.Cap, style.Join, style.MiterLimit, style.DashArray, period - (start % period), style.CapsOnDashes);
    }
}
