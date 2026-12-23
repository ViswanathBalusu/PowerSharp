// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Makes the paints of path gradients (FR-SCN-094, FR-SCN-095, spec 24 section 6.4).</summary>
internal static class PathGradientMapper
{
    // A focus on the end circle leaves half of the plane without a color and makes the equation of the circles degenerate, so that rounding
    // decides what is drawn. The end circle is therefore a little larger than the distance to the focus.
    private const float Margin = 1 + (1f / 4096);

    /// <summary>Gets the paint of a path gradient.</summary>
    /// <param name="fill">The gradient.</param>
    /// <param name="shading">Its shading.</param>
    /// <param name="stops">Its stops.</param>
    /// <param name="rotation">Where the fill lies, with the outline that a gradient of the kind "shape" follows; without one it is the box.</param>
    /// <param name="form">What a gradient of the kind "shape" looks like.</param>
    /// <param name="addPath">Adds the outline to the display list; only a gradient that follows it calls this.</param>
    internal static Paint Map(GradientFill fill, PathShading shading, GradientStops stops, in FillRotation rotation, ShapeGradientForm form, Func<Path, PathId> addPath)
    {
        bool turns = fill.RotateWithShape ?? true;
        PaintFrame frame = rotation.GetFrame(turns);
        bool isShape = shading.Kind is not (PathShadeKind.Circle or PathShadeKind.Rectangle);
        if (isShape && form != ShapeGradientForm.Circle)
        {
            // This kind does not use the tile rectangle.
            return MapShape(shading, stops, rotation, frame, turns, form, addPath);
        }

        RectangleF box = isShape ? frame.Box : GradientBox.Tile(frame.Box, fill.TileRect);
        return shading.Kind == PathShadeKind.Rectangle
            ? Rectangle(box, frame, shading, stops, frame.Transform)
            : Circle(box, frame, shading, stops, frame.Transform);
    }

    /// <summary>Gets the rectangular bands that end at a box.</summary>
    /// <param name="box">The box where the last stop lies.</param>
    /// <param name="frame">The fill box, which the focus belongs to.</param>
    /// <param name="shading">The shading.</param>
    /// <param name="stops">The stops.</param>
    /// <param name="transform">The matrix from the space of the frame to the space of the command.</param>
    internal static RectGradientPaint Rectangle(RectangleF box, in PaintFrame frame, PathShading shading, GradientStops stops, Matrix3x2 transform)
    {
        return new RectGradientPaint(GradientBox.Focus(frame.Box, shading.FocusRect), box, stops, transform: transform);
    }

    /// <summary>Gets the circles that run from the focus point to the circle around a box; their centers move from the focus to the center of the box.</summary>
    /// <param name="box">The box.</param>
    /// <param name="frame">The fill box, which the focus belongs to.</param>
    /// <param name="shading">The shading.</param>
    /// <param name="stops">The stops.</param>
    /// <param name="transform">The matrix from the space of the frame to the space of the command.</param>
    internal static RadialGradientPaint Circle(RectangleF box, in PaintFrame frame, PathShading shading, GradientStops stops, Matrix3x2 transform)
    {
        PointF focus = GradientBox.FocusPoint(frame.Box, shading.FocusRect);
        (PointF center, float radius) = GetCircle(box);
        float distance = Vector2.Distance(new(focus.X, focus.Y), new(center.X, center.Y));
        return new RadialGradientPaint(focus, 0, center, Math.Max(radius, distance * Margin), stops, transform: transform);
    }

    /// <summary>Gets the circle around a box.</summary>
    internal static (PointF Center, float Radius) GetCircle(RectangleF box)
    {
        return (new PointF(box.X + (box.Width / 2), box.Y + (box.Height / 2)), MathF.Sqrt((box.Width * box.Width) + (box.Height * box.Height)) / 2);
    }

    // The bands of a rectangle and of an ellipse have paints of their own, which every backend draws without pixels.
    private static Paint MapShape(PathShading shading, GradientStops stops, in FillRotation rotation, in PaintFrame frame, bool turns, ShapeGradientForm form, Func<Path, PathId> addPath)
    {
        Path outline = rotation.Outline ?? ShapeOutline.OfBox(rotation.Size).Boundary;
        Path placed = turns ? outline : PathTransform.Transform(outline, rotation.BoxToPage);
        RectangleF focus = GradientBox.Focus(frame.Box, shading.FocusRect);
        bool isUpright = turns || rotation.BoxToPage is { M12: 0, M21: 0 } or { M11: 0, M22: 0 };
        if ((form == ShapeGradientForm.Rectangle && isUpright) || IsUprightRectangle(placed))
        {
            return Rectangle(frame.Box, frame, shading, stops, frame.Transform);
        }

        if (form == ShapeGradientForm.Ellipse && isUpright && MapEllipse(frame, focus, stops) is { } ellipse)
        {
            return ellipse;
        }

        // Without a transform of its own the frame lies in the space of the command, where the outline is drawn.
        return new ShapeGradientPaint(addPath(placed), focus, stops, transform: frame.Transform);
    }

    // A circle that is stretched to the box; the focus is a smaller copy of it, which must keep its proportions.
    private static RadialGradientPaint? MapEllipse(in PaintFrame frame, RectangleF focus, GradientStops stops)
    {
        const float Tolerance = 1e-3f;
        RectangleF box = frame.Box;
        if (!(box.Width > 0 && box.Height > 0) || Math.Abs((focus.Width / box.Width) - (focus.Height / box.Height)) > Tolerance)
        {
            return null;
        }

        var center = new Vector2(((focus.X + (focus.Width / 2) - box.X) / box.Width * 2) - 1, ((focus.Y + (focus.Height / 2) - box.Y) / box.Height * 2) - 1);
        float inner = focus.Width / box.Width;
        if (center.Length() + inner >= 1)
        {
            return null;
        }

        var stretch = new Matrix3x2(box.Width / 2, 0, 0, box.Height / 2, box.X + (box.Width / 2), box.Y + (box.Height / 2));
        return new RadialGradientPaint(new PointF(center.X, center.Y), inner, new PointF(0, 0), 1, stops, transform: stretch * frame.Transform);
    }

    private static bool IsUprightRectangle(Path path)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        if (path.SubpathCount != 1 || points.Length is < 4 or > 5 || path.Verbs.ContainsAny(PathVerb.QuadTo, PathVerb.CubicTo) || (points.Length == 5 && points[4] != points[0]))
        {
            return false;
        }

        RectangleF box = path.Bounds;
        float tolerance = Math.Max(box.Width, box.Height) * 1e-5f;
        for (int i = 0; i < 4; i++)
        {
            Vector2 side = points[(i + 1) % 4] - points[i];
            Vector2 next = points[(i + 2) % 4] - points[(i + 1) % 4];
            bool isHorizontal = Math.Abs(side.Y) <= tolerance;
            if ((!isHorizontal && Math.Abs(side.X) > tolerance) || (Math.Abs(next.Y) <= tolerance) == isHorizontal)
            {
                return false;
            }
        }

        return true;
    }
}
