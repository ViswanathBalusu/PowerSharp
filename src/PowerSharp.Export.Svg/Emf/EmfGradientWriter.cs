// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>
/// Makes EMF+ brushes of gradients (spec 29 FR-SVG-121 to FR-SVG-123, section 6.8). These brushes repeat outside of their rectangle, or paint nothing outside of their
/// boundary, so a gradient that continues with its last color gets a rectangle or a boundary that holds the whole painted area, with the stops moved.
/// </summary>
internal static class EmfGradientWriter
{
    // Edges are blended up to a pixel outside of the area; this much of the area is added on each side.
    private const double Margin = 0.02;

    // A gradient that is this much smaller than the area it fills has stops too close for single precision.
    private const double MaxExtent = 1e5;

    private const uint HasPath = 0x1;
    private const uint HasTransform = 0x2;
    private const uint HasColors = 0x4;
    private const uint HasFocus = 0x40;

    /// <summary>Makes the brush of a linear gradient ([MS-EMFPLUS] section 2.2.2.24).</summary>
    /// <param name="paint">The paint; its stops differ and its ends too.</param>
    /// <param name="area">The bounds of what is painted, in the space of the command.</param>
    /// <param name="opacity">Multiplies the alpha.</param>
    /// <returns>The object, or <see langword="null"/> when the numbers leave the range.</returns>
    public static byte[]? Linear(LinearGradientPaint paint, RectangleF area, float opacity)
    {
        double dx = (double)paint.End.X - paint.Start.X;
        double dy = (double)paint.End.Y - paint.Start.Y;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        if (!(length > 0) || !Affine.TryInvert(paint.Transform, out Matrix3x2 inverse))
        {
            return null;
        }

        double cos = dx / length;
        double sin = dy / length;
        IReadOnlyList<GradientStop> stops = SvgGradientWriter.ExpandStops(paint.Stops, paint.Space);
        double from = 0;
        double to = 1;
        if (paint.Extend == ExtendMode.Pad)
        {
            foreach (Vector2 corner in Corners(area))
            {
                var p = Vector2.Transform(corner, inverse);
                double t = (((p.X - (double)paint.Start.X) * cos) + ((p.Y - (double)paint.Start.Y) * sin)) / length;
                from = Math.Min(from, t);
                to = Math.Max(to, t);
            }

            double margin = (to - from) * Margin;
            from -= margin;
            to += margin;
            if (!(to - from < MaxExtent))
            {
                return null;
            }
        }

        const uint Tile = 0;
        const uint TileFlipX = 1;
        List<(float Position, uint Color)> colors = Remap(stops, from, to, opacity);
        var data = new EmfBuffer();
        data.U32(EmfPlusCommentWriter.Version);
        data.U32(4);
        data.U32(HasTransform | HasColors);
        data.U32(paint.Extend == ExtendMode.Reflect ? TileFlipX : Tile);
        data.F32((float)(from * length));
        data.F32(0f);
        data.F32((float)((to - from) * length));
        data.F32(1f);
        uint first = colors[0].Color;
        uint last = colors[^1].Color;
        data.U32(first);
        data.U32(last);

        // Two reserved fields; players need the colors in them again.
        data.U32(first);
        data.U32(last);
        data.Matrix(new Matrix3x2((float)cos, (float)sin, (float)-sin, (float)cos, paint.Start.X, paint.Start.Y) * paint.Transform);
        WriteColors(data, colors);
        return data.Written.ToArray();
    }

