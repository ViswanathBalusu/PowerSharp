// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Charts;

/// <summary>The slices of a pie or the rings of a doughnut, and the bars beside a pie.</summary>
internal sealed class SliceLocator : ChartPointLocator
{
    private readonly Dictionary<(int Series, int Point), DataLabelAnchor> _anchors;

    /// <summary>Initializes the locator.</summary>
    /// <param name="rings">The slices of each series.</param>
    /// <param name="bars">The bars of the first series, or nothing.</param>
    internal SliceLocator(IReadOnlyList<IEnumerable<PieSlice>> rings, IEnumerable<(int Point, ChartRect Bounds)>? bars = null)
    {
        _anchors = Index(rings, bars ?? []);
        Dictionary<(int, int), ChartPointShape>? shapes = null;
        Shapes = (series, point) => (shapes ??= IndexShapes(rings, bars ?? [])).TryGetValue((series, point), out ChartPointShape shape) ? shape : null;
    }

    /// <inheritdoc/>
    internal override DataLabelAnchor? GetAnchor(int series, int point)
    {
        return _anchors.GetValueOrDefault((series, point));
    }

    // The arcs of the outline are cut into parts of this angle.
    private const double ArcPart = Math.PI / 60;

    internal static ChartPointShape GetShape(PieSlice slice)
    {
        int count = (int)Math.Clamp(Math.Ceiling(slice.Sweep / ArcPart), 1, 120);
        var outline = new List<System.Numerics.Vector2>();
        for (int i = 0; i <= count; i++)
        {
            outline.Add(slice.PointAt(slice.Start + (slice.Sweep * i / count)));
        }

        if (slice.Hole > 0)
        {
            for (int i = count; i >= 0; i--)
            {
                outline.Add(slice.PointAt(slice.Start + (slice.Sweep * i / count), slice.Hole));
            }
        }
        else
        {
            outline.Add(new System.Numerics.Vector2((float)slice.CenterX, (float)slice.CenterY));
        }

        return new ChartPointShape(PieGeometry.GetBounds(slice), [.. outline]);
    }

    private static Dictionary<(int, int), ChartPointShape> IndexShapes(IReadOnlyList<IEnumerable<PieSlice>> rings, IEnumerable<(int Point, ChartRect Bounds)> bars)
    {
        var shapes = new Dictionary<(int, int), ChartPointShape>();
        for (int i = 0; i < rings.Count; i++)
        {
            foreach (PieSlice slice in rings[i])
            {
                shapes[(i, slice.Point)] = GetShape(slice);
            }
        }

        foreach ((int point, ChartRect bounds) in bars)
        {
            shapes[(0, point)] = new ChartPointShape(bounds) { Kind = PointGeometryKind.Bar };
        }

        return shapes;
    }

    private static Dictionary<(int, int), DataLabelAnchor> Index(IReadOnlyList<IEnumerable<PieSlice>> rings, IEnumerable<(int Point, ChartRect Bounds)> bars)
    {
        var anchors = new Dictionary<(int, int), DataLabelAnchor>();
        for (int i = 0; i < rings.Count; i++)
        {
            foreach (PieSlice slice in rings[i])
            {
                anchors[(i, slice.Point)] = slice.Hole > 0 ? OfRing(slice) : new SliceLabelAnchor(slice);
            }
        }

        foreach ((int point, ChartRect bounds) in bars)
        {
            var middle = new ChartPlace(bounds.CenterX, bounds.CenterY);
            anchors[(0, point)] = new FixedLabelAnchor(middle, middle, false);
        }

        return anchors;
    }

    private static FixedLabelAnchor OfRing(PieSlice slice)
    {
        System.Numerics.Vector2 middle = slice.PointAt(slice.Middle, (slice.Hole + slice.Radius) / 2);
        var place = new ChartPlace(middle.X, middle.Y);
        return new FixedLabelAnchor(place, place, false);
    }
}
