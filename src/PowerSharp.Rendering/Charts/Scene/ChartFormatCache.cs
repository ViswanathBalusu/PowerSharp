// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Resolves the formats of points and shares the paths of equal symbols (T17.02.03, RR-CHR-010, RR-CHR-011). The builder of the display list interns equal
/// paints and strokes itself.
/// </summary>
internal sealed class ChartFormatCache
{
    private readonly Dictionary<(PlottedSeries Series, int Point), (ChartElementStyle Style, PlottedMarker? Marker)> _points = new(new SeriesPointComparer());
    private readonly Dictionary<Type, object> _paths = [];

    /// <summary>Gets the formatting of a point: every property is that of the point, else that of the series, else the automatic one.</summary>
    internal static (ChartElementStyle Style, PlottedMarker? Marker) Resolve(PlottedSeries series, int point)
    {
        ArgumentNullException.ThrowIfNull(series);
        int color = point < series.PaletteIndexes.Length ? series.PaletteIndexes[point] : point;
        ChartElementStyle style = series.Palette.IsDefaultOrEmpty ? series.Style : series.Palette[color % series.Palette.Length].With(series.Declared);
        return series.Points.TryGetValue(point, out PlottedPointFormat? own) ? (style.With(own.Style), own.Marker)
            : (style, series.MarkerPalette.IsDefaultOrEmpty ? series.Marker : series.MarkerPalette[point % series.MarkerPalette.Length]);
    }

    /// <summary>Gets the formatting of a point, resolved once.</summary>
    internal (ChartElementStyle Style, PlottedMarker? Marker) Get(PlottedSeries series, int point)
    {
        ArgumentNullException.ThrowIfNull(series);

        // Most points have no format of their own, and need no entry.
        if (series.Palette.IsDefaultOrEmpty && !series.Points.ContainsKey(point))
        {
            return (series.Style, series.Marker);
        }

        if (!_points.TryGetValue((series, point), out (ChartElementStyle, PlottedMarker?) resolved))
        {
            resolved = Resolve(series, point);
            _points.Add((series, point), resolved);
        }

        return resolved;
    }

    /// <summary>Gets a path around the origin that several elements share, for example the symbol of a marker.</summary>
    /// <param name="key">What the path depends on.</param>
    /// <param name="create">Makes the path.</param>
    internal Path GetPath<TKey>(TKey key, Func<TKey, Path> create)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(create);

        // One table for each type of key: a symbol is drawn at every point, so its key is not boxed.
        if (!_paths.TryGetValue(typeof(TKey), out object? known))
        {
            known = new Dictionary<TKey, Path>();
            _paths.Add(typeof(TKey), known);
        }

        var paths = (Dictionary<TKey, Path>)known;
        if (!paths.TryGetValue(key, out Path? path))
        {
            path = create(key);
            paths.Add(key, path);
        }

        return path;
    }

    /// <summary>Draws a shared path at a place.</summary>
    internal static void Draw(ChartScene scene, Path path, Vector2 position, ChartElementStyle style)
    {
        ArgumentNullException.ThrowIfNull(scene);
        scene.PaintAt(path, position, style);
    }

    // A series is a record with large arrays: it is compared as an object.
    private sealed class SeriesPointComparer : IEqualityComparer<(PlottedSeries Series, int Point)>
    {
        public bool Equals((PlottedSeries Series, int Point) x, (PlottedSeries Series, int Point) y)
        {
            return ReferenceEquals(x.Series, y.Series) && x.Point == y.Point;
        }

        public int GetHashCode((PlottedSeries Series, int Point) obj)
        {
            return HashCode.Combine(obj.Series.Index, obj.Point);
        }
    }
}