    /// <summary>
    /// Makes the brush of a radial gradient ([MS-EMFPLUS] section 2.2.2.29). The circles of equal color are images of each other about the focal point, so a larger one that holds
    /// the area is the boundary.
    /// </summary>
    /// <param name="paint">The paint; its stops differ.</param>
    /// <param name="area">The bounds of what is painted, in the space of the command.</param>
    /// <param name="opacity">Multiplies the alpha.</param>
    /// <returns>The object, or <see langword="null"/> for a gradient that repeats or starts at a circle, and for a focal point that is not inside the end circle.</returns>
    public static byte[]? Radial(RadialGradientPaint paint, RectangleF area, float opacity)
    {
        double dx = (double)paint.Center.X - paint.FocalCenter.X;
        double dy = (double)paint.Center.Y - paint.FocalCenter.Y;
        double inside = ((double)paint.Radius * paint.Radius) - (dx * dx) - (dy * dy);
        if (paint.Extend != ExtendMode.Pad || paint.FocalRadius != 0f || !(inside > 1e-4 * paint.Radius * paint.Radius) || !Affine.TryInvert(paint.Transform, out Matrix3x2 inverse))
        {
            return null;
        }

        double extent = 1;
        foreach (Vector2 corner in Corners(area))
        {
            // The t of the circle through a point: |p − t·d| = t·r with p from the focal point and d = center − focal point.
            var at = Vector2.Transform(corner, inverse);
            double px = at.X - (double)paint.FocalCenter.X;
            double py = at.Y - (double)paint.FocalCenter.Y;
            double b = (px * dx) + (py * dy);
            extent = Math.Max(extent, (Math.Sqrt((b * b) + (inside * ((px * px) + (py * py)))) - b) / inside);
        }

        extent *= 1 + Margin;
        if (!(extent < MaxExtent))
        {
            return null;
        }

        var center = new Vector2((float)(paint.FocalCenter.X + (dx * extent)), (float)(paint.FocalCenter.Y + (dy * extent)));
        var boundary = new PathBuilder();
        float radius = (float)(paint.Radius * extent);
        _ = boundary.MoveTo(center + new Vector2(radius, 0f)).ArcTo(center, new Vector2(radius), 0f, 0f, MathF.Tau).Close();
        return PathGradient(boundary.ToPath(), new Vector2(paint.FocalCenter.X, paint.FocalCenter.Y), Vector2.Zero, SvgGradientWriter.ExpandStops(paint.Stops, paint.Space), extent, opacity, paint.Transform);
    }

    /// <summary>
    /// Makes the brush of a rectangle gradient: a path gradient whose inner path is the focus rectangle ([MS-EMFPLUS] section 2.2.2.18). The rectangles of equal color are images of each other about one
    /// point, so a larger one that holds the area is the boundary.
    /// </summary>
    /// <param name="paint">The paint; its stops differ.</param>
    /// <param name="area">The bounds of what is painted, in the space of the command.</param>
    /// <param name="opacity">Multiplies the alpha.</param>
    /// <returns>The object, or <see langword="null"/> when the focus rectangle spans a side of the bounds, or the area reaches past a side that it touches.</returns>
    public static byte[]? Rectangle(RectGradientPaint paint, RectangleF area, float opacity)
    {
        if (!Affine.TryInvert(paint.Transform, out Matrix3x2 inverse))
        {
            return null;
        }

        RectangleF reach = Affine.TransformBounds(area, inverse);
        if (!Axis(paint.Focus.Left, paint.Focus.Right, paint.Bounds.Left, paint.Bounds.Right, reach.Left, reach.Right, out double centerX, out double scaleX, out double extentX)
            || !Axis(paint.Focus.Top, paint.Focus.Bottom, paint.Bounds.Top, paint.Bounds.Bottom, reach.Top, reach.Bottom, out double centerY, out double scaleY, out double extentY))
        {
            return null;
        }

        double extent = Math.Max(extentX, extentY) * (1 + Margin);
        if (!(extent < MaxExtent))
        {
            return null;
        }

        // The rectangle at t is scaled about the center by s + t·(1 − s), where s takes the bounds to the focus.
        double growX = scaleX + (extent * (1 - scaleX));
        double growY = scaleY + (extent * (1 - scaleY));
        float left = (float)(centerX + (growX * (paint.Bounds.Left - centerX)));
        float right = (float)(centerX + (growX * (paint.Bounds.Right - centerX)));
        float top = (float)(centerY + (growY * (paint.Bounds.Top - centerY)));
        float bottom = (float)(centerY + (growY * (paint.Bounds.Bottom - centerY)));
        var boundary = new PathBuilder().MoveTo(new Vector2(left, top)).LineTo(new Vector2(right, top)).LineTo(new Vector2(right, bottom)).LineTo(new Vector2(left, bottom)).Close().ToPath();
        var focus = new Vector2((float)(scaleX / growX), (float)(scaleY / growY));
        return PathGradient(boundary, new Vector2((float)centerX, (float)centerY), focus, SvgGradientWriter.ExpandStops(paint.Stops, paint.Space), extent, opacity, paint.Transform);
    }

