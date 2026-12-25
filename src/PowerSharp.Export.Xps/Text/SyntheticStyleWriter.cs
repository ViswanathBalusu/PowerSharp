// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Export.Xps.Text;

/// <summary>Synthetic oblique and bold (spec 28 FR-XPS-065, FR-XPS-066).</summary>
internal static class SyntheticStyleWriter
{
    /// <summary>Gets the <c>RenderTransform</c> of an oblique row: a skew about the baseline, in the direction of the display list's own transform.</summary>
    public static string? Oblique(GlyphRun run)
    {
        if (!run.SyntheticStyle.IsOblique)
        {
            return null;
        }

        Matrix3x2 skew = SyntheticStyle.ObliqueTransform(run.Origin, run.SyntheticStyle.ObliqueAngle);
        return XpsNumberFormat.Matrix(skew.M11, skew.M12, skew.M21, skew.M22, skew.M31, skew.M32);
    }

    /// <summary>Strokes the outlines of a bold run in its fill, unless the consumer's own simulation was asked for.</summary>
    public static void WriteBold(XpsPageEmitter emitter, GlyphRun run, Paint fill, XpsSyntheticBold mode)
    {
        SyntheticStyle style = run.SyntheticStyle;
        if (!style.IsBold || mode != XpsSyntheticBold.GlyphsWithOutlineStroke)
        {
            return;
        }

        emitter.StrokeShape(
            GlyphRunGeometry.GetOutline(run, new SyntheticStyle(0f, style.ObliqueAngle)),
            new StrokeStyle(style.BoldWidth * run.EmSize, join: StrokeJoin.Round),
            fill);
    }
}
