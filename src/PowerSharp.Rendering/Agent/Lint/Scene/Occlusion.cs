// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Lint;

/// <summary>Finds which elements of a slide lie behind others, from the outlines and the opacity of the scene metrics (spec 24 section 12).</summary>
internal static class Occlusion
{
    // How far, in points, a flattened outline is from the true one.
    private const float Tolerance = 0.05f;

    // An outline that fills less of its box is a line: what is seen of it is its box with the line around it.
    private const double Thinnest = 0.01;

    /// <summary>Lists the opaque elements above an element that hide more than a share of it, each on its own.</summary>
    /// <param name="slide">The scene of the slide.</param>
    /// <param name="element">The element.</param>
    /// <param name="share">The share of the area of the element, from 0 to 1.</param>
    /// <returns>The refs, from back to front.</returns>
    internal static List<ElementRef> Find(SceneLintSlide slide, ElementMetrics element, double share)
    {
        var found = new List<ElementRef>();
        Path? outline = null;
        double area = 0;
        foreach (ElementMetrics above in slide.Opaque)
        {
            // The children of a group come after it and are parts of it.
            if (above.ZIndex <= element.ZIndex || IsInside(above.Ref, element.Ref))
            {
                continue;
            }

            RectangleF cover = above.GeometryBounds;
            if (RectangleF.Intersect(cover, element.VisualBounds) is not { IsEmpty: false } common)
            {
                continue;
            }

            if (outline is null)
            {
                (outline, area) = GetVisible(element);
            }

            // The common part of the boxes is the most that can be hidden.
            if (!(area > 0) || (double)common.Width * common.Height <= share * area)
            {
                continue;
            }

            Path hiding = above.Outline ?? GetRectangle(cover);
            double hidden = area + GetArea([hiding]) - GetArea([outline, hiding]);
            if (hidden > share * area)
            {
                found.Add(above.Ref);
            }
        }

        return found;
    }

    /// <summary>Gets how much of an element others hide together.</summary>
    /// <param name="element">The element.</param>
    /// <param name="above">Opaque elements above it.</param>
    /// <param name="least">The share that is of interest: a smaller one may be given as 0.</param>
    /// <returns>The share, from 0 to 1, and the elements that hide a part.</returns>
    internal static (double Share, IReadOnlyList<ElementMetrics> Covers) GetHidden(ElementMetrics element, IReadOnlyList<ElementMetrics> above, double least)
    {
        var covers = new List<ElementMetrics>();
        double most = 0;
        foreach (ElementMetrics cover in above)
        {
            if (RectangleF.Intersect(cover.GeometryBounds, element.VisualBounds) is { IsEmpty: false } common)
            {
                covers.Add(cover);
                most += (double)common.Width * common.Height;
            }
        }

        if (covers.Count == 0)
        {
            return (0, covers);
        }

        // The common parts of the boxes are the most that can be hidden.
        (Path outline, double area) = GetVisible(element);
        if (!(area > 0) || most < least * area)
        {
            return (0, covers);
        }

        Path[] hiding = [.. covers.Select(static cover => cover.Outline ?? GetRectangle(cover.GeometryBounds))];
        double hidden = area + GetArea(hiding) - GetArea([outline, .. hiding]);
        return (Math.Clamp(hidden / area, 0, 1), covers);
    }

    private static (Path Outline, double Area) GetVisible(ElementMetrics element)
    {
        RectangleF box = element.GeometryBounds;
        if (element.Kind != ElementKind.Connector)
        {
            Path outline = element.Outline ?? GetRectangle(box);
            double area = GetArea([outline]);
            if (area > Thinnest * box.Width * box.Height)
            {
                return (outline, area);
            }
        }

        Path visual = GetRectangle(element.VisualBounds);
        return (visual, GetArea([visual]));
    }

    private static bool IsInside(ElementRef part, ElementRef element)
    {
        return part.ToString().StartsWith(element.ToString() + "/", StringComparison.Ordinal);
    }

    private static Path GetRectangle(RectangleF box)
    {
        return new PathBuilder().MoveTo(new(box.Left, box.Top)).LineTo(new(box.Right, box.Top)).LineTo(new(box.Right, box.Bottom)).LineTo(new(box.Left, box.Bottom)).Close().ToPath();
    }

    // The area that outlines cover together. The contours of a union do not cross, and its holes run the other way.
    private static double GetArea(IReadOnlyList<Path> outlines)
    {
        Path union = PathGeometry.Union(outlines, Tolerance);
        var points = new ArrayBufferWriter<Vector2>();
        var contours = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(union, Tolerance, points, contours);
        double total = 0;
        foreach (FlatSubpath contour in contours.WrittenSpan)
        {
            ReadOnlySpan<Vector2> corners = points.WrittenSpan.Slice(contour.Start, contour.Count);
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 from = corners[i];
                Vector2 to = corners[(i + 1) % corners.Length];
                total += ((double)from.X * to.Y) - ((double)to.X * from.Y);
            }
        }

        return Math.Abs(total) / 2;
    }
}