    /// <summary>
    /// Moves stops from the range 0 to 1 of a gradient into a range that holds it: offset' = (offset − from) / (to − from), with the end colors at 0 and 1.
    /// </summary>
    /// <param name="stops">The stops in order.</param>
    /// <param name="from">The start of the range, at most 0.</param>
    /// <param name="to">The end of the range, at least 1.</param>
    /// <param name="opacity">Multiplies the alpha.</param>
    /// <returns>At least two positions with their colors; the first is 0 and the last is 1.</returns>
    public static List<(float Position, uint Color)> Remap(IReadOnlyList<GradientStop> stops, double from, double to, float opacity)
    {
        var result = new List<(float, uint)>(stops.Count + 2);
        foreach (GradientStop stop in stops)
        {
            float position = (float)Math.Clamp((stop.Offset - from) / (to - from), 0, 1);
            uint color = EmfColor.ToArgb(EmfColor.WithOpacity(stop.Color, opacity));
            if (result.Count == 0 && position > 0f)
            {
                result.Add((0f, color));
            }

            result.Add((position, color));
        }

        if (result[^1] is ( < 1f, uint end) || result.Count == 1)
        {
            result.Add((1f, result[^1].Item2));
        }

        return result;
    }

    private static byte[] PathGradient(Path boundary, Vector2 center, Vector2 focus, IReadOnlyList<GradientStop> stops, double extent, float opacity, Matrix3x2 transform)
    {
        const uint Clamp = 4;
        List<(float Position, uint Color)> colors = Remap(stops, 0, extent, opacity);

        // The positions count from the boundary to the center.
        colors.Reverse();
        for (int i = 0; i < colors.Count; i++)
        {
            colors[i] = (1f - colors[i].Position, colors[i].Color);
        }

        bool hasFocus = focus.X > 0f || focus.Y > 0f;
        var data = new EmfBuffer();
        data.U32(EmfPlusCommentWriter.Version);
        data.U32(3);
        data.U32(HasPath | HasTransform | HasColors | (hasFocus ? HasFocus : 0));
        data.U32(Clamp);
        data.U32(colors[^1].Color);
        data.Point(center);
        data.U32(1);
        data.U32(colors[0].Color);
        byte[] path = EmfPathWriter.ToObject(boundary)!;
        data.I32(path.Length);
        data.Bytes(path);
        data.Matrix(transform);
        WriteColors(data, colors);
        if (hasFocus)
        {
            data.U32(2);
            data.F32(Math.Clamp(focus.X, 1e-5f, 1f - 1e-5f));
            data.F32(Math.Clamp(focus.Y, 1e-5f, 1f - 1e-5f));
        }

        return data.Written.ToArray();
    }

    // One direction of a rectangle gradient: the point that scaling the bounds to the focus leaves in place, the scale, and the t at which the area ends.
    private static bool Axis(double focusFrom, double focusTo, double from, double to, double areaFrom, double areaTo, out double center, out double scale, out double extent)
    {
        focusFrom = Math.Clamp(focusFrom, from, to);
        focusTo = Math.Clamp(focusTo, from, to);
        double size = to - from;
        scale = size > 0 ? (focusTo - focusFrom) / size : 1;
        center = 0;
        extent = 1;
        if (!(scale < 1 - 1e-4))
        {
            return false;
        }

        center = (focusFrom - (scale * from)) / (1 - scale);
        double tolerance = 1e-4 * Math.Max(1, size);
        double before = focusFrom - from;
        double after = to - focusTo;
        if ((before <= tolerance && areaFrom < from - tolerance) || (after <= tolerance && areaTo > to + tolerance))
        {
            return false;
        }

        extent = Math.Max(extent, before > tolerance ? (focusFrom - areaFrom) / before : 1);
        extent = Math.Max(extent, after > tolerance ? (areaTo - focusTo) / after : 1);
        return true;
    }

    private static void WriteColors(EmfBuffer data, List<(float Position, uint Color)> colors)
    {
        data.U32((uint)colors.Count);
        foreach ((float position, _) in colors)
        {
            data.F32(position);
        }

        foreach ((_, uint color) in colors)
        {
            data.U32(color);
        }
    }

    private static Vector2[] Corners(RectangleF area)
    {
        return [new(area.Left, area.Top), new(area.Right, area.Top), new(area.Right, area.Bottom), new(area.Left, area.Bottom)];
    }
}
