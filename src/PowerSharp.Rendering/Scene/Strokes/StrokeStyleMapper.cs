// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;

namespace PowerSharp.Rendering.Scene;

/// <summary>Turns the resolved properties of a line into a stroke style (FR-SCN-099 to FR-SCN-101, RR-SCN-011).</summary>
internal static class StrokeStyleMapper
{
    /// <summary>The miter limit of a miter join that declares none (FR-FMT-095).</summary>
    private const float DefaultMiterLimit = 8;

    /// <summary>Gets the stroke style; a width of 0 stays 0 and is a hairline.</summary>
    internal static StrokeStyle Map(LineProperties line)
    {
        float width = line.Width is { } declared ? Math.Max(declared.ToPagePoints(), 0) : 0;
        LineCap cap = line.Cap ?? LineCap.Flat;

        // PowerPoint strokes an inset line at twice the width and hides the outer half; its dashes are those of the wide line.
        float dashWidth = line.Alignment == PenAlignment.Inset ? 2 * width : width;
        return new StrokeStyle(
            width,
            cap switch
            {
                LineCap.Round => StrokeCap.Round,
                LineCap.Square => StrokeCap.Square,
                _ => StrokeCap.Flat,
            },
            line.Join switch
            {
                MiterJoin => StrokeJoin.Miter,
                BevelJoin => StrokeJoin.Bevel,
                _ => StrokeJoin.Round,
            },
            line.Join is MiterJoin { Limit: { } limit } ? Math.Max((float)limit.ToFraction(), 1) : DefaultMiterLimit,
            DashPatterns.Get(line.Dash ?? LineDash.Solid, dashWidth, cap),
            capsOnDashes: cap != LineCap.Square);
    }

    /// <summary>Copies a style with another width; the dashes keep their lengths.</summary>
    internal static StrokeStyle WithWidth(StrokeStyle style, float width)
    {
        return new StrokeStyle(width, style.Cap, style.Join, style.MiterLimit, style.DashArray, style.DashOffset, style.CapsOnDashes);
    }
}
