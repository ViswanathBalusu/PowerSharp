// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// Splits a rectangle gradient (OOXML <c>path="rect"</c>) into up to four axial wedges that vector backends can paint
/// exactly (spec 27 section 6.6, FR-PDF-117, RR-PDF-003).
/// </summary>
/// <remarks>
/// <para>
/// The paint defines t(p) = max(t<sub>x</sub>, t<sub>y</sub>) between a focus rectangle F and bounds B (spec 03 section 6.5,
/// spec 25 section 6.5). The two terms are equal on the four lines joining a corner of F to the matching corner of B, so the
/// plane outside F falls into four wedges and in each of them t depends on one coordinate only. A vector exporter paints
/// each wedge as an axial shading with the axis of <see cref="RectGradientWedge"/> (padded beyond both ends), clipped to the
/// wedge and to the fill path, and fills F itself with the color at t = 0.
/// </para>
/// <para>
/// The wedges are extended along the corner lines until they cover the cover bounds, so a fill path larger than B is
/// still painted. A wedge whose margin is zero (F touches that side of B) is dropped. Where two wedges are neighbours, each is
/// widened by <see cref="OverlapPoints"/> across the shared diagonal, so viewers do not show an anti-aliasing seam; the overlap
/// does not change a color because both wedges give the same value on the diagonal.
/// </para>
/// <para>
/// A focus rectangle that is not inside the bounds is clamped to them. Degenerate focus rectangles (a point or a line) are valid.
/// </para>
/// </remarks>
public static class RectGradientDecomposition
{
    /// <summary>The distance in points by which a wedge is widened across a diagonal it shares with a neighbour (RR-PDF-003).</summary>
    public const float OverlapPoints = 0.05f;

    // Vertices of a wedge far outside the page (a tiny margin and a distant cover) stay finite and inside the float range.
    private const double CoordinateLimit = 1e30;

    // A wedge side only gets an overlap when the offset direction is unambiguous.
    private const double NormalEpsilon = 1e-12;

    /// <summary>Decomposes a rectangle gradient into wedges.</summary>
    /// <param name="focus">The focus rectangle, where t = 0.</param>
    /// <param name="bounds">The bounds, where t = 1; the focus rectangle is clamped to them.</param>
    /// <param name="coverBounds">The rectangle the wedges must cover, normally the bounds of the fill path.</param>
    /// <returns>
    /// The wedges in the order left, right, top, bottom, without those whose margin is zero; empty when the focus rectangle fills
    /// the bounds.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">A rectangle has a NaN or infinite field or a negative size.</exception>
    public static IReadOnlyList<RectGradientWedge> Decompose(RectangleF focus, RectangleF bounds, RectangleF coverBounds)
    {
        RequireRectangle(focus, nameof(focus));
        RequireRectangle(bounds, nameof(bounds));
        RequireRectangle(coverBounds, nameof(coverBounds));

        double bl = bounds.Left;
        double bt = bounds.Top;
        double br = bounds.Right;
        double bb = bounds.Bottom;
        double fl = Math.Clamp((double)focus.Left, bl, br);
        double fr = Math.Clamp((double)focus.Right, bl, br);
        double ft = Math.Clamp((double)focus.Top, bt, bb);
        double fb = Math.Clamp((double)focus.Bottom, bt, bb);

        double marginLeft = fl - bl;
        double marginRight = br - fr;
        double marginTop = ft - bt;
        double marginBottom = bb - fb;
        double centerX = (fl + fr) / 2d;
        double centerY = (ft + fb) / 2d;
        bool hasLeft = marginLeft > 0d;
        bool hasRight = marginRight > 0d;
        bool hasTop = marginTop > 0d;
        bool hasBottom = marginBottom > 0d;

        var wedges = new List<RectGradientWedge>(4);
        if (hasLeft)
        {
            double extent = Extent((fl - coverBounds.Left) / marginLeft);
            var spec = new WedgeSpec(RectGradientWedgeSide.Left, alongX: true, inner: fl, outerAtBounds: bl, extent: extent, crossCenter: centerY)
            {
                FirstOrigin = new D2(fl, ft),
                FirstDirection = new D2(-marginLeft, -marginTop),
                FirstHasNeighbour = hasTop,
                SecondOrigin = new D2(fl, fb),
                SecondDirection = new D2(-marginLeft, marginBottom),
                SecondHasNeighbour = hasBottom,
            };
            AddWedge(wedges, spec, order: Order.OuterFirstInnerFirstInnerSecondOuterSecond);
        }

        if (hasRight)
        {
            double extent = Extent((coverBounds.Right - fr) / marginRight);
            var spec = new WedgeSpec(RectGradientWedgeSide.Right, alongX: true, inner: fr, outerAtBounds: br, extent: extent, crossCenter: centerY)
            {
                FirstOrigin = new D2(fr, ft),
                FirstDirection = new D2(marginRight, -marginTop),
                FirstHasNeighbour = hasTop,
                SecondOrigin = new D2(fr, fb),
                SecondDirection = new D2(marginRight, marginBottom),
                SecondHasNeighbour = hasBottom,
            };
            AddWedge(wedges, spec, order: Order.InnerFirstOuterFirstOuterSecondInnerSecond);
        }

        if (hasTop)
        {
            double extent = Extent((ft - coverBounds.Top) / marginTop);
            var spec = new WedgeSpec(RectGradientWedgeSide.Top, alongX: false, inner: ft, outerAtBounds: bt, extent: extent, crossCenter: centerX)
            {
                FirstOrigin = new D2(fl, ft),
                FirstDirection = new D2(-marginLeft, -marginTop),
                FirstHasNeighbour = hasLeft,
                SecondOrigin = new D2(fr, ft),
                SecondDirection = new D2(marginRight, -marginTop),
                SecondHasNeighbour = hasRight,
            };
            AddWedge(wedges, spec, order: Order.OuterFirstOuterSecondInnerSecondInnerFirst);
        }

        if (hasBottom)
        {
            double extent = Extent((coverBounds.Bottom - fb) / marginBottom);
            var spec = new WedgeSpec(RectGradientWedgeSide.Bottom, alongX: false, inner: fb, outerAtBounds: bb, extent: extent, crossCenter: centerX)
            {
                FirstOrigin = new D2(fl, fb),
                FirstDirection = new D2(-marginLeft, marginBottom),
                FirstHasNeighbour = hasLeft,
                SecondOrigin = new D2(fr, fb),
                SecondDirection = new D2(marginRight, marginBottom),
                SecondHasNeighbour = hasRight,
            };
            AddWedge(wedges, spec, order: Order.InnerFirstInnerSecondOuterSecondOuterFirst);
        }

        return wedges.AsReadOnly();
    }

