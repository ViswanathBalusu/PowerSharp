// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Stands for region maps (T17.21.04, FR-CHR-138, FR-CHR-139). The borders that PowerPoint keeps in a file have no public description (D-037) and no others are fetched or bundled, so that
/// <see cref="ChartRenderer"/> draws the picture that the file has of the map. Without one there is the frame of the chart with a note in the place of the map.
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
        if (context.Group.Options is not ChartTextInput note || context.Layout.PlotInner is not { IsEmpty: false } plot)
        {
            return null;
        }

        ChartTextBlock text = context.Text.Measure(note, plot.Width);
        return new ChartPlacedText(text, new ChartRect(plot.CenterX - (text.TextWidth / 2), plot.CenterY - (text.TextHeight / 2), text.TextWidth, text.TextHeight), ChartElementStyle.None);
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (step == ChartDrawStep.Labels && geometry is ChartPlacedText note)
        {
            scene.Draw(note);
        }
    }
}