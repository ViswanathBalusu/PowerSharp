// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Lint;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Charts;

/// <summary>How readable a chart is.</summary>
/// <param name="Score">From 0 to 100; higher is more readable.</param>
/// <param name="Factors">What was measured, always all factors in the same order.</param>
public sealed record ChartReadabilityScore(int Score, IReadOnlyList<ReadabilityFactor> Factors);

/// <summary>One of the things that make a chart harder to read.</summary>
/// <param name="Name">The name, for example <c>labelOverlap</c>. The names do not change between releases.</param>
/// <param name="Measured">What was measured: a share from 0 to 1, for <c>labelRotation</c> an angle in degrees, and for <c>colorDistinctness</c>, <c>smallText</c> and <c>textContrast</c> 1 when the chart fails and 0 when not.</param>
/// <param name="Penalty">What it takes from the score of 100.</param>
public sealed record ReadabilityFactor(string Name, double Measured, double Penalty);

/// <summary>Scores how readable a chart is as it is drawn (T17.32.03, FR-CHR-200, spec 17 section 6.16).</summary>
public static class ChartReadability
{
    internal const string LabelOverlap = "labelOverlap";
    internal const string HiddenCategoryLabels = "hiddenCategoryLabels";
    internal const string LabelRotation = "labelRotation";
    internal const string LegendTruncation = "legendTruncation";
    internal const string ColorDistinctness = "colorDistinctness";
    internal const string SmallText = "smallText";
    internal const string TextContrast = "textContrast";
    internal const string PlotAreaFraction = "plotAreaFraction";

    private const double SmallPlotArea = 0.3;

    // Sizes have two decimals in files, as for PSL1706.
    private const double SizeTolerance = 0.05;

    /// <summary>Scores a chart. Equal layouts have equal scores.</summary>
    /// <param name="layout">
    /// The layout, with its points and labels: what a layout without them leaves out counts as good. A text whose background is not one color, for example a picture, is not judged by its contrast.
    /// </param>
    /// <param name="options">The thresholds, or <see langword="null"/> for the defaults.</param>
    /// <returns>The score with what it is made of.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <example><code>ChartReadabilityScore score = ChartReadability.Evaluate(chart.GetActualLayout());
    /// ReadabilityFactor worst = score.Factors.MaxBy(factor => factor.Penalty)!;</code></example>
    public static ChartReadabilityScore Evaluate(ChartLayout layout, ChartReadabilityOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        options ??= ChartReadabilityOptions.Default;
        ChartRun run = layout.Run!;
        double overlaps = GetOverlaps(layout);
        (double hidden, double rotation) = GetCategoryLabels(layout, run.Input);
        double truncated = layout.Legend is { TruncatedEntryCount: > 0 and var cut } legend ? (double)cut / (cut + legend.Entries.Count) : 0;
        double colors = HasSimilarColors(layout, run, options) ? 1 : 0;
        (bool isSmall, bool isPale) = new TextCheck(layout, run, options).Run();
        double plot = GetPlotShare(layout, run.Input);
        ReadabilityFactor[] factors =
        [
            new(LabelOverlap, overlaps, 25 * overlaps),
            new(HiddenCategoryLabels, hidden, 20 * hidden),
            new(LabelRotation, rotation, Math.Min(10, Math.Abs(rotation) / 9)),
            new(LegendTruncation, truncated, 15 * truncated),
            new(ColorDistinctness, colors, 15 * colors),
            new(SmallText, isSmall ? 1 : 0, isSmall ? 10 : 0),
            new(TextContrast, isPale ? 1 : 0, isPale ? 10 : 0),
            new(PlotAreaFraction, plot, 10 * Math.Max(0, (SmallPlotArea - plot) / SmallPlotArea)),
        ];
        return new ChartReadabilityScore((int)Math.Round(Math.Clamp(100 - factors.Sum(static factor => factor.Penalty), 0, 100), MidpointRounding.AwayFromZero), Array.AsReadOnly(factors));
    }

    private static double GetOverlaps(ChartLayout layout)
    {
        (int drawn, int overlapping) = (0, 0);
        foreach (SeriesLayout series in layout.Series)
        {
            foreach (DataPointLayout point in series.Points)
            {
                if (point.Label is { } label)
                {
                    drawn++;
                    overlapping += label.Overlaps ? 1 : 0;
                }
            }
        }

        return drawn == 0 ? 0 : (double)overlapping / drawn;
    }

    // A rotation that the file declares is meant.
    private static (double Hidden, double Rotation) GetCategoryLabels(ChartLayout layout, ChartRenderInput input)
    {
        (int all, int hidden, double rotation) = (0, 0, 0);
        foreach (AxisLayout axis in layout.Axes)
        {
            if (axis.Role is not (AxisRole.PrimaryCategory or AxisRole.SecondaryCategory) || axis.TickLabels.Count == 0 || input.FindAxis(axis.Role) is not { Kind: AxisKind.Category } source)
            {
                continue;
            }

            hidden += axis.HiddenTickLabelCount;
            all += axis.HiddenTickLabelCount + axis.TickLabels.Count(static label => label.Level == 0);
            if (source.Text.Rotation is null && Math.Abs(axis.TickLabelRotation.Degrees) > Math.Abs(rotation))
            {
                rotation = axis.TickLabelRotation.Degrees;
            }
        }

        return (all == 0 ? 0 : (double)hidden / all, rotation);
    }

