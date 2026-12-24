// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Moves labels that cover another label or a text of the chart to a free place (T17.33.03, FR-CHR-207, spec 17 section 6.19). PowerPoint never does this, so only
/// <see cref="ChartRenderOptions.ResolveLabelCollisions"/> asks for it. The labels of pies, which have a search of their own, and those that the file moves stay where they are.
/// </summary>
internal static class LabelCollisionResolver
{
    /// <summary>How many gaps a label goes at most to a side.</summary>
    internal const int MaxSteps = 4;

    private const int LabelsPerCheck = 256;

    /// <summary>Moves the labels of all groups, one after the other in the order in which they are drawn.</summary>
    /// <param name="groups">The groups.</param>
    /// <param name="layout">The frame with the other texts.</param>
    /// <param name="ct">Cancels the search.</param>
    /// <returns>The groups with the labels at their places.</returns>
    internal static ImmutableArray<ChartGroupRun> Resolve(ImmutableArray<ChartGroupRun> groups, ChartFrameLayout layout, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (!groups.Any(static group => group.Analysis?.Labels is { Labels.Length: > 0 }))
        {
            return groups;
        }

        var taken = new BoxIndex(layout.Area);
        AddTexts(taken, groups, layout);
        foreach (PlacedDataLabel label in groups.SelectMany(static group => (group.Analysis?.Labels?.Labels ?? []).Where(label => !CanMove(group, label))))
        {
            taken.Add(label.Bounds);
        }

        ImmutableArray<ChartGroupRun>.Builder result = ImmutableArray.CreateBuilder<ChartGroupRun>(groups.Length);
        int count = 0;
        foreach (ChartGroupRun group in groups)
        {
            if (group.Analysis is not { Labels: { } placed } analysis)
            {
                result.Add(group);
                continue;
            }

            ImmutableArray<PlacedDataLabel>.Builder labels = ImmutableArray.CreateBuilder<PlacedDataLabel>(placed.Labels.Length);
            foreach (PlacedDataLabel label in placed.Labels)
            {
                if (count++ % LabelsPerCheck == 0)
                {
                    ct.ThrowIfCancellationRequested();
                }

                PlacedDataLabel shown = label;
                if (CanMove(group, label))
                {
                    shown = taken.IsFree(label.Bounds) ? label : Find(group, label, layout.Area, taken) ?? label;
                    taken.Add(shown.Bounds);
                }

                labels.Add(shown);
            }

            result.Add(group with { Analysis = analysis with { Labels = placed with { Labels = labels.MoveToImmutable() } } });
        }

        return result.MoveToImmutable();
    }

    private static bool CanMove(ChartGroupRun group, PlacedDataLabel label)
    {
        return label is { Label.Layout: null, Anchor: not (null or SliceLabelAnchor) } && !ChartKindCapabilities.IsPieFamily(group.Group.Kind);
    }

    private static void AddTexts(BoxIndex taken, ImmutableArray<ChartGroupRun> groups, ChartFrameLayout layout)
    {
        IEnumerable<ChartPlacedText?> texts =
        [
            layout.Title,
            .. layout.AxisTitles.Select(static title => title.Title),
            .. layout.PlacedAxes.SelectMany(static axis => axis.Labels),
            .. layout.AxisLabels,
            .. layout.DataTable?.Texts ?? [],
            .. layout.Legend?.Entries.Select(static entry => entry.Text) ?? [],
            .. groups.SelectMany(static group => group.Analysis?.Trendlines ?? []).Select(static line => line.Label),
        ];
        foreach (ChartPlacedText? text in texts)
        {
            if (text is not null)
            {
                taken.Add(text.Bounds);
            }
        }
    }