    // How far along its corner lines a wedge runs, as a multiple of its margin: at least to the bounds (1).
    private static double Extent(double ratio)
    {
        return double.IsNaN(ratio) ? 1d : Math.Max(1d, ratio);
    }

    private static void RequireRectangle(RectangleF rectangle, string paramName)
    {
        if (!rectangle.IsFinite)
        {
            throw new ArgumentOutOfRangeException(paramName, rectangle, "The rectangle must have finite coordinates and size.");
        }

        if (rectangle.Width < 0f || rectangle.Height < 0f)
        {
            throw new ArgumentOutOfRangeException(paramName, rectangle, "The width and height of the rectangle must not be negative.");
        }
    }

    private static void AddWedge(List<RectGradientWedge> wedges, WedgeSpec spec, Order order)
    {
        // The coordinate along the axis: x for the left and right wedges, y for the top and bottom wedges. The corner lines
        // run from the inner edge to the outer edge, so the outer coordinate is a multiple of the margin away.
        double innerCoordinate = spec.Inner;
        double outerCoordinate = innerCoordinate + (spec.Extent * (spec.AlongX ? spec.FirstDirection.X : spec.FirstDirection.Y));
        double middle = (innerCoordinate + outerCoordinate) / 2d;
        D2 interior = spec.AlongX ? new D2(middle, spec.CrossCenter) : new D2(spec.CrossCenter, middle);

        // Each side of the wedge is a corner line, moved outward by the overlap when a neighbour shares it, and cut by the
        // inner and the outer edge of the wedge.
        (D2 innerFirst, D2 outerFirst) = Side(spec.FirstOrigin, spec.FirstDirection, spec.FirstHasNeighbour, interior, spec.AlongX, innerCoordinate, outerCoordinate);
        (D2 innerSecond, D2 outerSecond) = Side(spec.SecondOrigin, spec.SecondDirection, spec.SecondHasNeighbour, interior, spec.AlongX, innerCoordinate, outerCoordinate);

        D2[] vertices = order switch
        {
            Order.OuterFirstInnerFirstInnerSecondOuterSecond => [outerFirst, innerFirst, innerSecond, outerSecond],
            Order.InnerFirstOuterFirstOuterSecondInnerSecond => [innerFirst, outerFirst, outerSecond, innerSecond],
            Order.OuterFirstOuterSecondInnerSecondInnerFirst => [outerFirst, outerSecond, innerSecond, innerFirst],
            _ => [innerFirst, innerSecond, outerSecond, outerFirst],
        };

        PointF[] polygon = Distinct(vertices);
        if (polygon.Length < 3)
        {
            return;
        }

        PointF axisStart;
        PointF axisEnd;
        if (spec.AlongX)
        {
            axisStart = ToPoint(new D2(innerCoordinate, spec.CrossCenter));
            axisEnd = ToPoint(new D2(spec.OuterAtBounds, spec.CrossCenter));
        }
        else
        {
            axisStart = ToPoint(new D2(spec.CrossCenter, innerCoordinate));
            axisEnd = ToPoint(new D2(spec.CrossCenter, spec.OuterAtBounds));
        }

        wedges.Add(new RectGradientWedge(spec.Side, polygon, axisStart, axisEnd));
    }

