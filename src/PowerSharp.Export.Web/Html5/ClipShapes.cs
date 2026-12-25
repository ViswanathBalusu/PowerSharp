// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Animation;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Web.Html5;

/// <summary>
/// The filters of animations as clip paths (spec 30 section 6.14). The front of a filter is soft in PowerPoint and hard here: it is where half of the target shows. All moments of a filter have the same number of points, so that a browser can go
/// from one to the next.
/// </summary>
internal static class ClipShapes
{
    // The numbers of SoftFilters in PowerSharp.Rendering, which draws the same filters.
    private const double Front = 1 / 7.0;
    private const int Cells = 6;
    private const int StripSteps = 16;
    private const int CirclePoints = 32;
    private const int TurnPoints = 24;

    /// <summary>Gets the clip path of a filter.</summary>
    /// <param name="filter">The filter.</param>
    /// <param name="box">The box that it runs over.</param>
    /// <returns>The path, whose form has the number of points of each polygon, or <see langword="null"/> when the filter has none.</returns>
    public static TrackValue? Of(FilterState filter, RectangleF box)
    {
        FilterParameter? parameter = filter.Parameter;
        double shown = Math.Clamp(filter.Progress, 0, 1);
        bool isTurned = filter.IsOut && filter.Kind is not (FilterKind.Blinds or FilterKind.Checkerboard or FilterKind.Strips);
        double q = isTurned ? 1 - shown : shown;
        var shape = new Shape(box);
        (double a, double b) = GetWay(q, parameter is FilterParameter.In, isTurned);
        switch (filter.Kind)
        {
            case FilterKind.Wipe:
                switch (parameter)
                {
                    case FilterParameter.Up:
                        shape.Add(0, a, 1, b);
                        break;
                    case FilterParameter.Down:
                        shape.Add(0, 1 - b, 1, 1 - a);
                        break;
                    case FilterParameter.Right:
                        shape.Add(1 - b, 0, 1 - a, 1);
                        break;
                    default:
                        shape.Add(a, 0, b, 1);
                        break;
                }

                break;
            case FilterKind.Barn:
                (a, b) = GetWay(q, parameter is FilterParameter.InHorizontal or FilterParameter.InVertical, isTurned);
                shape.AddBands(parameter is FilterParameter.InVertical or FilterParameter.OutVertical, a, b);
                break;
            case FilterKind.Blinds:
                for (int i = 0; i < Cells; i++)
                {
                    shape.AddAlong(parameter is not FilterParameter.Vertical, (i + a) / Cells, (i + b) / Cells, 0, 1);
                }

                break;
            case FilterKind.Checkerboard:
                for (int row = 0; row < Cells; row++)
                {
                    double shift = row % 2 * 0.5;
                    for (int i = 0; i <= Cells; i++)
                    {
                        // The cell before the first one of a moved row; the others have none, and one without a size keeps the number of points.
                        double cell = i == Cells ? -1 : i;
                        double end = i == Cells && shift == 0 ? cell : cell + b;
                        shape.AddAlong(parameter is FilterParameter.Down, (cell + a + shift) / Cells, (end + shift) / Cells, row / (double)Cells, (row + 1) / (double)Cells);
                    }
                }

                break;
            case FilterKind.Box:
                shape.AddRing(4, Math.PI / 4, Math.Sqrt(0.5), a, b);
                break;
            case FilterKind.Circle:
                shape.AddRing(CirclePoints, 0, Math.Sqrt(0.5), a, b);
                break;
            case FilterKind.Diamond:
                shape.AddRing(4, 0, 1, a, b);
                break;
            case FilterKind.Plus:
                bool isIn = parameter is FilterParameter.In;
                double arm = GetFront(isIn ? 1 - q : q) / 2;
                if (isIn == filter.IsOut)
                {
                    shape.AddCross(arm);
                }
                else
                {
                    shape.Add(0, 0, 0.5 - arm, 0.5 - arm);
                    shape.Add(0.5 + arm, 0, 1, 0.5 - arm);
                    shape.Add(0.5 + arm, 0.5 + arm, 1, 1);
                    shape.Add(0, 0.5 + arm, 0.5 - arm, 1);
                }

                break;
            case FilterKind.Strips:
                bool fromLeft = parameter is FilterParameter.DownRight or FilterParameter.UpRight;
                bool fromTop = parameter is not (FilterParameter.UpLeft or FilterParameter.UpRight);
                for (int row = 0; row < StripSteps; row++)
                {
                    int steps = fromTop ? row : StripSteps - 1 - row;
                    double length = Math.Clamp(((GetFront(q) * ((2 * StripSteps) - 2)) - steps + 0.5) / StripSteps, 0, 1);
                    shape.Add(fromLeft ? 0 : 1 - length, row / (double)StripSteps, fromLeft ? length : 1, (row + 1) / (double)StripSteps);
                }

                break;
            case FilterKind.Wedge:
                shape.AddSector(a / 2, b / 2, TurnPoints / 2);
                shape.AddSector(1 - (b / 2), 1 - (a / 2), TurnPoints / 2);
                break;
            case FilterKind.Wheel:
                int spokes = Math.Clamp(filter.Spokes ?? 1, 1, PowerSharp.Transitions.WheelOptions.MaxSpokes);
                for (int i = 0; i < spokes; i++)
                {
                    shape.AddSector((i + a) / spokes, (i + b) / spokes, Math.Max(2, TurnPoints / spokes));
                }

                break;
            default:
                return null;
        }

        return shape.ToValue();
    }

