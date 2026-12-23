// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Shapes.Arrangement;

/// <summary>
/// The positions that make gaps equal to those of the nearest neighbours in the same row (for x) or column (for y) (spec 09 section 6.13): midway between the
/// two neighbours around a shape, and after or before two neighbours at the gap they have.
/// </summary>
internal static class EqualSpacingGuides
{
    public static GuideIndex Collect(IReadOnlyList<(Shape Shape, GuideRect Bounds)> neighbours, GuideRect bounds, GuideAxis axis)
    {
        var index = new GuideIndex();
        GuideAxis across = axis == GuideAxis.X ? GuideAxis.Y : GuideAxis.X;
        List<(Shape Shape, GuideRect Bounds)> row = [];
        foreach ((Shape Shape, GuideRect Bounds) other in neighbours)
        {
            if (other.Bounds.Low(across) < bounds.High(across) && other.Bounds.High(across) > bounds.Low(across))
            {
                row.Add(other);
            }
        }

        if (row.Count < 2)
        {
            return index;
        }

        row.Sort((a, b) => a.Bounds.Low(axis).CompareTo(b.Bounds.Low(axis)));

        // The neighbours before and after the middle of the shape, nearest last and first.
        long middle = bounds.Line(axis, GuideLines.Center);
        int after = row.FindIndex(other => other.Bounds.Line(axis, GuideLines.Center) > middle);
        after = after < 0 ? row.Count : after;
        if (after > 0 && after < row.Count)
        {
            (Shape left, GuideRect a) = row[after - 1];
            (Shape right, GuideRect b) = row[after];
            long room = b.Low(axis) - a.High(axis) - bounds.Extent(axis);
            if (room >= 0)
            {
                Add(a.High(axis) + (room / 2), GuideLines.Low, left, right);
            }
        }

        if (after >= 2)
        {
            (Shape first, GuideRect a) = row[after - 2];
            (Shape second, GuideRect b) = row[after - 1];
            long gap = b.Low(axis) - a.High(axis);
            if (gap >= 0)
            {
                Add(b.High(axis) + gap, GuideLines.Low, first, second);
            }
        }

        if (after + 1 < row.Count)
        {
            (Shape first, GuideRect a) = row[after];
            (Shape second, GuideRect b) = row[after + 1];
            long gap = b.Low(axis) - a.High(axis);
            if (gap >= 0)
            {
                Add(a.Low(axis) - gap, GuideLines.High, first, second);
            }
        }

        return index;

        void Add(long coordinate, GuideLines line, Shape one, Shape two)
        {
            index.Add(new GuideLine(axis, GuideKind.EqualSpacing, coordinate, line, [one, two]));
        }
    }
}
