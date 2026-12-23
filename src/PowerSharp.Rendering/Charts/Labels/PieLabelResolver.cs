// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>Places the labels of a pie that say "best fit" (T17.17.02, FR-CHR-087): inside where the box fits into its slice, else outside without overlaps.</summary>
/// <remarks>PowerPoint does not document its search. This one agrees with it on which labels are inside; those that are moved outside differ by some points.</remarks>
internal static class PieLabelResolver
{
    /// <summary>Gets the boxes of the labels.</summary>
    /// <param name="labels">The slice and the size of each label in the order of the slices.</param>
    /// <param name="chart">The area that the labels stay in.</param>
    /// <param name="gap">The distance between two labels, and between a label and the pie.</param>
    /// <param name="moved">Gets how far each label was moved away from others, or <see langword="null"/>.</param>
    internal static ChartRect[] Place(IReadOnlyList<(PieSlice Slice, double Width, double Height)> labels, ChartRect chart, double gap, double[]? moved = null)
    {
        ArgumentNullException.ThrowIfNull(labels);
        var boxes = new ChartRect[labels.Count];
        var outside = new List<int>();
        for (int i = 0; i < labels.Count; i++)
        {
            (PieSlice slice, double width, double height) = labels[i];
            if (PlaceInside(slice, width, height) is { } inside)
            {
                boxes[i] = inside;
                continue;
            }

            ChartPlace middle = new SliceLabelAnchor(slice).GetMiddle(DataLabelPosition.BestFit, width, height, gap);
            boxes[i] = DataLabelPlacer.Clamp(new ChartRect(middle.X - (width / 2), middle.Y - (height / 2), width, height), chart);
            outside.Add(i);
        }

        if (HasOverlap(boxes, outside))
        {
            ChartRect[]? before = moved is null ? null : [.. boxes];
            Separate(labels, boxes, outside, chart, gap);
            for (int i = 0; before is not null && i < boxes.Length; i++)
            {
                (double x, double y) = (boxes[i].X - before[i].X, boxes[i].Y - before[i].Y);
                moved![i] = Math.Sqrt((x * x) + (y * y));
            }
        }

        return boxes;
    }

    /// <summary>Gets the place of a label inside its slice with its outer corner near the edge, or <see langword="null"/> when it does not fit.</summary>
    internal static ChartRect? PlaceInside(PieSlice slice, double width, double height)
    {
        (double y, double x) = DeterministicMath.SinCos(slice.Middle);
        (double halfWidth, double halfHeight) = (width / 2, height / 2);
        double reach = slice.Radius * SliceLabelAnchor.InsideShare;
        double along = (Math.Abs(x) * halfWidth) + (Math.Abs(y) * halfHeight);
        double rest = (along * along) - (halfWidth * halfWidth) - (halfHeight * halfHeight) + (reach * reach);
        double distance = rest < 0 ? -1 : Math.Sqrt(rest) - along;
        if (!(distance > 0) || slice.Sweep <= 0)
        {
            return null;
        }

        var box = new ChartRect(slice.CenterX + (distance * x) - halfWidth, slice.CenterY + (distance * y) - halfHeight, width, height);
        return Crosses(box, slice, slice.Start) || Crosses(box, slice, slice.End) ? null : box;
    }

    // Whether the straight edge of a slice at an angle goes through a box.
    private static bool Crosses(ChartRect box, PieSlice slice, double angle)
    {
        (double sin, double cos) = DeterministicMath.SinCos(angle);
        (double from, double to) = (0, slice.Radius);
        return Cut(slice.CenterX, cos, box.X, box.Right) && Cut(slice.CenterY, sin, box.Y, box.Bottom) && from < to;

        bool Cut(double start, double direction, double low, double high)
        {
            if (Math.Abs(direction) < 1e-12)
            {
                return start > low && start < high;
            }

            (double a, double b) = ((low - start) / direction, (high - start) / direction);
            from = Math.Max(from, Math.Min(a, b));
            to = Math.Min(to, Math.Max(a, b));
            return true;
        }
    }

    private static bool HasOverlap(ChartRect[] boxes, List<int> outside)
    {
        for (int i = 0; i < outside.Count; i++)
        {
            for (int j = i + 1; j < outside.Count; j++)
            {
                if (PlacedDataLabels.Overlaps(boxes[outside[i]], boxes[outside[j]]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The labels of each half move down until none is on another, and up again when they pass the bottom.
    private static void Separate(IReadOnlyList<(PieSlice Slice, double Width, double Height)> labels, ChartRect[] boxes, List<int> outside, ChartRect chart, double gap)
    {
        foreach (IGrouping<bool, int> half in outside.GroupBy(i => DeterministicMath.Cos(labels[i].Slice.Middle) >= 0))
        {
            int[] order = [.. half.OrderBy(i => boxes[i].CenterY).ThenBy(static i => i)];
            double free = chart.Height - order.Sum(i => boxes[i].Height);
            double space = Math.Clamp(order.Length > 1 ? free / (order.Length - 1) : 0, 0, gap);
            double top = chart.Y;
            foreach (int i in order)
            {
                boxes[i] = boxes[i] with { Y = Math.Max(boxes[i].Y, top) };
                top = boxes[i].Bottom + space;
            }

            double bottom = chart.Bottom;
            foreach (int i in order.Reverse())
            {
                boxes[i] = boxes[i] with { Y = Math.Max(chart.Y, Math.Min(boxes[i].Y, bottom - boxes[i].Height)) };
                bottom = boxes[i].Y - space;
            }

            foreach (int i in order)
            {
                boxes[i] = KeepOutside(boxes[i], labels[i].Slice, half.Key, chart, gap);
            }
        }
    }

    // A label that moved along the pie stays on its side of it.
    private static ChartRect KeepOutside(ChartRect box, PieSlice slice, bool isRight, ChartRect chart, double gap)
    {
        double away = Math.Max(0, Math.Max(box.Y - slice.CenterY, slice.CenterY - box.Bottom));
        double edge = away < slice.Radius ? Math.Sqrt((slice.Radius * slice.Radius) - (away * away)) + gap : gap / 2;
        double x = isRight ? Math.Max(box.X, slice.CenterX + edge) : Math.Min(box.X, slice.CenterX - edge - box.Width);
        return DataLabelPlacer.Clamp(box with { X = x }, chart);
    }
}