    // First the other places that the kind has, then a few steps to the sides, the nearest ones first.
    private static PlacedDataLabel? Find(ChartGroupRun group, PlacedDataLabel label, ChartRect chart, BoxIndex taken)
    {
        double gap = group.Context.Parameters.Layout.DataLabelGap;
        ChartRect box = label.Box;
        var middle = new ChartPlace(box.CenterX, box.CenterY);
        foreach ((DataLabelPosition position, ChartPlace place) in GetPositions(group.Group)
            .Where(position => position != label.Label.Position)
            .Select(position => (position, label.Anchor!.GetMiddle(position, box.Width, box.Height, gap)))
            .OrderBy(item => item.Item2.DistanceTo(middle)))
        {
            if (TryMove(box with { X = place.X - (box.Width / 2), Y = place.Y - (box.Height / 2) }) is { } moved)
            {
                return moved with { Label = label.Label with { Position = position } };
            }
        }

        bool isValueAcross = label.Anchor is BarLabelAnchor { IsHorizontal: true };
        for (int step = 1; step <= MaxSteps; step++)
        {
            // The gap of an extended chart is negative, because its boxes reach into the shapes.
            double offset = step * Math.Abs(gap);
            foreach (double distance in new[] { offset, -offset })
            {
                if (TryMove(isValueAcross ? box with { Y = box.Y + distance } : box with { X = box.X + distance }) is { } moved)
                {
                    return moved;
                }
            }
        }

        return null;

        PlacedDataLabel? TryMove(ChartRect to)
        {
            (double x, double y) = (to.X - box.X, to.Y - box.Y);
            return (x == 0 && y == 0) || to.X < chart.X || to.Y < chart.Y || to.Right > chart.Right || to.Bottom > chart.Bottom || !taken.IsFree(Shift(label.Bounds, x, y))
                ? null
                : Move(group, label, x, y);
        }
    }

    private static ImmutableArray<DataLabelPosition> GetPositions(PlottedGroup group)
    {
        // The columns of extended charts have the places of all columns, and their other shapes have one place.
        return group is { Kind: ChartGroupKind.Extended, Options: BarGroupOptions }
            ? ChartKindCapabilities.GetLabelPositions(ChartGroupKind.Bar, isStacked: false)
            : ChartKindCapabilities.GetLabelPositions(group.Kind, group.Stacking != AxisStacking.None);
    }

    private static PlacedDataLabel Move(ChartGroupRun group, PlacedDataLabel label, double x, double y)
    {
        ChartRect box = Shift(label.Box, x, y);
        ChartRect text = Shift(label.Text.Bounds, x, y);
        Graphics.Paths.Path? leader = LeaderLines.Create(label.Anchor!.GetLeaderStart(text), box, group.Context.Parameters.Layout.LeaderLineMinDistance);
        group.Context.Trace?.Add(
            ChartDecisionKind.LabelMoved,
            ChartLayoutTrace.ToPoint(label.Series, label.Label.Point),
            "The label was moved because it covered another label or a text of the chart.",
            ("distance", Math.Sqrt((x * x) + (y * y))),
            ("leaderLine", leader is null ? 0 : 1));
        return label with
        {
            Text = label.Text with { Bounds = text },
            Box = box,
            Key = label.Key is { } key ? Shift(key, x, y) : null,
            Leader = leader,
            LeaderStyle = label.Series.Labels?.LeaderLines ?? ChartDecorationFormat.Lines,
            Callout = label.Label.Callout is { } shape ? CalloutLabel.Create(shape, text, label.Anchor.GetCalloutTip(label.Label.Position)) : null,
        };
    }

    private static ChartRect Shift(ChartRect box, double x, double y)
    {
        return box with { X = box.X + x, Y = box.Y + y };
    }

    /// <summary>Boxes by the cells of a grid that they touch, so that a chart with many labels does not compare each with all.</summary>
    private sealed class BoxIndex(ChartRect area)
    {
        private const int CellsPerSide = 64;

        private readonly List<ChartRect>?[] _cells = new List<ChartRect>?[CellsPerSide * CellsPerSide];

        internal void Add(ChartRect box)
        {
            (int left, int top, int right, int bottom) = GetCells(box);
            for (int row = top; row <= bottom; row++)
            {
                for (int column = left; column <= right; column++)
                {
                    (_cells[(row * CellsPerSide) + column] ??= []).Add(box);
                }
            }
        }

        internal bool IsFree(ChartRect box)
        {
            (int left, int top, int right, int bottom) = GetCells(box);
            for (int row = top; row <= bottom; row++)
            {
                for (int column = left; column <= right; column++)
                {
                    foreach (ChartRect other in _cells[(row * CellsPerSide) + column] ?? [])
                    {
                        if (PlacedDataLabels.Overlaps(box, other))
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        // What is outside of the area belongs to the cells at its edges.
        private (int Left, int Top, int Right, int Bottom) GetCells(ChartRect box)
        {
            return (Get(box.X - area.X, area.Width), Get(box.Y - area.Y, area.Height), Get(box.Right - area.X, area.Width), Get(box.Bottom - area.Y, area.Height));

            static int Get(double place, double length)
            {
                return length > 0 ? (int)Math.Clamp(place / length * CellsPerSide, 0, CellsPerSide - 1) : 0;
            }
        }
    }
}
