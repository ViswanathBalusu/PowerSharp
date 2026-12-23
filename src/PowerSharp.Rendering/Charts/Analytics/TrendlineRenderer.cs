// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>A trendline at its place.</summary>
/// <param name="Line">The path.</param>
/// <param name="Style">Its format.</param>
/// <param name="Label">The label, or <see langword="null"/>.</param>
/// <param name="Index">The position in the trendlines of the series.</param>
/// <param name="Fit">The numbers.</param>
internal sealed record PlottedTrendline(Path Line, ChartElementStyle Style, ChartPlacedText? Label, int Index, FittedTrendline Fit)
{
    /// <summary>Gets the index of the series in its group.</summary>
    internal int Series { get; init; }
}

/// <summary>Draws trendlines and their labels (T17.18.04, FR-CHR-105, FR-CHR-108, RR-CHR-210), as measured in PowerPoint.</summary>
internal static class TrendlineRenderer
{
    /// <summary>The most points of a curve (spec 17 section 8.2).</summary>
    internal const int MaxSamples = 2_000;

    /// <summary>Fits and places the trendlines of a series.</summary>
    /// <param name="context">The group and the frame around it.</param>
    /// <param name="index">The index of the series in the group.</param>
    /// <param name="points">Where the points are.</param>
    /// <param name="failures">Counts the trendlines that cannot be computed (PS1703).</param>
    /// <param name="ct">Cancels the work.</param>
    internal static ImmutableArray<PlottedTrendline> Create(ChartFamilyContext context, int index, ChartPointLocator points, ref int failures, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(points);
        PlottedSeries series = context.Group.Series[index];
        if (series.Trendlines.IsDefaultOrEmpty || points.Axes is not { } axes)
        {
            return [];
        }

        var x = new List<double>();
        var y = new List<double>();
        for (int i = 0; i < series.Values.Length; i++)
        {
            // The window of a moving average counts the points without a value too.
            x.Add(points.GetX(index, i));
            y.Add(series.States[i] == ChartPointState.Value && points.GetPlace(index, i) is { } place ? place.Value : double.NaN);
        }

        double[] xs = [.. x];
        double[] ys = [.. y];
        ImmutableArray<PlottedTrendline>.Builder lines = ImmutableArray.CreateBuilder<PlottedTrendline>();
        for (int line = 0; line < series.Trendlines.Length; line++)
        {
            ct.ThrowIfCancellationRequested();
            TrendlineInput input = series.Trendlines[line];
            if (TrendlineMath.Fit(xs, ys, input.Spec) is not { } fit)
            {
                failures++;
                AddSkipped(context.Trace, series, line, input.Spec.Type, xs, ys);
                continue;
            }

            List<System.Numerics.Vector2> places = Sample(fit, axes, context.Layout.PlotInner, Math.Min(MaxSamples, context.Input.Limits.MaxTrendlineSamples));
            if (places.Count <= 1)
            {
                // All of the line is beyond the axes.
                lines.Add(new PlottedTrendline(Path.Empty, input.Style, null, line, fit) { Series = index });
            }
            else
            {
                // PowerPoint draws only the label of a curve that is level everywhere, but every straight line.
                var path = new PathBuilder();
                bool isLevelCurve = fit.Type is not (TrendlineType.Linear or TrendlineType.MovingAverage) && places.TrueForAll(place => axes.IsSwapped ? place.X == places[0].X : place.Y == places[0].Y);
                for (int i = 0; i < places.Count && !isLevelCurve; i++)
                {
                    _ = i == 0 ? path.MoveTo(places[0]) : path.LineTo(places[i]);
                }

                lines.Add(new PlottedTrendline(path.ToPath(), input.Style, input.Label is { } label ? PlaceLabel(context, label, fit, GetEnd(fit, axes)) : null, line, fit) { Series = index });
            }
        }

        return lines.ToImmutable();
    }

