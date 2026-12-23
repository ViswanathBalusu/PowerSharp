// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>The lines and bars between the series of a line, stock or area group; <see langword="null"/> where the group has none.</summary>
/// <param name="DropLines">The format of the lines from the points to the axis.</param>
/// <param name="HighLowLines">The format of the lines from the highest to the lowest point.</param>
/// <param name="UpBars">The format of the bars from the first to the last series where the last is higher.</param>
/// <param name="DownBars">The format of the other bars.</param>
/// <param name="GapWidth">The space between two bars in percent of a bar.</param>
internal sealed record LineGroupOptions(ChartElementStyle? DropLines, ChartElementStyle? HighLowLines = null, ChartElementStyle? UpBars = null, ChartElementStyle? DownBars = null, int GapWidth = 150)
{
    /// <summary>Copies the options of a group.</summary>
    internal static LineGroupOptions Take(ChartLines? dropLines, ChartLines? highLowLines = null, UpDownBars? bars = null)
    {
        return new LineGroupOptions(
            Lines(dropLines),
            Lines(highLowLines),
            bars is null ? null : ChartDecorationFormat.UpBars.With(ChartAutomaticFormat.Declared(bars.UpBars)),
            bars is null ? null : ChartDecorationFormat.DownBars.With(ChartAutomaticFormat.Declared(bars.DownBars)),
            bars?.GapWidth ?? 150);
    }

    private static ChartElementStyle? Lines(ChartLines? lines)
    {
        return lines is null ? null : ChartDecorationFormat.Lines.With(ChartAutomaticFormat.Declared(lines.Format));
    }
}

/// <summary>Drop lines, high-low lines and up and down bars (T17.11.03, RR-CHR-042, spec 17 section 6.9.2), as measured in PowerPoint. All of one kind are one path.</summary>
internal sealed record LineDecorations(Path? DropLines, Path? HighLowLines, Path? UpBars, Path? DownBars)
{
    /// <summary>Lays out what a group declares.</summary>
    /// <param name="options">What the group declares.</param>
    /// <param name="axes">The axes.</param>
    /// <param name="ends">The values that are drawn, of every series by category; NaN is a blank.</param>
    internal static LineDecorations Create(LineGroupOptions options, GroupAxes axes, IReadOnlyList<(double Start, double End)[]> ends)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(axes);
        ArgumentNullException.ThrowIfNull(ends);
        PathBuilder? drop = options.DropLines is null ? null : new PathBuilder();

        // One series has nothing to join.
        PathBuilder? highLow = options.HighLowLines is null || ends.Count < 2 ? null : new PathBuilder();
        PathBuilder? up = options.UpBars is null || ends.Count < 2 ? null : new PathBuilder();
        PathBuilder? down = up is null ? null : new PathBuilder();
        if (drop is null && highLow is null && up is null)
        {
            return new LineDecorations(null, null, null, null);
        }

        double half = axes.SlotLength / (1 + (options.GapWidth / 100.0)) / 2;
        int count = ends.Select(static series => series.Length).DefaultIfEmpty(0).Max();
        for (int category = 0; category < count; category++)
        {
            double place = axes.CategoryAt(category);
            if (double.IsNaN(place) || GetRange(axes, ends, category) is not { } range)
            {
                continue;
            }

            // The line reaches the points on both sides of the axis.
            double axis = axes.StartAt(axes.Base);
            Line(drop, Math.Min(range.Low, axis), Math.Max(range.High, axis));
            Line(highLow, range.Low, range.High);
            if (up is null || GetPlace(axes, ends[0], category) is not { } first || GetPlace(axes, ends[^1], category) is not { } last)
            {
                continue;
            }

            // A bar at the edge of the plot area moves inside it.
            double middle = axes.Fit(place, half);
            ChartRect bar = axes.ToRect(middle - half, middle + half, first, last);
            (float left, float top, float right, float bottom) = ((float)bar.X, (float)bar.Y, (float)bar.Right, (float)bar.Bottom);
            _ = (ends[^1][category].End > ends[0][category].End ? up : down!).MoveTo(new(left, top)).LineTo(new(right, top)).LineTo(new(right, bottom)).LineTo(new(left, bottom)).Close();

            void Line(PathBuilder? path, double from, double to)
            {
                if (from != to)
                {
                    _ = path?.MoveTo(axes.ToPoint(place, from)).LineTo(axes.ToPoint(place, to));
                }
            }
        }

        return new LineDecorations(drop?.ToPath(), highLow?.ToPath(), up?.ToPath(), down?.ToPath());
    }

    /// <summary>Draws the lines and bars in the order of PowerPoint.</summary>
    internal void Draw(ChartScene scene, LineGroupOptions options)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(options);
        if (DropLines is null && HighLowLines is null && UpBars is null)
        {
            return;
        }

        LineSeriesLayout.ClipToPlot(scene, shapes =>
        {
            Paint(shapes, DropLines, options.DropLines);
            Paint(shapes, HighLowLines, options.HighLowLines);
            Paint(shapes, UpBars, options.UpBars);
            Paint(shapes, DownBars, options.DownBars);
        });
    }

    private static void Paint(ChartScene scene, Path? path, ChartElementStyle? style)
    {
        if (path is not null && style is not null)
        {
            scene.Paint(path, style);
        }
    }

    private static (double Low, double High)? GetRange(GroupAxes axes, IReadOnlyList<(double Start, double End)[]> ends, int category)
    {
        (double Low, double High)? range = null;
        foreach ((double Start, double End)[] series in ends)
        {
            if (GetPlace(axes, series, category) is { } place)
            {
                range = range is { } known ? (Math.Min(known.Low, place), Math.Max(known.High, place)) : (place, place);
            }
        }

        return range;
    }

    private static double? GetPlace(GroupAxes axes, (double Start, double End)[] series, int category)
    {
        double place = category < series.Length ? axes.ValueAt(series[category].End) : double.NaN;
        return double.IsNaN(place) ? null : place;
    }
}
