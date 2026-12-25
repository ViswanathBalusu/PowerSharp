// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes.Arrangement;

#pragma warning disable PSR003 // Guide lines are compared in whole EMU.

/// <summary>The axis of a guide line: <see cref="X"/> lines are vertical lines at an x-coordinate.</summary>
internal enum GuideAxis
{
    X,
    Y,
}

/// <summary>What a guide line is.</summary>
internal enum GuideKind
{
    Edge,
    Center,
    SlideEdge,
    SlideCenter,
    EqualSpacing,
}

/// <summary>The lines of a rectangle along one axis: its near edge, its middle and its far edge.</summary>
[Flags]
internal enum GuideLines
{
    None = 0,
    Low = 1,
    Center = 2,
    High = 4,
    All = Low | Center | High,
}

/// <summary>A rectangle in the coordinates of a parent, in EMU.</summary>
internal readonly record struct GuideRect(long X, long Y, long Width, long Height)
{
    public long Low(GuideAxis axis)
    {
        return axis == GuideAxis.X ? X : Y;
    }

    public long Extent(GuideAxis axis)
    {
        return axis == GuideAxis.X ? Width : Height;
    }

    public long High(GuideAxis axis)
    {
        return Low(axis) + Extent(axis);
    }

    public long Line(GuideAxis axis, GuideLines line)
    {
        return line switch
        {
            GuideLines.Low => Low(axis),
            GuideLines.High => High(axis),
            _ => Low(axis) + (Extent(axis) / 2),
        };
    }
}

/// <summary>
/// A line something can snap to. <see cref="Applies"/> says which lines of the moved rectangle may lie on it, and <see cref="Refs"/> which shapes make it,
/// none for the slide.
/// </summary>
internal sealed record GuideLine(GuideAxis Axis, GuideKind Kind, long Coordinate, GuideLines Applies, IReadOnlyList<Shape> Refs);

/// <summary>The guide lines of one axis, sorted by coordinate. Of equally near lines the one added first wins.</summary>
internal sealed class GuideIndex
{
    private readonly List<(long Coordinate, int Order, GuideLine Line)> _lines = [];
    private bool _isSorted = true;

    private static readonly Comparer<(long Coordinate, int Order, GuideLine Line)> s_order = Comparer<(long Coordinate, int Order, GuideLine Line)>.Create(
        static (a, b) => a.Coordinate != b.Coordinate ? a.Coordinate.CompareTo(b.Coordinate) : a.Order.CompareTo(b.Order));

    public void Add(GuideLine line)
    {
        _lines.Add((line.Coordinate, _lines.Count, line));
        _isSorted = false;
    }

    /// <summary>Lists the lines at most <paramref name="tolerance"/> from a coordinate, in the order of their coordinates.</summary>
    public IEnumerable<GuideLine> Within(long coordinate, long tolerance)
    {
        int at = Find(coordinate - tolerance);
        for (int i = at; i < _lines.Count && _lines[i].Coordinate <= coordinate + tolerance; i++)
        {
            yield return _lines[i].Line;
        }
    }

    /// <summary>Returns the nearest line at a distance above <paramref name="beyond"/> and at most <paramref name="tolerance"/>.</summary>
    public (GuideLine Line, long Distance)? Nearest(long coordinate, long tolerance, long beyond)
    {
        (GuideLine Line, long Distance)? best = null;
        int bestOrder = int.MaxValue;
        int at = Find(coordinate - tolerance);
        for (int i = at; i < _lines.Count && _lines[i].Coordinate <= coordinate + tolerance; i++)
        {
            long distance = Math.Abs(_lines[i].Coordinate - coordinate);
            if (distance > beyond && (best is null || distance < best.Value.Distance || (distance == best.Value.Distance && _lines[i].Order < bestOrder)))
            {
                (best, bestOrder) = ((_lines[i].Line, distance), _lines[i].Order);
            }
        }

        return best;
    }

    // Gets the first line at a coordinate or after it. The order of two lines is never equal, so that sorting them once gives one order.
    private int Find(long coordinate)
    {
        if (!_isSorted)
        {
            _lines.Sort(s_order);
            _isSorted = true;
        }

        return ~_lines.BinarySearch((coordinate, -1, null!), s_order);
    }
}

