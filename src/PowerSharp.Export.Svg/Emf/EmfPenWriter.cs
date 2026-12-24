// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>Writes strokes with pens (spec 29 FR-SVG-120, SR-SVG-042, SR-SVG-046).</summary>
/// <remarks>
/// A stroke that a pen draws differently is filled as its outline: dashes with round or square ends, whose place in the dash EMF+ and GDI count differently and which GDI gives
/// to all dashes, dashes around closed figures, which PowerPoint was seen to begin in the other direction, figures without a length, which pens leave out, and, for GDI, dashes with an offset or more entries than a pen has.
/// </remarks>
internal static class EmfPenWriter
{
    /// <summary>The most entries of a GDI dash pattern.</summary>
    public const int MaxStyleEntries = 16;

    /// <summary>Tells whether an EMF+ pen cannot draw a stroke.</summary>
    public static bool NeedsOutlinePlus(Path path, StrokeStyle style)
    {
        return !style.IsHairline && ((style.IsDashed && path.Verbs.Contains(PathVerb.Close)) || (style.Cap != StrokeCap.Flat && (style.IsDashed || HasPoint(path))));
    }

    /// <summary>Tells whether a GDI pen cannot draw a stroke.</summary>
    public static bool NeedsOutlineGdi(Path path, StrokeStyle style)
    {
        return NeedsOutlinePlus(path, style) || (!style.IsHairline && style.IsDashed && (style.DashOffset != 0f || style.DashArray.Length > MaxStyleEntries));
    }

    /// <summary>Makes the outline of a stroke, to be filled with the nonzero rule.</summary>
    /// <param name="canvas">The canvas.</param>
    /// <param name="path">The stroked path.</param>
    /// <param name="style">The stroke style.</param>
    /// <param name="sheet">The page.</param>
    /// <param name="isTooFine">Whether the stroke has more dashes than a file can hold, so that it has to be a picture.</param>
    /// <returns><see langword="null"/> for a hairline, for numbers that leave the range, and for a stroke that is too fine.</returns>
    public static Path? Outline(EmfCanvas canvas, Path path, StrokeStyle style, RectangleF sheet, out bool isTooFine)
    {
        RectangleF? visible = Affine.TryInvert(canvas.State.ToPage, out Matrix3x2 inverse) && Affine.TransformBounds(sheet, inverse) is { IsFinite: true } seen ? seen : null;
        return SvgStrokeWriter.TryCreateOutline(path, style, canvas.State.ToPage, visible, out Path outline, out isTooFine) ? outline : null;
    }

    /// <summary>Makes an EMF+ pen object ([MS-EMFPLUS] section 2.2.1.7).</summary>
    /// <param name="style">The stroke.</param>
    /// <param name="brush">The object of its brush.</param>
    /// <returns>The object.</returns>
    public static byte[] ToObject(StrokeStyle style, ReadOnlySpan<byte> brush)
    {
        const uint StartCap = 0x2;
        const uint EndCap = 0x4;
        const uint Join = 0x8;
        const uint MiterLimit = 0x10;
        const uint LineStyle = 0x20;
        const uint DashedLineCap = 0x40;
        const uint DashedLineOffset = 0x80;
        const uint DashedLine = 0x100;
        const int Custom = 5;
        var data = new EmfBuffer();
        data.U32(EmfPlusCommentWriter.Version);
        data.U32(0);
        data.U32(StartCap | EndCap | Join | MiterLimit | (style.IsDashed ? LineStyle | DashedLineCap | DashedLineOffset | DashedLine : 0));

        // The width is in world units, the points of the space.
        data.U32(0);
        data.F32(style.Width);
        int cap = style.Cap switch { StrokeCap.Square => 1, StrokeCap.Round => 2, _ => 0 };
        data.I32(cap);
        data.I32(cap);
        data.I32(style.Join switch { StrokeJoin.Bevel => 1, StrokeJoin.Round => 2, _ => 0 });
        data.F32(style.MiterLimit);
        if (style.IsDashed)
        {
            // Dashes are multiples of the width; those of a hairline count pixels, of which 4/3 are about a point on a screen.
            double unit = style.IsHairline ? 0.75 : style.Width;
            data.I32(Custom);
            data.I32(0);
            data.F32((float)(style.DashOffset / unit));
            data.U32((uint)style.DashArray.Length);
            foreach (float dash in style.DashArray)
            {
                data.F32((float)(dash / unit));
            }
        }

        data.Bytes(brush);
        return data.Written.ToArray();
    }

