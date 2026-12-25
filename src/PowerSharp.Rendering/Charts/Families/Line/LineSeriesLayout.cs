// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Charts;

/// <summary>A point of a line.</summary>
/// <param name="Point">The point.</param>
/// <param name="Position">The place.</param>
/// <param name="IsJoined">Whether a line runs to it from the point before.</param>
/// <param name="IsEnd">Whether it is the first or the last point of its series, so that no blank is at that side of it.</param>
internal readonly record struct LinePoint(int Point, Vector2 Position, bool IsJoined, bool IsEnd);

/// <summary>A series that is a line with symbols.</summary>
/// <param name="Series">The series.</param>
/// <param name="Points">The points with a place.</param>
/// <param name="IsSmooth">Whether the line is a curve.</param>
internal sealed record PlottedLine(PlottedSeries Series, ImmutableArray<LinePoint> Points, bool IsSmooth)
{
    /// <summary>Gets a value indicating whether the series has a line. PowerPoint draws series without one after the lines between the series.</summary>
    internal bool HasLine => Series.Style.Line is { Fill: not (null or NoFill) };
}

/// <summary>Lays out and draws the lines and symbols of line, stock and scatter charts (T17.11.01, RR-CHR-040, RR-CHR-041, RR-CHR-043).</summary>
internal static class LineSeriesLayout
{
    private const int PointsPerCheck = 4096;

    /// <summary>Finds the points of a series.</summary>
    /// <param name="series">The series.</param>
    /// <param name="count">The number of points.</param>
    /// <param name="order">The points in drawing order, or <see langword="null"/>.</param>
    /// <param name="hasNoBlanks">Whether a blank counts as 0, as in stacked lines.</param>
    /// <param name="isSmooth">Whether the line is a curve.</param>
    /// <param name="locate">Gets the place of a point; a coordinate is NaN for one that has none.</param>
    internal static PlottedLine Create(PlottedSeries series, int count, int[]? order, bool hasNoBlanks, bool isSmooth, Func<int, Vector2> locate)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(locate);
        using var points = new PointBuffer<LinePoint>(count);
        bool isJoined = false;
        for (int i = 0; i < count; i++)
        {
            int point = order is null ? i : order[i];
            if (!hasNoBlanks && point < series.States.Length && series.States[point] == ChartPointState.Bridge)
            {
                continue;
            }

            Vector2 position = locate(point);
            if (float.IsNaN(position.X) || float.IsNaN(position.Y))
            {
                isJoined = false;
                continue;
            }

            points.Add(new LinePoint(point, position, isJoined, i == 0 || i == count - 1));
            isJoined = true;
        }

        return new PlottedLine(series, points.ToImmutable(), isSmooth);
    }

    /// <summary>Draws a series: the plot area cuts its line, but not its symbols, of which those beyond the axes are left out.</summary>
    internal static void Draw(ChartScene scene, PlottedLine line, GroupAxes axes)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(axes);
        ClipToPlot(scene, shapes => DrawLine(shapes, line));
        scene.DrawShapes(shapes =>
        {
            for (int i = 0; i < line.Points.Length; i++)
            {
                Check(shapes, i);
                LinePoint point = line.Points[i];
                if (axes.Contains(point.Position) && shapes.Formats.Get(line.Series, point.Point).Marker is { } marker)
                {
                    MarkerGeometry.Draw(shapes, marker, point.Position);
                }
            }
        });
    }

    /// <summary>Draws shapes that end at the edge of the plot area.</summary>
    internal static void ClipToPlot(ChartScene scene, Action<ChartScene> draw)
    {
        ArgumentNullException.ThrowIfNull(scene);
        using EmissionScope scope = scene.OpenScope();
        scene.PushClip(ChartAreaLayout.GetOutline(scene.Layout.PlotInner));
        scene.DrawShapes(draw);
    }

    /// <summary>Draws a line; the part that ends at a point has the format of that point.</summary>
    internal static void DrawLine(ChartScene scene, PlottedLine line)
    {
        double tension = scene.Parameters.Geometry.SmoothingTension;
        ImmutableArray<LinePoint> points = line.Points;
        var path = new PathBuilder();
        bool isSized = false;
        ChartElementStyle? style = null;
        bool isOpen = false;
        for (int i = 1; i < points.Length; i++)
        {
            Check(scene, i);
            if (!points[i].IsJoined)
            {
                isOpen = false;
                continue;
            }

            ChartElementStyle own = scene.Formats.Get(line.Series, points[i].Point).Style;
            if (!own.Equals(style))
            {
                Flush();
                style = own;
                isOpen = false;
            }

            Vector2 start = points[i - 1].Position;
            Vector2 end = points[i].Position;
            if (!isSized)
            {
                // Most lines are one path with all points.
                path.EnsureCapacity(points.Length + 1, ((points.Length - 1) * (line.IsSmooth ? 3 : 1)) + 1);
                isSized = true;
            }

            if (!isOpen)
            {
                _ = path.MoveTo(start);
                isOpen = true;
            }

            if (!line.IsSmooth)
            {
                _ = path.LineTo(end);
                continue;
            }

            Vector2 before = points[i - 1].IsJoined ? points[i - 2].Position : ChartSpline.GetMissing(start, end, points[i - 1].IsEnd);
            Vector2 after = i + 1 < points.Length && points[i + 1].IsJoined ? points[i + 1].Position : ChartSpline.GetMissing(end, start, points[i].IsEnd);
            (Vector2 first, Vector2 second) = ChartSpline.GetControls(before, start, end, after, tension);
            _ = path.CubicTo(first, second, end);
        }

        Flush();

        void Flush()
        {
            if (style is not null)
            {
                scene.Paint(path.ToPath(), style with { Fill = null });
                _ = path.Clear();
            }
        }
    }

    private static void Check(ChartScene scene, int index)
    {
        if (index % PointsPerCheck == 0)
        {
            scene.CancellationToken.ThrowIfCancellationRequested();
        }
    }
}
