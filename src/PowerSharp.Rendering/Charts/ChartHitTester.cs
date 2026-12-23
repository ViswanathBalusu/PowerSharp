// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Charts;

/// <summary>Finds the topmost element at a point (T17.22.03): the drawing order of spec 17 section 6.12 from its end.</summary>
internal static class ChartHitTester
{
    // Symbols and lines are found this many points beside them.
    private const double Reach = 3;

    /// <summary>Finds the element.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="x">The place in points from the left edge.</param>
    /// <param name="y">The place in points from the top edge.</param>
    internal static ChartHit? HitTest(ChartLayout layout, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (!Contains(layout.ChartArea, x, y))
        {
            return null;
        }

        return FindAnnotation(layout, x, y) ?? FindLabel(layout, x, y) ?? FindAxis(layout, x, y) ?? FindAnalysis(layout, x, y) ?? FindSeries(layout, x, y)
            ?? (Contains(layout.PlotAreaInner, x, y) ? Hit(layout.PlotAreaInner, RefStep.Create(RefStepKind.PlotArea))
                : Hit(layout.ChartArea));
    }

    private static ChartHit Hit(ChartBox bounds, params ReadOnlySpan<RefStep> steps)
    {
        return new ChartHit([RefStep.Create(RefStepKind.Chart), .. steps], bounds);
    }

    private static bool Contains(ChartBox box, double x, double y)
    {
        double left = box.X.ToPoints();
        double top = box.Y.ToPoints();
        return x >= left && y >= top && x <= left + box.Width.ToPoints() && y <= top + box.Height.ToPoints();
    }

    private static ChartHit? FindAnnotation(ChartLayout layout, double x, double y)
    {
        if (layout.Title is { } title && Contains(title.Bounds, x, y))
        {
            return Hit(title.Bounds, RefStep.Create(RefStepKind.Title));
        }

        if (layout.Legend is { } legend && Contains(legend.Bounds, x, y))
        {
            LegendEntryLayout? entry = legend.Entries.LastOrDefault(item => Contains(item.Bounds, x, y));
            return entry is null
                ? Hit(legend.Bounds, RefStep.Create(RefStepKind.Legend))
                : Hit(entry.Bounds, RefStep.Create(RefStepKind.Legend), RefStep.WithIndex(RefStepKind.LegendEntry, entry.EntryIndex));
        }

        return layout.DataTable is { } table && Contains(table, x, y) ? Hit(table, RefStep.Create(RefStepKind.DataTable)) : null;
    }

    private static ChartHit? FindLabel(ChartLayout layout, double x, double y)
    {
        foreach (SeriesLayout series in layout.Series.OrderByDescending(static item => item.DrawOrder))
        {
            var step = RefStep.WithIndex(RefStepKind.Series, series.SeriesIndex);
            for (int i = series.Points.Count - 1; i >= 0; i--)
            {
                if (series.Points[i] is { Label.Text.Bounds: var bounds } point && Contains(bounds, x, y))
                {
                    return Hit(bounds, step, RefStep.WithIndex(RefStepKind.Point, point.PointIndex), RefStep.Create(RefStepKind.DataLabels));
                }
            }

            TrendlineLayout? line = series.Trendlines.LastOrDefault(item => item.Label is { } label && Contains(label.Bounds, x, y));
            if (line is not null)
            {
                return Hit(line.Label!.Bounds, step, RefStep.WithIndex(RefStepKind.Trendline, line.TrendlineIndex));
            }
        }

        return null;
    }

    private static ChartHit? FindAxis(ChartLayout layout, double x, double y)
    {
        foreach (AxisLayout axis in layout.Axes.Reverse())
        {
            var step = RefStep.WithKey(RefStepKind.Axis, ChartRefFormatter.NameOf(axis.Role));
            if (axis.Title is { } title && Contains(title.Bounds, x, y))
            {
                return Hit(title.Bounds, step, RefStep.Create(RefStepKind.Title));
            }

            if (axis.TickLabels.Any(label => Contains(label.Bounds, x, y)) || (axis.DisplayUnitsLabel is { } unit && Contains(unit.Bounds, x, y)))
            {
                return Hit(axis.BandBounds, step);
            }
        }

        return null;
    }

    private static ChartHit? FindAnalysis(ChartLayout layout, double x, double y)
    {
        // Only what is in the plot area is drawn.
        if (!Contains(layout.PlotAreaInner, x, y))
        {
            return null;
        }

        foreach (SeriesLayout series in layout.Series.OrderByDescending(static item => item.DrawOrder))
        {
            var step = RefStep.WithIndex(RefStepKind.Series, series.SeriesIndex);
            foreach (TrendlineLayout line in series.Trendlines.Reverse())
            {
                if (line is { Line: { } path, Bounds: { } bounds } && IsNear(path, x, y))
                {
                    return Hit(bounds, step, RefStep.WithIndex(RefStepKind.Trendline, line.TrendlineIndex));
                }
            }

            foreach ((ErrorBarLayout? bars, string key) in new[] { (series.YErrorBars, "y"), (series.XErrorBars, "x") })
            {
                if (bars is { Lines: { } path, Bounds: { } bounds } && IsNear(path, x, y))
                {
                    return Hit(bounds, step, RefStep.WithKey(RefStepKind.ErrorBars, key));
                }
            }
        }

        return null;
    }

