// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles.EmfPlus;

/// <summary>
/// Strokes paths with EMF+ pens (FR-IMG-455). Round, square and flat ends are those of the stroke; every other end is a figure that is filled at the
/// end of the line.
/// </summary>
/// <remarks>
/// [MS-EMFPLUS] section 2.1.1.18 names the anchor caps without their sizes. These were measured with GDI+: the square has a diagonal of two pen
/// widths, the circle and the diamond are two pen widths across, and the arrow is as wide and has sides of the same length.
/// </remarks>
internal sealed class EmfPlusStrokes
{
    private const float ShortestDash = 1f / 256f;

    // A pen of one pixel has a width that grows with the picture; only thinner ones are hairlines. The number leaves room for rounding.
    private const float SmallestWidth = 0.999f;

    private readonly MetafileCanvas _canvas;
    private readonly EmfPlusPaints _paints;

    internal EmfPlusStrokes(MetafileCanvas canvas, EmfPlusPaints paints)
    {
        _canvas = canvas;
        _paints = paints;
    }

    /// <summary>Strokes a path.</summary>
    /// <param name="world">The path in world units.</param>
    /// <param name="pen">The pen.</param>
    /// <param name="toDevice">The matrix from world units to device pixels.</param>
    /// <param name="unitScale">The size of the unit of the pen in device pixels, or 0 for world units.</param>
    /// <param name="origin">The rendering origin.</param>
    internal void Stroke(Path world, EmfPlusPen pen, in Matrix3x2 toDevice, float unitScale, Vector2 origin)
    {
        Path device = PathTransform.Transform(world, toDevice);
        if (device.IsEmpty || _paints.CreatePaint(pen.Brush, toDevice, origin) is not { } paint)
        {
            return;
        }

        Matrix3x2 linear = unitScale > 0 ? Matrix3x2.CreateScale(unitScale) : new Matrix3x2(toDevice.M11, toDevice.M12, toDevice.M21, toDevice.M22, 0, 0);
        linear = pen.Transform with { M31 = 0, M32 = 0 } * linear;
        float scale = GdiPen.MeanScale(linear);
        float width = pen.Width * scale;
        if (!(width >= SmallestWidth) || !Matrix3x2.Invert(linear, out Matrix3x2 inverse) || !MappingTransform.IsFinite(inverse))
        {
            _canvas.Stroke(device, new StrokeStyle(0f, StrokeCap.Flat, StrokeJoin.Miter, 10f, DashArray(pen, _canvas.PixelLength, 0f), Finite(pen.DashOffset * _canvas.PixelLength)), paint);
            return;
        }

        // In the space of the pen it is a circle, so ends and dashes have their sizes there.
        Path local = PathTransform.Transform(device, inverse);
        int start = pen.CustomStart is not null ? -1 : pen.StartCap;
        int end = pen.CustomEnd is not null ? -1 : pen.EndCap;
        var ends = new PathBuilder();
        var lines = new PathBuilder();
        StrokeCap cap = pen.Dashes.Length > 0 ? ToCap(pen.DashCap) : start == end && start is 0 or 1 or 2 ? ToCap(start) : StrokeCap.Flat;
        if (ToCapNumber(cap) != start || ToCapNumber(cap) != end)
        {
            local = AddEnds(local, pen, ToCapNumber(cap), ends, lines);
        }

        float capLength = cap == StrokeCap.Flat ? 0f : pen.Width;
        var style = new StrokeStyle(
            pen.Width, cap, pen.Join switch { 1 => StrokeJoin.Bevel, 2 => StrokeJoin.Round, _ => StrokeJoin.Miter }, Math.Max(1f, pen.MiterLimit),
            DashArray(pen, pen.Width, capLength), Finite(pen.DashOffset * pen.Width));
        DisplayListBuilder builder = _canvas.Builder;
        int depth = builder.ScopeDepth;
        if (pen.IsInset && IsClosed(world))
        {
            // The part of a line of twice the width that is inside the figure.
            builder.PushClip(builder.AddPath(device), FillRule.NonZero);
            style = new StrokeStyle(pen.Width * 2f, cap, style.Join, style.MiterLimit, style.DashArray, style.DashOffset);
        }

        if (pen.Compound.Length > 0)
        {
            StrokeCompound(local, pen, style, linear, paint);
        }
        else
        {
            _canvas.Stroke(PathTransform.Transform(local, linear), style, paint, linear);
        }

        builder.CloseScopesTo(depth);
        _canvas.Fill(PathTransform.Transform(ends.ToPath(), linear), FillRule.NonZero, paint);
        _canvas.Stroke(PathTransform.Transform(lines.ToPath(), linear), new StrokeStyle(pen.Width), paint, linear);
    }

