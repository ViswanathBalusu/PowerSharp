// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Charts;

/// <summary>What a bar series says about bars below the axis.</summary>
/// <param name="IsInverted">Whether they have the inverted fill (<c>c:invertIfNegative</c>).</param>
/// <param name="Color">Their color (<c>c14:invertSolidFillFmt</c>), or <see langword="null"/>.</param>
/// <param name="Points">What the points with a format of their own say.</param>
internal sealed record BarSeriesOptions(bool IsInverted, ColorSpec? Color, ImmutableSortedDictionary<int, bool> Points)
{
    /// <summary>Gets the shape of the bars of a 3D series, or <see langword="null"/> for that of its group.</summary>
    internal BarShape? Shape { get; init; }

    /// <summary>Gets how pictures fill the bars, or <see langword="null"/>.</summary>
    internal PictureOptions? Pictures { get; init; }

    /// <summary>Gets how pictures fill the bars of single points.</summary>
    internal ImmutableSortedDictionary<int, PictureOptions> PointPictures { get; init; } = ImmutableSortedDictionary<int, PictureOptions>.Empty;

    /// <summary>Copies the options of a series.</summary>
    internal static BarSeriesOptions Take(ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);

        // PowerPoint inverts a point whose format says nothing about it, whatever the series says.
        return new BarSeriesOptions(series.InvertIfNegative, series.InvertedFillColor, series.PointFormats.ToImmutableSortedDictionary(static point => point.Index, static point => point.InvertIfNegative ?? true))
        {
            Shape = series.Shape,
            Pictures = series.PictureOptions,
            PointPictures = series.PointFormats.Where(static point => point.PictureOptions is not null).ToImmutableSortedDictionary(static point => point.Index, static point => point.PictureOptions!),
        };
    }

    internal bool Inverts(int point)
    {
        return Points.TryGetValue(point, out bool own) ? own : IsInverted;
    }

    /// <summary>Gets how a picture fills the bar of a point.</summary>
    internal PictureOptions? GetPictures(int point)
    {
        return PointPictures.TryGetValue(point, out PictureOptions? own) ? own : Pictures;
    }
}

/// <summary>Series lines and the fills of bars below the axis (T17.10.04, RR-CHR-023, RR-CHR-024).</summary>
internal static class BarDecorations
{
    private static readonly Fill s_white = Fill.Solid(ColorSpec.FromSrgb(255, 255, 255));

    /// <summary>Gets the format of a bar below the axis: the declared color, else white with an outline, a black one when the bar has none.</summary>
    /// <param name="style">The format that the bar has above the axis.</param>
    /// <param name="series">The series.</param>
    /// <param name="point">The point.</param>
    internal static ChartElementStyle Invert(ChartElementStyle style, PlottedSeries series, int point)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(series);

        // Only solid fills have an inverted one.
        if (style.Fill is not (null or SolidFill))
        {
            return style;
        }

        bool hasOwnFill = series.Points.TryGetValue(point, out PlottedPointFormat? own) && own.Style.Fill is not null;
        if (!hasOwnFill && series.Declared.Fill is SolidFill && series.Options is BarSeriesOptions { Color: { } color })
        {
            return style with { Fill = Fill.Solid(color) };
        }

        return new ChartElementStyle(s_white, style.Line is { Fill: not (null or NoFill) } line ? line : ChartDecorationFormat.InvertedOutline, style.Effects) { Overlay = style.Overlay };
    }

    /// <summary>Gets the lines that join the ends of the bars of a stacked series, over the categories without a value.</summary>
    /// <param name="axes">The axes.</param>
    /// <param name="ends">The starts and ends of the bars by category.</param>
    /// <param name="start">Where the bars start, from the middle of their category.</param>
    /// <param name="width">The width of the bars.</param>
    internal static Path GetSeriesLines(GroupAxes axes, IReadOnlyList<(double Start, double End)> ends, double start, double width)
    {
        ArgumentNullException.ThrowIfNull(axes);
        ArgumentNullException.ThrowIfNull(ends);
        var path = new PathBuilder();
        Vector2? last = null;
        for (int i = 0; i < ends.Count; i++)
        {
            double value = axes.ValueAt(ends[i].End);
            double near = axes.CategoryAt(i, start);
            if (double.IsNaN(value) || double.IsNaN(near))
            {
                continue;
            }

            if (last is { } from)
            {
                _ = path.MoveTo(from).LineTo(axes.ToPoint(near, value));
            }

            last = axes.ToPoint(axes.CategoryAt(i, start + width), value);
        }

        return path.ToPath();
    }
}
