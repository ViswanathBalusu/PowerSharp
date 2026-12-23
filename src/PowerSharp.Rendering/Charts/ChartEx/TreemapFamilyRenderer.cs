// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws treemaps (T17.19.03, spec 17 section 6.11.1).</summary>
internal sealed class TreemapFamilyRenderer : ChartFamilyRenderer
{
    // A banner has the color of no branch: PowerPoint was seen to draw a gray box with a thin line in the color of the text.
    private static readonly ChartElementStyle s_banner = new(
        Fill.Solid(ColorSpec.FromScheme(SchemeColor.Background1).AddTransform(ColorTransform.LuminanceModulation(Ratio.FromPercent(85)))),
        new LineProperties(Length.FromPoints(0.75), fill: Fill.Solid(ColorSpec.FromScheme(SchemeColor.Text1))));

    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Whole;

    /// <inheritdoc/>
    public override bool ClipsItself => true;

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Group is not { Series: [var series, ..], Options: HierarchyOptions options } || context.Layout.PlotInner is not { IsEmpty: false } plot)
        {
            return null;
        }

        double padding = context.Parameters.Geometry.TreemapBannerPadding;
        Dictionary<int, DataLabelInput> inputs = PlottedHierarchy.GetInputs(series);
        ImmutableArray<TreemapTile>.Builder tiles = ImmutableArray.CreateBuilder<TreemapTile>();
        ImmutableArray<TreemapTile>.Builder banners = ImmutableArray.CreateBuilder<TreemapTile>();
        ImmutableArray<ChartPlacedText>.Builder labels = ImmutableArray.CreateBuilder<ChartPlacedText>();
        ImmutableArray<int>.Builder nodes = ImmutableArray.CreateBuilder<int>();
        var open = new Stack<TreemapTile>();
        open.Push(new TreemapTile(-1, plot));
        while (open.TryPop(out TreemapTile tile))
        {
            ReadOnlySpan<int> children = options.Tree.GetChildren(tile.Node);
            DataLabelInput? label = inputs.GetValueOrDefault(tile.Node);
            if (children.IsEmpty)
            {
                if (tile.Node >= 0)
                {
                    tiles.Add(tile);
                    Place(label, tile.Bounds, tile.Node, isAtTop: false);
                }

                continue;
            }

            ChartRect space = tile.Bounds;
            if (label is not null)
            {
                double height = context.Text.Measure(label.Text).LineHeight + (2 * padding);
                if (options.ParentLabels == ParentLabelLayout.Banner && height < space.Height)
                {
                    ChartRect banner = space with { Height = height };
                    banners.Add(tile with { Bounds = banner });
                    Place(label, banner, tile.Node, isAtTop: true);
                    space = ChartRect.FromEdges(space.X, banner.Bottom, space.Right, space.Bottom);
                }
                else
                {
                    Place(label, space, tile.Node, isAtTop: true);
                }
            }

            Push(open, options.Tree, children, space);
        }

        return new PlottedHierarchy([], tiles.ToImmutable(), banners.ToImmutable(), labels.ToImmutable(), nodes.ToImmutable());

        // A text breaks at the edge of its tile, and is left out where not even its lines fit.
        void Place(DataLabelInput? label, ChartRect bounds, int node, bool isAtTop)
        {
            if (label is null)
            {
                return;
            }

            double width = bounds.Width - (2 * padding);
            ChartTextBlock? text = width <= 0 || context.Text.IsTooHigh(label.Text, bounds.Height - padding) ? null : context.Text.Measure(label.Text, width);
            if (text is null || text.TextWidth > width || text.TextHeight > bounds.Height - padding)
            {
                context.Trace?.AddHidden(series, options.Tree.Nodes[node].Row, "The text does not fit into its tile.", ("room", width), ("height", bounds.Height - padding));
            }
            else
            {
                double y = isAtTop ? bounds.Y + padding : bounds.Bottom - padding - text.TextHeight;
                labels.Add(new ChartPlacedText(text, new ChartRect(bounds.X + padding, y, text.TextWidth, text.TextHeight), label.Style));
                nodes.Add(node);
            }
        }
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (geometry is not PlottedHierarchy treemap)
        {
            return;
        }

        if (step == ChartDrawStep.Series)
        {
            scene.DrawShapes(shapes =>
            {
                // The lines of the tiles lie over the lower edge of the banners.
                foreach (TreemapTile banner in treemap.Banners)
                {
                    shapes.Paint(ChartAreaLayout.GetOutline(banner.Bounds), s_banner);
                }

                foreach (TreemapTile tile in treemap.Tiles)
                {
                    scene.CancellationToken.ThrowIfCancellationRequested();
                    shapes.Paint(ChartAreaLayout.GetOutline(tile.Bounds), shapes.Formats.Get(group.Series[0], tile.Node).Style);
                }
            });
        }
        else if (step == ChartDrawStep.Labels)
        {
            treemap.DrawLabels(scene);
        }
    }

    // The first child is on top of the stack, so that the tiles are drawn in the order of their sizes.
    private static void Push(Stack<TreemapTile> open, ChartHierarchy tree, ReadOnlySpan<int> children, ChartRect space)
    {
        double[] sizes = new double[children.Length];
        for (int i = 0; i < sizes.Length; i++)
        {
            sizes[i] = tree.GetSize(children[i]);
        }

        var places = new RectD[sizes.Length];
        Squarifier.Divide(sizes, new RectD(space.X, space.Y, space.Width, space.Height), places);
        for (int i = places.Length - 1; i >= 0; i--)
        {
            open.Push(new TreemapTile(children[i], new ChartRect(places[i].X, places[i].Y, places[i].Width, places[i].Height)));
        }
    }
}