/// <summary>
/// The guide candidates of a shape (spec 09 section 6.13, FR-SHP-237): the edges and middles of the other visible shapes of its parent and, on a slide,
/// the edges and middle of the slide.
/// </summary>
internal sealed class SmartGuides
{
    private readonly GuideIndex _x = new();
    private readonly GuideIndex _y = new();

    private SmartGuides()
    {
    }

    /// <summary>Gets the shapes the candidates come from, with their rectangles.</summary>
    public required IReadOnlyList<(Shape Shape, GuideRect Bounds)> Neighbours { get; init; }

    public GuideIndex Index(GuideAxis axis)
    {
        return axis == GuideAxis.X ? _x : _y;
    }

    /// <summary>Collects the candidates.</summary>
    /// <param name="siblings">The shapes of the parent.</param>
    /// <param name="moving">The shapes that move, which give no candidates.</param>
    /// <param name="page">The size of the slide when the parent is the slide itself; <see langword="null"/> inside a group.</param>
    public static SmartGuides Collect(IEnumerable<Shape> siblings, IReadOnlyCollection<Shape> moving, Size2D? page)
    {
        List<(Shape, GuideRect)> neighbours = [];
        foreach (Shape shape in siblings)
        {
            if (!shape.IsHidden && !Contains(moving, shape))
            {
                neighbours.Add((shape, BoundsOf(shape)));
            }
        }

        var guides = new SmartGuides { Neighbours = neighbours };
        foreach ((Shape shape, GuideRect bounds) in neighbours)
        {
            Shape[] refs = [shape];
            foreach (GuideAxis axis in (ReadOnlySpan<GuideAxis>)[GuideAxis.X, GuideAxis.Y])
            {
                guides.Index(axis).Add(new GuideLine(axis, GuideKind.Edge, bounds.Low(axis), GuideLines.All, refs));
                guides.Index(axis).Add(new GuideLine(axis, GuideKind.Center, bounds.Line(axis, GuideLines.Center), GuideLines.All, refs));
                guides.Index(axis).Add(new GuideLine(axis, GuideKind.Edge, bounds.High(axis), GuideLines.All, refs));
            }
        }

        if (page is { } size)
        {
            foreach ((GuideAxis axis, long extent) in (ReadOnlySpan<(GuideAxis, long)>)[(GuideAxis.X, size.Width.Emu), (GuideAxis.Y, size.Height.Emu)])
            {
                guides.Index(axis).Add(new GuideLine(axis, GuideKind.SlideEdge, 0, GuideLines.All, []));
                guides.Index(axis).Add(new GuideLine(axis, GuideKind.SlideCenter, extent / 2, GuideLines.All, []));
                guides.Index(axis).Add(new GuideLine(axis, GuideKind.SlideEdge, extent, GuideLines.All, []));
            }
        }

        return guides;
    }

    /// <summary>Returns the upright rectangle a shape covers in the coordinates of its parent, its rotation included.</summary>
    public static GuideRect BoundsOf(Shape shape)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        return BoundsOf(new GuideRect(frame.X.Emu, frame.Y.Emu, frame.Width.Emu, frame.Height.Emu), frame.Rotation.Degrees);
    }

    /// <summary>Returns the upright rectangle a frame turned about its middle covers.</summary>
    public static GuideRect BoundsOf(GuideRect frame, double degrees)
    {
        if (degrees == 0)
        {
            return frame;
        }

        (double sin, double cos) = DeterministicMath.SinCos(degrees * Math.PI / 180);
        long width = (long)Math.Round((Math.Abs(cos) * frame.Width) + (Math.Abs(sin) * frame.Height), MidpointRounding.ToEven);
        long height = (long)Math.Round((Math.Abs(sin) * frame.Width) + (Math.Abs(cos) * frame.Height), MidpointRounding.ToEven);
        return new GuideRect(frame.X + ((frame.Width - width) / 2), frame.Y + ((frame.Height - height) / 2), width, height);
    }

    private static bool Contains(IReadOnlyCollection<Shape> shapes, Shape shape)
    {
        foreach (Shape other in shapes)
        {
            if (ReferenceEquals(other, shape))
            {
                return true;
            }
        }

        return false;
    }
}
