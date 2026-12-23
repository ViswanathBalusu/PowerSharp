// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>A place in points of the chart.</summary>
internal readonly record struct ChartPlace(double X, double Y)
{
    internal double DistanceTo(ChartPlace other)
    {
        return Math.Sqrt(((X - other.X) * (X - other.X)) + ((Y - other.Y) * (Y - other.Y)));
    }

    internal System.Numerics.Vector2 ToVector()
    {
        return new System.Numerics.Vector2((float)X, (float)Y);
    }
}

/// <summary>What a label belongs to, and the places around it (spec 17 sections 6.6.3 and 6.6.5). Each form was measured in PowerPoint.</summary>
/// <param name="IsBeyondAxis">Whether the value is beyond an end of its axis.</param>
internal abstract record DataLabelAnchor(bool IsBeyondAxis)
{
    /// <summary>Gets the middle of a label of a size.</summary>
    /// <param name="position">The position.</param>
    /// <param name="width">The width of the box.</param>
    /// <param name="height">The height of the box.</param>
    /// <param name="gap">The distance from what the label is next to.</param>
    internal abstract ChartPlace GetMiddle(DataLabelPosition? position, double width, double height, double gap);

    /// <summary>Gets where a leader line to a box starts.</summary>
    internal abstract ChartPlace GetLeaderStart(ChartRect box);

    /// <summary>Gets where the pointer of a callout ends.</summary>
    internal virtual ChartPlace GetCalloutTip(DataLabelPosition? position)
    {
        return GetLeaderStart(default);
    }

    /// <summary>Gets what is drawn for the point; the point itself when the kind does not tell more.</summary>
    internal virtual ChartPointShape GetShape()
    {
        return ChartPointShape.Around(GetLeaderStart(default), 0, IsBeyondAxis);
    }

    /// <summary>Gets the offset of a manual layout as PowerPoint applies it.</summary>
    internal virtual (double X, double Y) Turn(double x, double y)
    {
        return (x, y);
    }
}

/// <summary>A bar from its base to its end, which may be outside of the plot area.</summary>
/// <param name="Side">The left or the top edge.</param>
/// <param name="Thickness">The width of a column or the height of a horizontal bar.</param>
/// <param name="Base">Where the bar starts on the value axis.</param>
/// <param name="End">Where it ends.</param>
/// <param name="Direction">1 when the bar runs to the right or down, else -1.</param>
/// <param name="IsBelow">Whether the bar runs towards the smaller values.</param>
/// <param name="IsHorizontal">Whether the bar is horizontal.</param>
/// <param name="StaysOnSide">Whether a label inside may not cross the base, which only bars beside each other keep to.</param>
/// <param name="IsBeyondAxis">Whether the value is beyond an end of its axis.</param>
internal sealed record BarLabelAnchor(double Side, double Thickness, double Base, double End, int Direction, bool IsBelow, bool IsHorizontal, bool StaysOnSide, bool IsBeyondAxis) : DataLabelAnchor(IsBeyondAxis)
{
    // The pointer of a callout reaches so far into the bar.
    private const double CalloutDepth = 14.4;

    private double Middle => Side + (Thickness / 2);

    internal override ChartPlace GetMiddle(DataLabelPosition? position, double width, double height, double gap)
    {
        double half = (IsHorizontal ? width : height) / 2;
        double near = gap + half;
        double place = position switch
        {
            DataLabelPosition.InsideEnd => End - (Direction * near),
            DataLabelPosition.InsideBase => Base + (Direction * near),
            DataLabelPosition.OutsideEnd => End + (Direction * near),
            _ => (Base + End) / 2,
        };
        if (StaysOnSide && Direction * (place - Base) < near)
        {
            place = Base + (Direction * near);
        }

        return At(Middle, place);
    }

    internal override ChartPlace GetLeaderStart(ChartRect box)
    {
        double place = IsHorizontal ? box.CenterX : box.CenterY;
        return At(Middle, Math.Abs(place - Base) < Math.Abs(place - End) ? Base : End);
    }

    internal override ChartPlace GetCalloutTip(DataLabelPosition? position)
    {
        return position == DataLabelPosition.Center ? At(Side, (Base + End) / 2)
            : At(Middle, Math.Abs(End - Base) >= CalloutDepth ? End - (Direction * CalloutDepth) : End);
    }

    internal override ChartPointShape GetShape()
    {
        (double low, double high) = (Math.Min(Base, End), Math.Max(Base, End));
        return new ChartPointShape(IsHorizontal ? new ChartRect(low, Side, high - low, Thickness) : new ChartRect(Side, low, Thickness, high - low), null, IsBeyondAxis);
    }