    // Where half of the target shows.
    private static double GetFront(double q)
    {
        return Math.Clamp(((1 + Front) * q) - (Front / 2), 0, 1);
    }

    // The part of the way from 0 to 1 that shows.
    private static (double From, double To) GetWay(double q, bool isReversed, bool isTurned)
    {
        double front = GetFront(q);
        (double from, double to) = isTurned ? (front, 1d) : (0d, front);
        return isReversed ? (1 - to, 1 - from) : (from, to);
    }

    private sealed class Shape(RectangleF box)
    {
        private readonly List<double> _numbers = [];
        private readonly List<int> _counts = [];

        public TrackValue ToValue()
        {
            return new TrackValue("path " + string.Join(' ', _counts), [.. _numbers]);
        }

        // A rectangle in parts of the box.
        public void Add(double left, double top, double right, double bottom)
        {
            _counts.Add(4);
            Point(left, top);
            Point(right, top);
            Point(right, bottom);
            Point(left, bottom);
        }

        public void AddAlong(bool isDown, double from, double to, double start, double end)
        {
            if (isDown)
            {
                Add(start, from, end, to);
            }
            else
            {
                Add(from, start, to, end);
            }
        }

        // What lies between two distances from the middle, on both sides.
        public void AddBands(bool isAcross, double from, double to)
        {
            AddAlong(!isAcross, 0.5 + (from / 2), 0.5 + (to / 2), 0, 1);
            AddAlong(!isAcross, 0.5 - (to / 2), 0.5 - (from / 2), 0, 1);
        }

        // What lies between two figures around the middle. The inner one runs the other way round, so that it is a hole.
        public void AddRing(int points, double turn, double reach, double from, double to)
        {
            AddFigure(points, turn, reach * to, 1);
            AddFigure(points, turn, reach * from, -1);
        }

        public void AddCross(double arm)
        {
            double near = 0.5 - arm;
            double far = 0.5 + arm;
            _counts.Add(12);
            Point(near, 0);
            Point(far, 0);
            Point(far, near);
            Point(1, near);
            Point(1, far);
            Point(far, far);
            Point(far, 1);
            Point(near, 1);
            Point(near, far);
            Point(0, far);
            Point(0, near);
            Point(near, near);
        }

        // A part of a turn, clockwise from the top, which reaches over the corners.
        public void AddSector(double from, double to, int steps)
        {
            _counts.Add(steps + 2);
            Point(0.5, 0.5);
            for (int i = 0; i <= steps; i++)
            {
                double angle = (from + ((to - from) * i / steps)) * 2 * Math.PI;
                Point(0.5 + (1.5 * DeterministicMath.Sin(angle)), 0.5 - (1.5 * DeterministicMath.Cos(angle)));
            }
        }

        private void AddFigure(int points, double turn, double radius, int direction)
        {
            _counts.Add(points);
            for (int i = 0; i < points; i++)
            {
                double angle = turn + (direction * i * 2 * Math.PI / points);
                Point(0.5 + (radius * DeterministicMath.Cos(angle)), 0.5 + (radius * DeterministicMath.Sin(angle)));
            }
        }

        private void Point(double x, double y)
        {
            _numbers.Add(box.X + (x * box.Width));
            _numbers.Add(box.Y + (y * box.Height));
        }
    }
}