    private static (D2 Inner, D2 Outer) Side(
        D2 origin,
        D2 direction,
        bool hasNeighbour,
        D2 interior,
        bool alongX,
        double innerCoordinate,
        double outerCoordinate)
    {
        D2 start = origin;
        if (hasNeighbour)
        {
            double length = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y));
            if (length > 0d)
            {
                // The unit normal that points away from the wedge.
                double nx = -direction.Y / length;
                double ny = direction.X / length;
                double side = ((interior.X - origin.X) * nx) + ((interior.Y - origin.Y) * ny);
                double scale = Math.Max(1d, Math.Abs(interior.X - origin.X) + Math.Abs(interior.Y - origin.Y));
                if (Math.Abs(side) > NormalEpsilon * scale)
                {
                    double sign = side > 0d ? -1d : 1d;
                    start = new D2(origin.X + (sign * nx * OverlapPoints), origin.Y + (sign * ny * OverlapPoints));
                }
            }
        }

        return (Cut(start, direction, alongX, innerCoordinate), Cut(start, direction, alongX, outerCoordinate));
    }

    // The point where the line start + u * direction crosses x = coordinate (alongX) or y = coordinate.
    private static D2 Cut(D2 start, D2 direction, bool alongX, double coordinate)
    {
        double u = alongX
            ? (coordinate - start.X) / direction.X
            : (coordinate - start.Y) / direction.Y;
        return alongX
            ? new D2(coordinate, start.Y + (u * direction.Y))
            : new D2(start.X + (u * direction.X), coordinate);
    }

    // Converts to float vertices and removes consecutive duplicates, which a point or line focus rectangle produces.
    private static PointF[] Distinct(D2[] vertices)
    {
        var points = new List<PointF>(vertices.Length);
        foreach (D2 vertex in vertices)
        {
            PointF point = ToPoint(vertex);
            if (points.Count == 0 || points[^1] != point)
            {
                points.Add(point);
            }
        }

        while (points.Count > 1 && points[0] == points[^1])
        {
            points.RemoveAt(points.Count - 1);
        }

        return points.ToArray();
    }

    private static PointF ToPoint(D2 value)
    {
        return new PointF(
            (float)Math.Clamp(value.X, -CoordinateLimit, CoordinateLimit),
            (float)Math.Clamp(value.Y, -CoordinateLimit, CoordinateLimit));
    }

    private enum Order
    {
        OuterFirstInnerFirstInnerSecondOuterSecond,
        InnerFirstOuterFirstOuterSecondInnerSecond,
        OuterFirstOuterSecondInnerSecondInnerFirst,
        InnerFirstInnerSecondOuterSecondOuterFirst,
    }

    private readonly record struct D2(double X, double Y);

    private readonly struct WedgeSpec
    {
        public WedgeSpec(RectGradientWedgeSide side, bool alongX, double inner, double outerAtBounds, double extent, double crossCenter)
        {
            Side = side;
            AlongX = alongX;
            Inner = inner;
            OuterAtBounds = outerAtBounds;
            Extent = extent;
            CrossCenter = crossCenter;
        }

        public RectGradientWedgeSide Side { get; }

        public bool AlongX { get; }

        public double Inner { get; }

        public double OuterAtBounds { get; }

        public double Extent { get; }

        public double CrossCenter { get; }

        public D2 FirstOrigin { get; init; }

        public D2 FirstDirection { get; init; }

        public bool FirstHasNeighbour { get; init; }

        public D2 SecondOrigin { get; init; }

        public D2 SecondDirection { get; init; }

        public bool SecondHasNeighbour { get; init; }
    }
}
