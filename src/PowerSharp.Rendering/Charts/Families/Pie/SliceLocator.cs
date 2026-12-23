// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Charts;

/// <summary>The slices of a pie or the rings of a doughnut, and the bars beside a pie.</summary>
/// <param name="rings">The slices of each series.</param>
/// <param name="bars">The bars of the first series, or nothing.</param>
internal sealed class SliceLocator(IReadOnlyList<IEnumerable<PieSlice>> rings, IEnumerable<(int Point, ChartRect Bounds)>? bars = null) : ChartPointLocator
{
    private readonly Dictionary<(int Series, int Point), DataLabelAnchor> _anchors = Index(rings, bars ?? []);

    /// <inheritdoc/>
    internal override DataLabelAnchor? GetAnchor(int series, int point)
    {
        return _anchors.GetValueOrDefault((series, point));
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
