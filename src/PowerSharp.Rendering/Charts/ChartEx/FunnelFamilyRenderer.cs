// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws funnels (T17.21.03, spec 17 section 6.11.6): a bar in the middle for each category, the first one on top.</summary>
internal sealed class FunnelFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (GetBars(context) is not { } bars)
        {
            return null;
        }

        return ImmutableArray.Create(new PlottedBars(context.Group.Series[0], bars, null));
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return GetBars(context) is { } bars ? new FunnelLocator(bars) : null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (step == ChartDrawStep.Series && geometry is ImmutableArray<PlottedBars> series)
        {
            scene.DrawShapes(shapes => BarFamilyRenderer.Draw(shapes, series[0]));
        }
    }

    private static ImmutableArray<PlottedBar>? GetBars(ChartFamilyContext context)
    {
        if (context.Group is not { Series: [var series, ..], Options: ExtendedGapOptions options } || context.Layout.PlotInner is not { IsEmpty: false } plot)
        {
            return null;
        }

        ReadOnlySpan<double> values = series.Values.Span;
        double largest = 0;
        foreach (double value in values)
        {
            largest = double.IsNaN(value) ? largest : Math.Max(largest, value);
        }

        double slot = plot.Height / Math.Max(1, values.Length);
        double height = new BarGeometry(slot, 1, options.GapWidth, 0).Width;
        ImmutableArray<PlottedBar>.Builder bars = ImmutableArray.CreateBuilder<PlottedBar>();
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] > 0)
            {
                double width = plot.Width * (values[i] / largest);
                bars.Add(new PlottedBar(i, new ChartRect(plot.CenterX - (width / 2), plot.Y + ((i + 0.5) * slot) - (height / 2), width, height), false));
            }
        }

        return bars.ToImmutable();
    }

    // PowerPoint puts the labels in the middle, whatever position the file asks for.
    private sealed class FunnelLocator(ImmutableArray<PlottedBar> bars) : ChartPointLocator
    {
        internal override DataLabelAnchor? GetAnchor(int series, int point)
        {
            int low = 0;
            int high = bars.Length - 1;
            while (low <= high)
            {
                int middle = (low + high) / 2;
                if (bars[middle].Point == point)
                {
                    var center = new ChartPlace(bars[middle].Bounds.CenterX, bars[middle].Bounds.CenterY);
                    return new FixedLabelAnchor(center, center, false);
                }

                (low, high) = bars[middle].Point < point ? (middle + 1, high) : (low, middle - 1);
            }

            return null;
        }
    }
}