    // The offset of a bar below the axis runs away from it, as that of the others.
    internal override (double X, double Y) Turn(double x, double y)
    {
        return !IsBelow ? (x, y) : IsHorizontal ? (-x, y) : (x, -y);
    }

    private ChartPlace At(double across, double along)
    {
        return IsHorizontal ? new ChartPlace(along, across) : new ChartPlace(across, along);
    }
}

/// <summary>A point with a symbol around it.</summary>
/// <param name="Point">The point.</param>
/// <param name="Radius">The half size of the symbol.</param>
/// <param name="IsBeyondAxis">Whether the point is beyond an end of an axis.</param>
internal sealed record PointLabelAnchor(ChartPlace Point, double Radius, bool IsBeyondAxis) : DataLabelAnchor(IsBeyondAxis)
{
    internal override ChartPointShape GetShape()
    {
        return ChartPointShape.Around(Point, Radius, IsBeyondAxis);
    }

    internal override ChartPlace GetMiddle(DataLabelPosition? position, double width, double height, double gap)
    {
        double x = Radius + gap + (width / 2);
        double y = Radius + gap + (height / 2);
        return position switch
        {
            DataLabelPosition.Center => Point,
            DataLabelPosition.Left => new ChartPlace(Point.X - x, Point.Y),
            DataLabelPosition.Top => new ChartPlace(Point.X, Point.Y - y),
            DataLabelPosition.Bottom => new ChartPlace(Point.X, Point.Y + y),
            _ => new ChartPlace(Point.X + x, Point.Y),
        };
    }

    internal override ChartPlace GetLeaderStart(ChartRect box)
    {
        return Point;
    }
}

/// <summary>A place that no position changes: those of areas, webs and rings.</summary>
/// <param name="Middle">The middle of the label.</param>
/// <param name="Start">What the label belongs to.</param>
/// <param name="IsBeyondAxis">Whether the value is beyond an end of its axis.</param>
internal sealed record FixedLabelAnchor(ChartPlace Middle, ChartPlace Start, bool IsBeyondAxis) : DataLabelAnchor(IsBeyondAxis)
{
    internal override ChartPlace GetMiddle(DataLabelPosition? position, double width, double height, double gap)
    {
        return Middle;
    }

    internal override ChartPlace GetLeaderStart(ChartRect box)
    {
        return Start;
    }
}

/// <summary>A slice of a pie.</summary>
internal sealed record SliceLabelAnchor(PieSlice Slice) : DataLabelAnchor(false)
{
    // Measured: a label inside ends before the edge by a share of the radius, and one outside begins behind it.
    internal const double InsideShare = 26.0 / 27.0;
    private const double OutsideShareX = 1.0505;
    private const double OutsideShareY = 1.04;

    internal override ChartPlace GetMiddle(DataLabelPosition? position, double width, double height, double gap)
    {
        (double y, double x) = DeterministicMath.SinCos(Slice.Middle);
        double radius = Slice.Radius;
        switch (position)
        {
            case DataLabelPosition.Center:
                return At(x * radius / 2, y * radius / 2);
            case DataLabelPosition.InsideEnd:
                double exit = Math.Min(Reach(width / 2, x), Reach(height / 2, y));
                return At(((radius * InsideShare) - exit) * x, ((radius * InsideShare) - exit) * y);
            default:
                bool isBestFit = position == DataLabelPosition.BestFit;
                (double edgeX, double edgeY) = isBestFit ? (radius + gap, radius + gap) : (OutsideShareX * radius, OutsideShareY * radius);
                double across = Math.Abs(y) < 1e-9 ? 1 : Math.Min(1, 3 * Math.Abs(x / y));
                double down = Math.Abs(x) < 1e-9 ? 1 : Math.Min(1, Math.Abs(y / x));
                return At((edgeX * x) + (Math.Sign(x) * across * width / 2), (edgeY * y) + (Math.Sign(y) * down * height / 2));
        }

        static double Reach(double half, double direction)
        {
            return Math.Abs(direction) < 1e-9 ? double.PositiveInfinity : half / Math.Abs(direction);
        }
    }

    internal override ChartPlace GetLeaderStart(ChartRect box)
    {
        System.Numerics.Vector2 edge = Slice.PointAt(Slice.Middle);
        return new ChartPlace(edge.X, edge.Y);
    }

    private ChartPlace At(double x, double y)
    {
        return new ChartPlace(Slice.CenterX + x, Slice.CenterY + y);
    }
}
