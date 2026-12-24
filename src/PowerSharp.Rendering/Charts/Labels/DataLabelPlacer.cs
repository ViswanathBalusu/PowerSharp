// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Finds the box of each label (T17.17.01, T17.17.03, spec 17 section 6.6.3), as measured in PowerPoint.</summary>
/// <param name="text">Measures the texts.</param>
/// <param name="chart">The area of the chart, which no label leaves.</param>
/// <param name="parameters">The distances.</param>
/// <param name="notes">Takes what was wrong with the file (PS1704).</param>
/// <param name="trace">Records the decisions, or <see langword="null"/>.</param>
internal sealed class DataLabelPlacer(ChartTextMeasurer text, ChartRect chart, ChartLayoutParameters parameters, ICollection<string> notes, ChartLayoutTrace? trace = null)
{
    /// <summary>The space between the text and the sides of its box, both sides together.</summary>
    internal const double SidePadding = 6;

    /// <summary>The space between the text and the top and the bottom of its box, both together.</summary>
    internal const double VerticalPadding = 3;

    /// <summary>What PS1704 says about a position that is not followed.</summary>
    internal const string InvalidPosition = "a data label has a position that its kind of chart does not know, and got the usual one";

    private const int LabelsPerCheck = 256;

    /// <summary>Places the labels of a series.</summary>
    /// <param name="series">The series.</param>
    /// <param name="labels">The labels and what they belong to.</param>
    /// <param name="hasLeaderLines">Whether labels away from their points have a line.</param>
    /// <param name="ct">Cancels the work.</param>
    internal PlacedDataLabel[] Place(PlottedSeries series, IReadOnlyList<(DataLabelInput Label, DataLabelAnchor Anchor)> labels, bool hasLeaderLines, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(labels);
        var sizes = new (ChartTextBlock Block, double Width, double Height, double Key)[labels.Count];
        var fitted = new List<int>();
        for (int i = 0; i < sizes.Length; i++)
        {
            if (i % LabelsPerCheck == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            (DataLabelInput label, DataLabelAnchor anchor) = labels[i];
            sizes[i] = Measure(label, ct);
            if (label.Position is null or DataLabelPosition.BestFit && anchor is SliceLabelAnchor)
            {
                fitted.Add(i);
            }

            if (label.HasInvalidPosition)
            {
                notes.Add(InvalidPosition);
                trace?.Add(ChartDecisionKind.LayoutFallback, ChartLayoutTrace.ToPoint(series, label.Point), InvalidPosition);
            }
        }

        double[]? moved = trace is null ? null : new double[fitted.Count];
        ChartRect[] best = PieLabelResolver.Place([.. fitted.Select(i => (((SliceLabelAnchor)labels[i].Anchor).Slice, sizes[i].Width + sizes[i].Key, sizes[i].Height))], chart, parameters.DataLabelGap, moved);
        var placed = new PlacedDataLabel[sizes.Length];
        int next = 0;
        for (int i = 0; i < placed.Length; i++)
        {
            bool isFitted = next < fitted.Count && fitted[next] == i;
            placed[i] = Place(series, labels[i].Label, labels[i].Anchor, sizes[i], isFitted ? best[next++] : null, hasLeaderLines);
            if (isFitted && moved?[next - 1] is > 0 and var distance)
            {
                trace!.Add(ChartDecisionKind.LabelMoved, ChartLayoutTrace.ToPoint(series, labels[i].Label.Point), "The label was moved away from the other labels outside of the pie.", ("distance", distance), ("leaderLine", placed[i].Leader is null ? 0 : 1));
            }
        }

        return placed;
    }

    /// <summary>Moves a box into the chart; one that is larger starts at its left or top edge.</summary>
    internal static ChartRect Clamp(ChartRect box, ChartRect chart)
    {
        return box with
        {
            X = Math.Max(chart.X, Math.Min(box.X, chart.Right - box.Width)),
            Y = Math.Max(chart.Y, Math.Min(box.Y, chart.Bottom - box.Height)),
        };
    }

    private PlacedDataLabel Place(PlottedSeries series, DataLabelInput label, DataLabelAnchor anchor, (ChartTextBlock Block, double Width, double Height, double Key) size, ChartRect? best, bool hasLeaderLines)
    {
        double width = size.Width + size.Key;
        ChartPlace middle = anchor.GetMiddle(label.Position, width, size.Height, parameters.DataLabelGap);
        ChartRect bounds = best ?? new ChartRect(middle.X - (width / 2), middle.Y - (size.Height / 2), width, size.Height);
        bool isMoved = false;
        if (label.Layout is { } layout)
        {
            (double x, double y) = anchor.Turn(layout.X ?? 0, layout.Y ?? 0);
            ManualLayoutResult result = ManualLayoutEvaluator.Evaluate(layout with { X = x, Y = y, Width = null, Height = null }, ChartLayoutElement.DataLabel, bounds, chart);
            bounds = result.Rect;
            isMoved = result.IsApplied && (x != 0 || y != 0);
        }

        bounds = Clamp(bounds, chart);
        ChartRect box = bounds with { X = bounds.X + size.Key, Width = size.Width };
        return new PlacedDataLabel(label, series, new ChartPlacedText(size.Block, box, label.Style))
        {
            Anchor = anchor,
            Box = bounds,
            Key = label.Key?.GetBounds(bounds.X, box.CenterY, size.Block.LineHeight),
            Leader = hasLeaderLines && (isMoved || best is not null) ? LeaderLines.Create(anchor.GetLeaderStart(box), bounds, parameters.LeaderLineMinDistance) : null,
            Callout = label.Callout is { } shape ? CalloutLabel.Create(shape, box, anchor.GetCalloutTip(label.Position)) : null,
        };
    }

    private (ChartTextBlock Block, double Width, double Height, double Key) Measure(DataLabelInput label, CancellationToken ct)
    {
        ChartTextBlock block = text.Measure(label.Text);
        double key = label.Key?.GetWidth(block.LineHeight) ?? 0;
        if (label.Size is { Width: { } shareX, Height: { } shareY } && shareX * chart.Width is > 0 and var width && shareY * chart.Height is > 0 and var height && double.IsFinite(width) && double.IsFinite(height))
        {
            (width, height) = (Math.Min(width, chart.Width), Math.Min(height, chart.Height));
            block = text.Measure(label.Text, Math.Max(1, width - SidePadding));
            return (Shorten(block, width - SidePadding, height - VerticalPadding), width, height, key);
        }

        double longest = (parameters.DataLabelMaxWidthFraction * chart.Width) - SidePadding;
        if (block.TextWidth > longest)
        {
            block = text.Measure(label.Text, Math.Max(1, longest));
        }

        (double boxWidth, double boxHeight) = block.GetBox(SidePadding, VerticalPadding);
        if (label.Callout is { } shape && label.Layout is null)
        {
            // PowerPoint makes a shape larger until the text fits, but not one that was moved.
            (boxWidth, boxHeight) = CalloutLabel.Enlarge(shape, boxWidth, boxHeight, ct);
        }

        return (block, boxWidth, boxHeight, key);
    }

    // What does not fit into a box with a size of its own is cut, and three dots tell so.
    private ChartTextBlock Shorten(ChartTextBlock block, double width, double height)
    {
        if (block.TextHeight <= height || block.LineCount < 2 || block.Input.IsRich)
        {
            return block;
        }

        int lines = Math.Max(1, (int)(height / block.LineHeight));
        string[] paragraphs = block.Input.Text.ReplaceLineEndings("\n").Split('\n');
        PowerSharp.Text.Layout.LayoutLine last = block.Layout.Lines[lines - 1];
        string head = string.Join('\n', paragraphs.Take(last.ParagraphIndex).Append(string.Empty));
        string line = paragraphs[last.ParagraphIndex];
        for (int end = Math.Min(line.Length, last.Start + last.Length); ; end--)
        {
            string start = line[..end].TrimEnd();
            ChartTextBlock cut = text.Measure(new ChartTextInput(head + start + "\u2026", block.Input.Style) { Alignment = block.Input.Alignment }, Math.Max(1, width));
            if (cut.LineCount <= lines || end <= last.Start)
            {
                return cut;
            }
        }
    }
}