    /// <summary>Gets the points of a line: at most one point of the plot area apart for a curve, and evenly on a logarithmic axis too.</summary>
    internal static List<System.Numerics.Vector2> Sample(FittedTrendline fit, GroupAxes axes, ChartRect plot, int maxSamples = MaxSamples)
    {
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(axes);
        var places = new List<System.Numerics.Vector2>();
        if (fit.Evaluate is not { } evaluate)
        {
            foreach ((double x, double y) in fit.Points)
            {
                Add(x, y);
            }

            return places;
        }

        // Only a little of what is beyond the plot area is computed.
        (double least, double most) = axes.GetVisibleX();
        double margin = axes.HasLogarithmicX ? 0 : 0.05 * (most - least);
        (double start, double end) = (Math.Max(fit.Start, least - margin), Math.Min(fit.End, most + margin));
        if (!(start <= end))
        {
            return places;
        }

        bool isStraight = fit.Type == TrendlineType.Linear && !axes.HasLogarithmicX && !axes.HasLogarithmicValues;
        double length = Math.Abs(axes.PlaceOf(end) - axes.PlaceOf(start));
        int parts = isStraight ? 1 : (int)Math.Clamp(Math.Ceiling(double.IsNaN(length) ? 0 : length), 1, Math.Max(1, maxSamples - 1));
        double low = axes.HasLogarithmicX ? Primitives.Geometry.DeterministicMath.Log(start) : start;
        double high = axes.HasLogarithmicX ? Primitives.Geometry.DeterministicMath.Log(end) : end;
        for (int i = 0; i <= parts; i++)
        {
            double at = i == 0 ? start : i == parts ? end : axes.HasLogarithmicX ? Primitives.Geometry.DeterministicMath.Exp(low + ((high - low) * i / parts)) : low + ((high - low) * i / parts);
            Add(at, evaluate(at));
        }

        return places;

        void Add(double x, double y)
        {
            System.Numerics.Vector2 place = axes.ToPoint(axes.PlaceOf(x), axes.ValueAt(y));
            if (!float.IsNaN(place.X) && !float.IsNaN(place.Y))
            {
                places.Add(place);
            }
        }
    }

    private static ChartPlace GetEnd(FittedTrendline fit, GroupAxes axes)
    {
        (double x, double y) = fit.Evaluate is { } evaluate ? (fit.End, evaluate(fit.End)) : fit.Points[^1];
        System.Numerics.Vector2 end = axes.ToPoint(axes.PlaceOf(x), axes.ValueAt(y));
        return new ChartPlace(end.X, end.Y);
    }

    // The label ends before the end of the line, with its middle at the height of the line, inside the plot area and below the same gap at its top.
    private static ChartPlacedText? PlaceLabel(ChartFamilyContext context, TrendlineLabelInput label, FittedTrendline fit, ChartPlace end)
    {
        ChartTextInput input;
        if (label.Own is { } own)
        {
            input = new ChartTextInput(own, label.Text);
        }
        else
        {
            var formatter = new TrendlineLabelFormatter(label.FormatCode, context.Parameters.Layout.TrendlineNumberLength);
            var lines = new List<IReadOnlyList<TrendlineTextRun>>();
            if (fit.Type != TrendlineType.MovingAverage && label.ShowsEquation)
            {
                lines.Add(formatter.GetEquation(fit));
            }

            if (fit.Type != TrendlineType.MovingAverage && label.ShowsRSquared)
            {
                lines.Add(formatter.GetRSquared(fit));
            }

            if (lines.Count == 0)
            {
                return null;
            }

            input = new ChartTextInput(TrendlineLabelFormatter.CreateBody(lines), label.Text);
        }

        ChartTextBlock block = context.Text.Measure(input);
        (double width, double height) = block.GetBox(DataLabelPlacer.SidePadding, DataLabelPlacer.VerticalPadding);
        double gap = context.Parameters.Layout.TrendlineLabelGap;
        ChartRect plot = context.Layout.PlotInner;
        double middle = double.IsNaN(end.Y) ? plot.CenterY : end.Y;
        double top = Math.Max(plot.Y + gap, Math.Min(middle - (height / 2), plot.Bottom - height));
        ChartRect box = DataLabelPlacer.Clamp(new ChartRect((double.IsNaN(end.X) ? plot.Right : end.X) - gap - width, top, width, height), context.Layout.Area);
        if (label.Layout is { } layout)
        {
            box = DataLabelPlacer.Clamp(ManualLayoutEvaluator.Evaluate(layout, ChartLayoutElement.TrendlineLabel, box, context.Layout.Area).Rect, context.Layout.Area);
        }

        return new ChartPlacedText(block, box, label.Style);
    }

    private static void AddSkipped(ChartLayoutTrace? trace, PlottedSeries series, int line, TrendlineType type, double[] x, double[] y)
    {
        if (trace is null)
        {
            return;
        }

        int points = 0;
        int offending = 0;
        for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
        {
            if (double.IsFinite(x[i]) && double.IsFinite(y[i]))
            {
                points++;
                offending += (type is TrendlineType.Logarithmic or TrendlineType.Power && x[i] <= 0) || (type is TrendlineType.Exponential or TrendlineType.Power && y[i] <= 0) ? 1 : 0;
            }
        }

        trace.Add(
            ChartDecisionKind.TrendlineSkipped,
            [RefStep.WithIndex(RefStepKind.Series, series.Position), RefStep.WithIndex(RefStepKind.Trendline, line)],
            offending > 0 ? "The type of the trendline needs positive numbers." : "The type of the trendline cannot be computed from so few or such points.",
            ("points", points),
            ("offending", offending));
    }
}
