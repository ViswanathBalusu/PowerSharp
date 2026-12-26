// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>A label at its place.</summary>
/// <param name="Label">What it shows.</param>
/// <param name="Series">The series that it belongs to.</param>
/// <param name="Text">The text and its box.</param>
internal sealed record PlacedDataLabel(DataLabelInput Label, PlottedSeries Series, ChartPlacedText Text)
{
    /// <summary>Gets the box of the legend key, or <see langword="null"/>.</summary>
    internal ChartRect? Key { get; init; }

    /// <summary>Gets the line from the point, or <see langword="null"/>.</summary>
    internal Path? Leader { get; init; }

    /// <summary>Gets the formatting of the line, or <see langword="null"/> for that of the series.</summary>
    internal ChartElementStyle? LeaderStyle { get; init; }

    /// <summary>Gets what the label belongs to.</summary>
    internal DataLabelAnchor? Anchor { get; init; }

    /// <summary>Gets the box with the space of the key.</summary>
    internal ChartRect Box { get; init; }

    /// <summary>Gets the form of a callout, or <see langword="null"/> for a plain box.</summary>
    internal PresetGeometry? Callout { get; init; }

    /// <summary>Gets the box with the key.</summary>
    internal ChartRect Bounds => Key is { } key ? ChartRect.FromEdges(Math.Min(key.X, Text.Bounds.X), Text.Bounds.Y, Text.Bounds.Right, Text.Bounds.Bottom) : Text.Bounds;
}

/// <summary>The labels of a group in the order in which they are drawn.</summary>
/// <param name="Labels">The labels.</param>
/// <param name="Notes">What was wrong with the file (PS1704).</param>
internal sealed record PlacedDataLabels(ImmutableArray<PlacedDataLabel> Labels, IReadOnlyList<string> Notes)
{
    // More pairs than this tell nobody more.
    private const int MaxOverlaps = 1000;

    /// <summary>Places the labels of a group.</summary>
    /// <param name="context">The group and the frame around it.</param>
    /// <param name="points">Where the points are.</param>
    /// <param name="ct">Cancels the work.</param>
    internal static PlacedDataLabels Create(ChartFamilyContext context, ChartPointLocator points, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(points);
        ImmutableArray<PlacedDataLabel>.Builder labels = ImmutableArray.CreateBuilder<PlacedDataLabel>(Count(context.Group.Series));
        var notes = new List<string>();
        var placer = new DataLabelPlacer(context.Text, context.Layout.Area, context.Parameters.Layout, notes, context.Trace);
        for (int i = 0; i < context.Group.Series.Length; i++)
        {
            PlottedSeries series = context.Group.Series[i];
            if (series.Labels is not { } input)
            {
                continue;
            }

            var shown = new List<(DataLabelInput, DataLabelAnchor)>(input.Labels.Length);
            foreach (DataLabelInput label in input.Labels)
            {
                if (points.GetAnchor(i, label.Point) is not { } anchor)
                {
                    context.Trace?.AddHidden(series, label.Point, "The point is not plotted.");
                }
                else if (!DataLabelVisibility.IsShown(anchor, input.ShowsBeyondAxis))
                {
                    context.Trace?.AddHidden(series, label.Point, "The point is beyond an end of the axis, and the chart does not show the labels of such points.");
                }
                else
                {
                    shown.Add((label, anchor));
                }
            }

            for (int point = 0; context.Trace is { } trace && point < input.WithoutValue.Length; point++)
            {
                trace.AddHidden(series, input.WithoutValue[point], "The point has no value.");
            }

            labels.AddRange(placer.Place(series, shown, input.LeaderLines is not null, ct));
        }

        return new PlacedDataLabels(labels.DrainToImmutable(), notes);
    }

    private static int Count(ImmutableArray<PlottedSeries> series)
    {
        int count = 0;
        foreach (PlottedSeries item in series)
        {
            count += item.Labels?.Labels.Length ?? 0;
        }

        return count;
    }

    /// <summary>Finds the labels that cover each other; PowerPoint moves only those of a pie (FR-CHR-088).</summary>
    /// <returns>The indexes in <see cref="Labels"/>, at most 1,000 pairs.</returns>
    internal IReadOnlyList<(int First, int Second)> FindOverlaps()
    {
        int[] order = new int[Labels.Length];
        double[] tops = new double[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
            tops[i] = Labels[i].Bounds.Y;
        }

        Array.Sort(tops, order);
        var pairs = new List<(int, int)>();
        for (int i = 0; i < order.Length; i++)
        {
            ChartRect box = Labels[order[i]].Bounds;
            for (int j = i + 1; j < order.Length && tops[j] < box.Bottom; j++)
            {
                if (Overlaps(box, Labels[order[j]].Bounds))
                {
                    pairs.Add((Math.Min(order[i], order[j]), Math.Max(order[i], order[j])));
                    if (pairs.Count == MaxOverlaps)
                    {
                        return pairs;
                    }
                }
            }
        }

        return pairs;
    }

    /// <summary>Tells whether two boxes have more than an edge in common.</summary>
    internal static bool Overlaps(ChartRect a, ChartRect b)
    {
        const double Tolerance = 1e-6;
        return a.X < b.Right - Tolerance && b.X < a.Right - Tolerance && a.Y < b.Bottom - Tolerance && b.Y < a.Bottom - Tolerance;
    }

    /// <summary>Draws the labels.</summary>
    internal void Draw(ChartScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        foreach (PlacedDataLabel label in Labels)
        {
            scene.CancellationToken.ThrowIfCancellationRequested();
            if (label.Leader is { } leader)
            {
                scene.Paint(leader, label.LeaderStyle ?? label.Series.Labels!.LeaderLines!);
            }

            if (label.Callout is { } callout)
            {
                CalloutLabel.Draw(scene, callout, label.Text.Bounds, label.Text.Style, scene.CancellationToken);
            }

            if (label.Key is { } key)
            {
                label.Label.Key!.Draw(scene, key);
            }

            scene.Draw(label.Callout is null ? label.Text : label.Text with { Style = ChartElementStyle.None });
        }
    }
}
