// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws sunbursts (T17.19.05, spec 17 section 6.11.2): a ring for each level, the top one inside, from 12 o'clock on with the largest node first.</summary>
internal sealed class SunburstFamilyRenderer : ChartFamilyRenderer
{
    // The space between a text and the edges of its ring, both sides together.
    private const double LabelPadding = 6;

    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Square;

    /// <inheritdoc/>
    public override bool ClipsItself => true;

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Group is not { Series: [var series, ..], Options: HierarchyOptions { Tree: var tree } } || context.Layout.PlotInner is not { IsEmpty: false } plot)
        {
            return null;
        }

        ImmutableArray<PieSlice> slices = Divide(tree, plot, Math.Max(0, context.Parameters.Geometry.SunburstHoleRings));
        (ImmutableArray<ChartPlacedText> labels, ImmutableArray<int> nodes) = GetLabels(context, series, tree, slices);
        return new PlottedHierarchy(slices, [], [], labels, nodes);
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (geometry is not PlottedHierarchy sunburst)
        {
            return;
        }

        if (step == ChartDrawStep.Series)
        {
            scene.DrawShapes(shapes => PieGeometry.Draw(shapes, group.Series[0], sunburst.Slices));
        }
        else if (step == ChartDrawStep.Labels)
        {
            sunburst.DrawLabels(scene);
        }
    }

    /// <summary>Gets the ring segment of each node with a size; a parent comes before what is below it.</summary>
    internal static ImmutableArray<PieSlice> Divide(ChartHierarchy tree, ChartRect plot, double holeRings)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ImmutableArray<PieSlice>.Builder slices = ImmutableArray.CreateBuilder<PieSlice>();
        double ring = Math.Min(plot.Width, plot.Height) / 2 / (tree.Depth + holeRings);
        var open = new Stack<(int Node, double Start, double Sweep)>();
        open.Push((-1, -Math.PI / 2, Math.Tau));
        while (open.TryPop(out (int Node, double Start, double Sweep) parent))
        {
            ReadOnlySpan<int> children = tree.GetChildren(parent.Node);
            double total = 0;
            foreach (int child in children)
            {
                total += tree.GetSize(child);
            }

            double sum = 0;
            foreach (int child in children)
            {
                double start = sum / total;
                sum += tree.GetSize(child);
                double sweep = ((sum / total) - start) * parent.Sweep;
                double inner = ring * (tree.Nodes[child].Depth - 1 + holeRings);
                slices.Add(new PieSlice(child, plot.CenterX, plot.CenterY, inner, inner + ring, parent.Start + (start * parent.Sweep), sweep));
                open.Push((child, parent.Start + (start * parent.Sweep), sweep));
            }
        }

        return slices.ToImmutable();
    }

    // A text runs from the middle outwards or back, so that it is never upside down, and is left out where its segment is too narrow.
    private static (ImmutableArray<ChartPlacedText> Labels, ImmutableArray<int> Nodes) GetLabels(ChartFamilyContext context, PlottedSeries series, ChartHierarchy tree, ImmutableArray<PieSlice> slices)
    {
        ImmutableArray<ChartPlacedText>.Builder labels = ImmutableArray.CreateBuilder<ChartPlacedText>();
        ImmutableArray<int>.Builder nodes = ImmutableArray.CreateBuilder<int>();
        Dictionary<int, DataLabelInput> inputs = PlottedHierarchy.GetInputs(series);
        foreach (PieSlice slice in slices)
        {
            if (!inputs.TryGetValue(slice.Point, out DataLabelInput? label))
            {
                continue;
            }

            double radius = (slice.Hole + slice.Radius) / 2;
            double degrees = Math.IEEERemainder(slice.Middle * 180 / Math.PI, 180);
            double width = slice.Radius - slice.Hole - LabelPadding;
            double height = Math.Min(slice.Sweep, Math.PI) * radius;
            ChartTextBlock? text = width <= 0 || context.Text.IsTooHigh(label.Text, height) ? null : context.Text.Measure(label.Text, width, degrees);
            if (text is null || text.TextWidth > width || text.TextHeight > height)
            {
                context.Trace?.AddHidden(series, tree.Nodes[slice.Point].Row, "The text does not fit into its segment.", ("room", width), ("height", height));
            }
            else
            {
                System.Numerics.Vector2 middle = slice.PointAt(slice.Middle, radius);
                labels.Add(new ChartPlacedText(text, new ChartRect(middle.X - (text.Width / 2), middle.Y - (text.Height / 2), text.Width, text.Height), label.Style));
                nodes.Add(slice.Point);
            }
        }

        return (labels.ToImmutable(), nodes.ToImmutable());
    }
}
