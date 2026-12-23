// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>The lines of a group with what is between them.</summary>
internal sealed record PlottedLines(ImmutableArray<PlottedLine> Lines, GroupAxes Axes, LineDecorations Decorations, LineGroupOptions Options)
{
    /// <summary>Gets the lines of a group whose points are at its categories.</summary>
    internal static PlottedLines? Create(ChartFamilyContext context)
    {
        if (Arrange(context) is not var (axes, options, ends))
        {
            return null;
        }

        bool isStacked = context.Group.Stacking != AxisStacking.None;
        ImmutableArray<PlottedSeries> series = context.Group.Series;
        ImmutableArray<PlottedLine> lines =
        [
            .. series.Select((item, i) => LineSeriesLayout.Create(
                item,
                ends[i].Length,
                axes.GetOrder(ends[i].Length),
                isStacked,
                item.Options is true,
                point => axes.ToPoint(axes.CategoryAt(point), axes.ValueAt(ends[i][point].End)))),
        ];
        return new PlottedLines(lines, axes, LineDecorations.Create(options, axes, ends), options);
    }

    /// <summary>Tells where the points are.</summary>
    internal static AxisPointLocator? Locate(ChartFamilyContext context)
    {
        return Arrange(context) is var (axes, _, ends) ? AxisPointLocator.OfPoints(context.Group, axes, ends) : null;
    }

    private static (GroupAxes Axes, LineGroupOptions Options, (double Start, double End)[][] Ends)? Arrange(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Group.Options is not LineGroupOptions options || GroupAxes.Create(context) is not { } axes)
        {
            return null;
        }

        // PowerPoint adds up no blanks: in stacked lines each is a 0, whatever the chart says about blanks.
        return (axes, options, BarStacking.Stack([.. context.Group.Series.Select(static item => item.Values)], context.Group.Stacking, 0, bySign: false, blanksAreZero: true));
    }

    /// <summary>Draws the series with a line, then what is between the series, then the symbols of the series without one, as PowerPoint does.</summary>
    internal void Draw(ChartScene scene)
    {
        foreach (PlottedLine line in Lines.Where(static line => line.HasLine))
        {
            LineSeriesLayout.Draw(scene, line, Axes);
        }

        Decorations.Draw(scene, Options);
        foreach (PlottedLine line in Lines.Where(static line => !line.HasLine))
        {
            LineSeriesLayout.Draw(scene, line, Axes);
        }
    }
}

/// <summary>Draws line charts (S17.11, RR-CHR-040 to RR-CHR-043).</summary>
internal sealed class LineFamilyRenderer : ChartFamilyRenderer
{
    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override bool ClipsItself => true;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return group is LineChartGroup lines ? LineGroupOptions.Take(lines.DropLines, lines.HighLowLines, lines.UpDownBars) : null;
    }

    /// <inheritdoc/>
    public override object? TakeSeries(ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return series.Smooth;
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        return PlottedLines.Create(context);
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        return PlottedLines.Locate(context);
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        if (step == ChartDrawStep.Series && geometry is PlottedLines lines)
        {
            lines.Draw(scene);
        }
    }
}
