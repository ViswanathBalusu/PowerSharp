// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Draws region maps from the outlines that the file has in readable form (T17.21.04, T17.21.05, FR-CHR-138 to FR-CHR-140). The other form has no public description (D-037) and no outlines are fetched or
/// bundled, so that <see cref="ChartRenderer"/> draws the picture that the file has of such a map. Without one there is the frame of the chart with a note in the place of the map.
/// </summary>
internal sealed class RegionMapFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Whole;

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Layout.PlotInner is not { IsEmpty: false } plot)
        {
            return null;
        }

        if (context.Group.Options is RegionMapOptions options)
        {
            ImmutableArray<PlottedRegion> regions = RegionMapGeometry.LayOut(options, plot);
            return new PlottedRegionMap(regions, GetNames(context, options, regions));
        }

        if (context.Group.Options is not ChartTextInput note)
        {
            return null;
        }

        ChartTextBlock text = context.Text.Measure(note, plot.Width);
        return Center(text, new ChartPlace(plot.CenterX, plot.CenterY));
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Group.Options is RegionMapOptions options && context.Layout.PlotInner is { IsEmpty: false } plot ? new RegionLocator(RegionMapGeometry.LayOut(options, plot)) : null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (step == ChartDrawStep.Series && geometry is PlottedRegionMap map)
        {
            scene.DrawShapes(shapes =>
            {
                foreach (PlottedRegion region in map.Regions)
                {
                    shapes.CancellationToken.ThrowIfCancellationRequested();
                    shapes.Paint(region.Path, region.Input.Style, FillRule.EvenOdd);
                }
            });
        }
        else if (step == ChartDrawStep.Labels)
        {
            foreach (ChartPlacedText name in geometry is PlottedRegionMap { Names: var names } ? names : geometry is ChartPlacedText note ? [note] : [])
            {
                scene.Draw(name);
            }
        }
    }

    private static ChartPlacedText Center(ChartTextBlock text, ChartPlace middle)
    {
        return new ChartPlacedText(text, new ChartRect(middle.X - (text.TextWidth / 2), middle.Y - (text.TextHeight / 2), text.TextWidth, text.TextHeight), ChartElementStyle.None);
    }

    private static ImmutableArray<ChartPlacedText> GetNames(ChartFamilyContext context, RegionMapOptions options, ImmutableArray<PlottedRegion> regions)
    {
        ImmutableArray<ChartPlacedText>.Builder names = ImmutableArray.CreateBuilder<ChartPlacedText>();
        foreach (PlottedRegion region in regions)
        {
            if (region.Input.Name is not { } name)
            {
                continue;
            }

            ChartPlacedText text = Center(context.Text.Measure(name), region.Middle);
            if (options.ShowsAllNames || RegionMapGeometry.Contains(region.Outline, text.Bounds))
            {
                names.Add(text);
            }
            else if (region.Input.Point >= 0)
            {
                context.Trace?.AddHidden(context.Group.Series[0], region.Input.Point, "The name does not fit into its region.", ("room", ChartPointShape.Of(region.Outline).Bounds.Width), ("height", ChartPointShape.Of(region.Outline).Bounds.Height));
            }
        }

        return names.ToImmutable();
    }

    private sealed class RegionLocator : ChartPointLocator
    {
        private readonly Dictionary<int, PlottedRegion> _regions = [];

        internal RegionLocator(ImmutableArray<PlottedRegion> regions)
        {
            foreach (PlottedRegion region in regions)
            {
                if (region.Input.Point >= 0)
                {
                    _regions.Add(region.Input.Point, region);
                }
            }

            Shapes = (_, point) => _regions.TryGetValue(point, out PlottedRegion? region) ? ChartPointShape.Of(region.Outline) : null;
        }

        internal override DataLabelAnchor? GetAnchor(int series, int point)
        {
            return _regions.TryGetValue(point, out PlottedRegion? region) ? new FixedLabelAnchor(region.Middle, region.Middle, false) : null;
        }
    }
}