    private static ChartHit? FindSeries(ChartLayout layout, double x, double y)
    {
        foreach (IGrouping<int, SeriesLayout> group in layout.Series.GroupBy(static item => item.DrawOrder / ChartLayoutBuilder.SeriesPerGroup).OrderByDescending(static item => item.Key))
        {
            // The solids of a 3D chart have an order of their own; otherwise the last series is on top.
            (SeriesLayout Series, DataPointLayout Point)? best = null;
            foreach (SeriesLayout series in group.OrderByDescending(static item => item.DrawOrder))
            {
                for (int i = series.Points.Count - 1; i >= 0; i--)
                {
                    DataPointLayout point = series.Points[i];
                    if ((best is null || point.DrawOrder > best.Value.Point.DrawOrder) && IsOn(point, x, y))
                    {
                        best = (series, point);
                    }
                }

                if (best is null && Contains(layout.PlotAreaInner, x, y) && IsBetween(series, x, y))
                {
                    return Hit(GetBounds(series) ?? default, RefStep.WithIndex(RefStepKind.Series, series.SeriesIndex));
                }
            }

            if (best is { } found)
            {
                return Hit(found.Point.Bounds, RefStep.WithIndex(RefStepKind.Series, found.Series.SeriesIndex), RefStep.WithIndex(RefStepKind.Point, found.Point.PointIndex));
            }
        }

        return null;
    }

    private static bool IsOn(DataPointLayout point, double x, double y)
    {
        if (point.NotPlotted || point.Kind is PointGeometryKind.None or PointGeometryKind.AreaVertex)
        {
            return false;
        }

        if (point.Kind is PointGeometryKind.Marker or PointGeometryKind.Bubble)
        {
            (double centerX, double centerY, double radius) = GetCircle(point.Bounds);
            radius = Math.Max(radius, Reach);
            return !point.Clipped && ((x - centerX) * (x - centerX)) + ((y - centerY) * (y - centerY)) <= radius * radius;
        }

        return Contains(point.Bounds, x, y) && (point.Outline is not { } outline || IsInside(outline, x, y));
    }

    // Between two points of a line or an area. A smooth line is taken as a straight one.
    private static bool IsBetween(SeriesLayout series, double x, double y)
    {
        for (int i = 1; i < series.Points.Count; i++)
        {
            (DataPointLayout a, DataPointLayout b) = (series.Points[i - 1], series.Points[i]);
            if (a.NotPlotted || b.NotPlotted)
            {
                continue;
            }

            if (a.Kind == PointGeometryKind.AreaVertex)
            {
                (double left, double right) = (a.Bounds.X.ToPoints(), b.Bounds.X.ToPoints());
                double share = right == left ? 0 : (x - left) / (right - left);
                if (share is >= 0 and <= 1 && y >= Between(a.Bounds.Y.ToPoints(), b.Bounds.Y.ToPoints(), share) && y <= Between(a.Bounds.Bottom.ToPoints(), b.Bounds.Bottom.ToPoints(), share))
                {
                    return true;
                }
            }
            else if (series.HasLine && a.Kind == PointGeometryKind.Marker)
            {
                (double startX, double startY, _) = GetCircle(a.Bounds);
                (double endX, double endY, _) = GetCircle(b.Bounds);
                if (GetDistance(startX, startY, endX, endY, x, y) <= Reach)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static double Between(double from, double to, double share)
    {
        return from + ((to - from) * share);
    }

    private static (double X, double Y, double Radius) GetCircle(ChartBox box)
    {
        return (box.X.ToPoints() + (box.Width.ToPoints() / 2), box.Y.ToPoints() + (box.Height.ToPoints() / 2), box.Width.ToPoints() / 2);
    }

    /// <summary>Gets the box around the points of a series, or <see langword="null"/> when none has a place.</summary>
    internal static ChartBox? GetBounds(SeriesLayout series)
    {
        ArgumentNullException.ThrowIfNull(series);
        ChartBox? joined = null;
        foreach (DataPointLayout point in series.Points)
        {
            if (!point.NotPlotted)
            {
                joined = Join(joined, point.Bounds);
            }
        }

        return joined;
    }

    /// <summary>Gets the box around two boxes.</summary>
    internal static ChartBox Join(ChartBox? first, ChartBox second)
    {
        if (first is not { } known)
        {
            return second;
        }

        (Primitives.Length left, Primitives.Length top) = (Primitives.Length.Min(known.X, second.X), Primitives.Length.Min(known.Y, second.Y));
        return new ChartBox(left, top, Primitives.Length.Max(known.Right, second.Right) - left, Primitives.Length.Max(known.Bottom, second.Bottom) - top);
    }

    private static bool IsInside(Vector2[] outline, double x, double y)
    {
        bool isInside = false;
        for (int i = 0, j = outline.Length - 1; i < outline.Length; j = i++)
        {
            (Vector2 a, Vector2 b) = (outline[i], outline[j]);
            if (a.Y > y != b.Y > y && x < a.X + ((y - a.Y) / ((double)b.Y - a.Y) * ((double)b.X - a.X)))
            {
                isInside = !isInside;
            }
        }

        return isInside;
    }

    // The paths of trendlines and error bars have only straight parts.
    private static bool IsNear(Path path, double x, double y)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        Vector2 from = default;
        foreach (Graphics.Paths.PathVerb verb in path.Verbs)
        {
            if (verb == Graphics.Paths.PathVerb.Close || next >= points.Length)
            {
                continue;
            }

            Vector2 to = points[next++];
            if (verb == Graphics.Paths.PathVerb.LineTo && GetDistance(from.X, from.Y, to.X, to.Y, x, y) <= Reach)
            {
                return true;
            }

            from = to;
        }

        return false;
    }

    private static double GetDistance(double startX, double startY, double endX, double endY, double x, double y)
    {
        (double alongX, double alongY) = (endX - startX, endY - startY);
        double length = (alongX * alongX) + (alongY * alongY);
        double share = length > 0 ? Math.Clamp((((x - startX) * alongX) + ((y - startY) * alongY)) / length, 0, 1) : 0;
        (double dx, double dy) = (x - startX - (share * alongX), y - startY - (share * alongY));
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}