    private static bool HasSimilarColors(ChartLayout layout, ChartRun run, ChartReadabilityOptions options)
    {
        if (run.Theme is not { } theme)
        {
            return false;
        }

        var looks = new List<ChartColorLook>();
        foreach ((_, _, ChartKeyColor key) in ChartColorLook.GetKeys(run.Input, layout).Take(ChartColorLook.MaxItems))
        {
            if (theme.Resolve(key.Color) is not { A: > 0 } color)
            {
                continue;
            }

            var look = ChartColorLook.Of(color);
            if (looks.Exists(other => other.CompareTo(look).IsTooSmall(options.MinColorDifference, options.MinSimulatedColorDifference)))
            {
                return true;
            }

            looks.Add(look);
        }

        return false;
    }

    // A chart that is not drawn has no plot area that could be too small.
    private static double GetPlotShare(ChartLayout layout, ChartRenderInput input)
    {
        double all = layout.ChartArea.Width.ToPoints() * layout.ChartArea.Height.ToPoints();
        return all <= 0 || !input.IsDrawn ? 1 : layout.PlotAreaInner.Width.ToPoints() * layout.PlotAreaInner.Height.ToPoints() / all;
    }

    /// <summary>Looks for a text that is too small or too pale. Most texts share a style, which is looked at once for each background.</summary>
    private sealed class TextCheck(ChartLayout layout, ChartRun run, ChartReadabilityOptions options)
    {
        private readonly EffectiveTheme? _theme = run.Theme;
        private readonly HashSet<(ChartTextStyle, ColorF?)> _known = [];
        private bool _isSmall;
        private bool _isPale;

        internal (bool IsSmall, bool IsPale) Run()
        {
            ChartRenderInput input = run.Input;
            ColorF? chart = GetBackground(run.Background, input.ChartArea);
            ColorF? plot = GetBackground(chart, input.PlotArea);
            if (layout.Title is not null && input.Title is { } title)
            {
                Check(title.Text, GetBackground(title.IsOverlay ? plot : chart, title.Style));
            }

            foreach (AxisLayout axis in layout.Axes)
            {
                if (input.FindAxis(axis.Role) is not { } source)
                {
                    continue;
                }

                if (axis.TickLabels.Count > 0)
                {
                    Check(source.Text, chart);
                }

                if (axis.Title is not null && source.Title is { } name)
                {
                    Check(name.Text, GetBackground(chart, name.Style));
                }
            }

            if (layout.Legend is { Entries.Count: > 0 } && input.Legend is { } legend)
            {
                Check(legend.Text, GetBackground(chart, legend.Style));
            }

            if (layout.DataTable is not null && input.DataTable is { } table)
            {
                Check(table.Text, chart);
            }

            CheckLabels(chart, plot);
            return (_isSmall, _isPale);
        }

        private void CheckLabels(ColorF? chart, ColorF? plot)
        {
            foreach (PlottedSeries series in run.Input.Groups.SelectMany(static group => group.Series))
            {
                if (series.Labels is not { } labels)
                {
                    continue;
                }

                IReadOnlyList<DataPointLayout> points = layout.Series[series.Position].Points;
                int at = 0;
                foreach (DataLabelInput label in labels.Labels)
                {
                    // Both are in the order of the points, except for a few kinds that sort them.
                    while (at < points.Count && points[at].PointIndex < label.Point)
                    {
                        at++;
                    }

                    if (_isSmall && _isPale)
                    {
                        return;
                    }

                    if (at < points.Count && points[at] is { Label: { } drawn } point && point.PointIndex == label.Point)
                    {
                        Check(label.Text, GetBackground(GetBehind(series, point, drawn, chart, plot), label.Style));
                    }
                }
            }
        }

        // A label in a bar or slice has its fill behind it. Beside a pie is the chart, as the plot area of a pie is seldom filled.
        private ColorF? GetBehind(PlottedSeries series, DataPointLayout point, DataLabelLayout label, ColorF? chart, ColorF? plot)
        {
            if (point.Kind is PointGeometryKind.Tile or PointGeometryKind.RingSegment || label.EffectivePosition is null or DataLabelPosition.BestFit || label.IsManual)
            {
                return null;
            }

            bool isInside = label.EffectivePosition is DataLabelPosition.Center or DataLabelPosition.InsideEnd or DataLabelPosition.InsideBase;
            if (isInside && point.Kind is PointGeometryKind.Bar or PointGeometryKind.Slice or PointGeometryKind.Funnel or PointGeometryKind.Bubble)
            {
                return GetBackground(null, ChartFormatCache.Resolve(series, point.PointIndex).Style);
            }

            return point.Kind == PointGeometryKind.Slice ? chart : plot;
        }

        // What is seen behind an element: its fill when that is one color without transparency, and what is behind it when it has none.
        private ColorF? GetBackground(ColorF? behind, ChartElementStyle style)
        {
            return style.Fill is null or NoFill ? behind : _theme is { } theme && ChartColors.GetSolid(style.Fill) is { } color && theme.Resolve(color) is { A: >= 1 } solid ? solid : null;
        }

        private void Check(ChartTextInput text, ColorF? background)
        {
            if (!text.IsRich)
            {
                Check(text.Style, background);
                return;
            }

            foreach ((double size, bool isBold, Fill color) in text.GetFormats())
            {
                Check(size, isBold, color, background);
            }
        }

        private void Check(ChartTextStyle style, ColorF? background)
        {
            if (_known.Add((style, background)))
            {
                Check(style.Size, style.IsBold, style.Color, background);
            }
        }

        private void Check(double size, bool isBold, Fill color, ColorF? background)
        {
            double shown = size * run.Scale;
            _isSmall |= shown < options.MinTextSize - SizeTolerance;
            if (background is { } behind && _theme is { } theme && LayoutMeasurement.ColorOf(color, theme) is { } front)
            {
                _isPale |= ContrastFixSuggester.Ratio(front, behind) < (shown >= 18 || (isBold && shown >= 14) ? options.MinLargeTextContrast : options.MinTextContrast);
            }
        }
    }
}
