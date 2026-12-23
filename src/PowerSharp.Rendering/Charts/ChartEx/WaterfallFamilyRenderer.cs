// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>The bars of a waterfall and the lines between them.</summary>
internal sealed record PlottedWaterfall(object Bars, Path? Connectors);

/// <summary>Draws waterfalls (T17.21.02): <see cref="ChartExLayoutAdapter"/> has added up the values.</summary>
internal sealed class WaterfallFamilyRenderer : BarFamilyRenderer
{
    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return base.Layout(context) is { } bars ? new PlottedWaterfall(bars, GetConnectors(context)) : null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (geometry is not PlottedWaterfall waterfall)
        {
            return;
        }

        base.Emit(scene, group, waterfall.Bars, step);
        if (step == ChartDrawStep.Series && waterfall.Connectors is { } connectors)
        {
            scene.Paint(connectors, ((BarGroupOptions)group.Options!).Connectors!);
        }
    }

    // A line starts at the end of a bar and ends where the next one does what it adds: at its start, and for a total at its end.
    private static Path? GetConnectors(ChartFamilyContext context)
    {
        if (context.Group.Options is not BarGroupOptions { Connectors: not null, Ends: { } ends } options || GroupAxes.Create(context) is not { } axes)
        {
            return null;
        }

        ReadOnlySpan<double> values = context.Group.Series[0].Values.Span;
        double half = new BarGeometry(axes.SlotLength, 1, options.GapWidth, options.Overlap).Width / 2;
        var path = new PathBuilder();
        int last = -1;
        for (int i = 0; i < ends.Length; i++)
        {
            // Over a blank the line goes on to the next bar.
            if (double.IsNaN(values[i]))
            {
                continue;
            }

            if (last >= 0)
            {
                bool isTotal = ends[i].Start != ends[last].End;
                _ = path.MoveTo(axes.ToPoint(axes.CategoryAt(last, half), axes.ValueAt(ends[last].End)))
                    .LineTo(axes.ToPoint(axes.CategoryAt(i, -half), axes.ValueAt(isTotal ? ends[i].End : ends[i].Start)));
            }

            last = i;
        }

        return path.ToPath();
    }
}