    private static float Finite(float value)
    {
        return float.IsFinite(value) ? value : 0f;
    }

    private static StrokeCap ToCap(int cap)
    {
        return cap switch { 1 => StrokeCap.Square, 2 => StrokeCap.Round, _ => StrokeCap.Flat };
    }

    private static int ToCapNumber(StrokeCap cap)
    {
        return cap switch { StrokeCap.Square => 1, StrokeCap.Round => 2, _ => 0 };
    }

    // The ends of a dash are inside its length.
    private static float[] DashArray(EmfPlusPen pen, float width, float caps)
    {
        float total = 0f;
        foreach (float dash in pen.Dashes)
        {
            total += dash;
            if (!(dash >= 0f))
            {
                return [];
            }
        }

        if (pen.Dashes.Length == 0 || !(total * width > 0f) || !float.IsFinite(total * width))
        {
            return [];
        }

        float[] result = new float[pen.Dashes.Length % 2 == 0 ? pen.Dashes.Length : pen.Dashes.Length * 2];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = Math.Max((pen.Dashes[i % pen.Dashes.Length] * width) + ((i & 1) == 0 ? -caps : caps), total * width * ShortestDash);
        }

        return result;
    }

    // Lines beside each other: what a wide line covers without what narrower lines cover.
    private void StrokeCompound(Path local, EmfPlusPen pen, StrokeStyle style, in Matrix3x2 linear, Paint paint)
    {
        float[] c = pen.Compound;
        ClipRegion? region = ClipRegion.Empty;
        for (int i = 0; i * 2 < c.Length && region is not null; i++)
        {
            float mirrored = 1f - c[c.Length - 1 - i];
            float width = (1f - (2f * c[i])) * style.Width;
            if (Math.Abs(c[i] - mirrored) > 0.01f)
            {
                region = null;
            }
            else if (width > 0f)
            {
                var part = new StrokeStyle(width, style.Cap, style.Join, style.MiterLimit, style.DashArray, style.DashOffset);
                var line = ClipRegion.FromPath(Stroker.Stroke(local, part, linear, PathBracket.FlatteningTolerance), FillRule.NonZero);
                region = ClipRegion.Combine(region, line, i % 2 == 0 ? RegionOperation.Or : RegionOperation.Exclude);
            }
        }

        if (region is null)
        {
            _canvas.Session.Approximated("compound line that is not symmetrical");
            _canvas.Stroke(PathTransform.Transform(local, linear), style, paint, linear);
            return;
        }

        int depth = _canvas.Builder.ScopeDepth;
        region.Open(_canvas.Builder);
        _canvas.Fill(ClipRegion.BuildPath([ClipRegion.Universe]), FillRule.NonZero, paint);
        _canvas.Builder.CloseScopesTo(depth);
    }

    private static bool IsClosed(Path path)
    {
        return path.Verbs[^1] == PathVerb.Close;
    }

    // Adds the figures of both ends of every open figure and shortens the lines that an arrow covers.
    private static Path AddEnds(Path path, EmfPlusPen pen, int drawn, PathBuilder ends, PathBuilder lines)
    {
        Vector2[] points = path.Points.ToArray();
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        int first = 0;
        int at = 0;
        for (int i = 0; i <= verbs.Length; i++)
        {
            if ((i == verbs.Length || verbs[i] == PathVerb.MoveTo) && at - first >= 2 && verbs[i - 1] != PathVerb.Close)
            {
                Span<Vector2> figure = points.AsSpan(first, at - first);
                float startInset = AddEnd(figure[0], figure[0] - Next(figure, false), pen.StartCap, pen.CustomStart, pen.Width, drawn, ends, lines, out Vector2 startDirection);
                float endInset = AddEnd(figure[^1], figure[^1] - Next(figure, true), pen.EndCap, pen.CustomEnd, pen.Width, drawn, ends, lines, out Vector2 endDirection);
                figure[0] -= startDirection * startInset;
                figure[^1] -= endDirection * endInset;
            }

            if (i == verbs.Length)
            {
                break;
            }

            first = verbs[i] == PathVerb.MoveTo ? at : first;
            at += verbs[i] switch { PathVerb.MoveTo or PathVerb.LineTo => 1, PathVerb.QuadTo => 2, PathVerb.CubicTo => 3, _ => 0 };
        }

        var builder = new PathBuilder();
        at = 0;
        foreach (PathVerb verb in verbs)
        {
            _ = verb switch
            {
                PathVerb.MoveTo => builder.MoveTo(points[at]),
                PathVerb.LineTo => builder.LineTo(points[at]),
                PathVerb.QuadTo => builder.QuadTo(points[at], points[at + 1]),
                PathVerb.CubicTo => builder.CubicTo(points[at], points[at + 1], points[at + 2]),
                _ => builder.Close(),
            };
            at += verb switch { PathVerb.MoveTo or PathVerb.LineTo => 1, PathVerb.QuadTo => 2, PathVerb.CubicTo => 3, _ => 0 };
        }

        return builder.ToPath();
    }

    // The nearest point that differs from the end, which gives the direction there.
    private static Vector2 Next(ReadOnlySpan<Vector2> figure, bool fromEnd)
    {
        Vector2 end = fromEnd ? figure[^1] : figure[0];
        for (int i = 1; i < figure.Length; i++)
        {
            Vector2 other = fromEnd ? figure[^(i + 1)] : figure[i];
            if (other != end)
            {
                return other;
            }
        }

        return end - Vector2.UnitX;
    }

    private static float AddEnd(
        Vector2 end, Vector2 outward, int cap, EmfPlusCap? custom, float width, int drawn, PathBuilder ends, PathBuilder lines, out Vector2 direction)
    {
        direction = Vector2.Normalize(outward);
        if (!float.IsFinite(direction.X) || !float.IsFinite(direction.Y))
        {
            direction = Vector2.UnitX;
        }

        // One unit is the width of the pen, y points outwards.
        var place = new Matrix3x2(direction.Y * width, -direction.X * width, direction.X * width, direction.Y * width, end.X, end.Y);
        if (custom is not null)
        {
            Matrix3x2 scaled = Matrix3x2.CreateScale(custom.LineWidth > 0 ? custom.LineWidth : 1f) * place;
            if (custom.Fill is { IsEmpty: false } fill)
            {
                PathBracket.Append(ends, PathTransform.Transform(fill, scaled));
            }

            if (custom.Line is { IsEmpty: false } line)
            {
                PathBracket.Append(lines, PathTransform.Transform(line, scaled));
            }

            return Math.Clamp(custom.Inset, 0f, 100f) * width;
        }

        const float Root = 1.41421356f;

        // Ends that are as wide as the line reach into it, so that no seam shows.
        const float Overlap = 0.125f;
        if (cap == drawn)
        {
            return 0f;
        }

        var figure = new PathBuilder();
        switch (cap)
        {
            case 1:
                AddPolygon(figure, [new(-0.5f, -Overlap), new(-0.5f, 0.5f), new(0.5f, 0.5f), new(0.5f, -Overlap)]);
                break;
            case 2:
                AddCircle(figure, 0.5f);
                break;
            case 3:
                AddPolygon(figure, [new(-0.5f, -Overlap), new(-0.5f, 0), new(0, 0.5f), new(0.5f, 0), new(0.5f, -Overlap)]);
                break;
            case 0x11:
                AddPolygon(figure, [new(-Root / 2, -Root / 2), new(-Root / 2, Root / 2), new(Root / 2, Root / 2), new(Root / 2, -Root / 2)]);
                break;
            case 0x12:
                AddCircle(figure, 1f);
                break;
            case 0x13:
                AddPolygon(figure, [new(-1, 0), new(0, 1), new(1, 0), new(0, -1)]);
                break;
            case 0x14:
                const float Height = 1.7320508f;
                AddPolygon(figure, [new(-1, -Height), Vector2.Zero, new(1, -Height)]);
                PathBracket.Append(ends, PathTransform.Transform(figure.ToPath(), place));
                return Height / 2f * width;
            default:
                return 0f;
        }

        PathBracket.Append(ends, PathTransform.Transform(figure.ToPath(), place));
        return 0f;
    }

    private static void AddPolygon(PathBuilder builder, ReadOnlySpan<Vector2> points)
    {
        Emf.EmfDrawing.AddLines(builder, points, true);
    }

    private static void AddCircle(PathBuilder builder, float radius)
    {
        // The other way round than the polygons would leave holes where figures overlap.
        _ = builder.MoveTo(new Vector2(radius, 0)).ArcTo(Vector2.Zero, new Vector2(radius), 0f, 0f, -MathF.Tau).Close();
    }
}