    /// <summary>Strokes a path in the EMF+ records.</summary>
    public static void StrokePlus(EmfCanvas canvas, ReadOnlySpan<byte> path, StrokeStyle style, ReadOnlySpan<byte> brush)
    {
        canvas.State.SetPixelOffset(EmfTextureBrushWriter.IsTexture(brush));
        ushort pen = canvas.Use(EmfPlusObjectType.Pen, ToObject(style, brush));
        ushort index = canvas.Use(EmfPlusObjectType.Path, path);
        canvas.Plus!.Write(EmfPlusRecordType.DrawPath, index, pen);
    }

    /// <summary>Strokes a path with an opaque color in the GDI records.</summary>
    public static void StrokeGdi(EmfCanvas canvas, Path path, StrokeStyle style, ColorF color)
    {
        canvas.State.SetMiterLimit(style.MiterLimit);
        if (!EmfPathWriter.Bracket(canvas, path))
        {
            return;
        }

        const uint Geometric = 0x10000;
        const uint UserStyle = 7;
        uint pen = style.IsDashed ? UserStyle : 0;
        if (!style.IsHairline)
        {
            pen |= Geometric
                | (style.Cap switch { StrokeCap.Square => 0x100u, StrokeCap.Round => 0u, _ => 0x200u })
                | (style.Join switch { StrokeJoin.Bevel => 0x1000u, StrokeJoin.Round => 0u, _ => 0x2000u });
        }

        // No pattern bitmap; then the logical pen ([MS-EMF] section 2.2.20) with a solid brush.
        var data = new EmfBuffer();
        for (int i = 0; i < 4; i++)
        {
            data.U32(0);
        }

        data.U32(pen);
        data.U32((uint)(style.IsHairline ? 1 : Math.Max(1, canvas.State.ToUnits(style.Width))));
        data.U32(0);
        data.U32(EmfColor.ToColorRef(color));
        data.U32(0);
        int entries = Math.Min(style.DashArray.Length, MaxStyleEntries);
        data.U32((uint)entries);
        for (int i = 0; i < entries; i++)
        {
            // Geometric pens count logical units, cosmetic pens pixels.
            data.U32((uint)Math.Max(1, style.IsHairline ? (int)Math.Clamp(Math.Round(style.DashArray[i] / 0.75), 1, 1 << 20) : canvas.State.ToUnits(style.DashArray[i])));
        }

        canvas.State.Select(EmfGdiObjectKind.Pen, EmfRecordType.ExtCreatePen, data.Written);
        _ = canvas.Records.Begin(EmfRecordType.StrokePath);
        canvas.Records.EmptyBounds();
        canvas.Records.End();
    }

    // Whether a figure is a point, which round and square ends make visible.
    private static bool HasPoint(Path path)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        bool drawn = false;
        bool moved = false;
        foreach (PathVerb verb in path.Verbs)
        {
            int count = verb switch { PathVerb.MoveTo or PathVerb.LineTo => 1, PathVerb.QuadTo => 2, PathVerb.CubicTo => 3, _ => 0 };
            if (verb == PathVerb.MoveTo)
            {
                if (drawn && !moved)
                {
                    return true;
                }

                drawn = moved = false;
            }
            else
            {
                drawn = true;
                for (int i = 0; i < count; i++)
                {
                    moved |= points[next + i] != points[next - 1];
                }
            }

            next += count;
        }

        return drawn && !moved;
    }
}
