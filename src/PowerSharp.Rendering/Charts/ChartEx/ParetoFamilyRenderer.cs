// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws the columns of a Pareto chart, and in a group of its own on the secondary axis the line of their running share (T17.20.03, FR-CHR-130). The line has no symbols, as in PowerPoint.</summary>
internal sealed class ParetoFamilyRenderer : BarFamilyRenderer
{
    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Group.Options is not ParetoLineOptions)
        {
            return base.Layout(context);
        }

        if (context.Group.Series.IsEmpty || GroupAxes.Create(context) is not { } axes)
        {
            return null;
        }

        ReadOnlySpan<double> shares = context.Group.Series[0].Values.Span;
        var path = new PathBuilder();
        for (int i = 0; i < shares.Length; i++)
        {
            Vector2 point = axes.ToPoint(axes.CategoryAt(i), axes.ValueAt(shares[i]));
            _ = i == 0 ? path.MoveTo(point) : path.LineTo(point);
        }

        return path.ToPath();
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Group.Options is ParetoLineOptions ? null : base.Locate(context);
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (group.Options is not ParetoLineOptions line)
        {
            base.Emit(scene, group, geometry, step);
        }
        else if (step == ChartDrawStep.Series && geometry is Path path)
        {
            scene.Paint(path, line.Line);
        }
    }
}
