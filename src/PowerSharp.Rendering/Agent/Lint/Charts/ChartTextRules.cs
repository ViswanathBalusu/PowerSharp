// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Lint.Charts;

/// <summary>The texts of one element of a chart, for example the labels of an axis.</summary>
/// <param name="Ref">The element.</param>
/// <param name="Target">What <c>setChartText</c> formats.</param>
/// <param name="Texts">The texts as they are drawn, with their boxes.</param>
internal sealed record ChartTextPart(ElementRef Ref, ElementRef Target, IReadOnlyList<(ChartTextInput Input, ChartBox Bounds)> Texts)
{
    /// <summary>Gets the parts of a chart that have text.</summary>
    internal static IEnumerable<ChartTextPart> Find(ChartLintContext chart)
    {
        (ChartRenderInput input, ChartLayout layout) = (chart.Input, chart.Layout);
        if (input.Title is { } title && layout.Title is { } drawn)
        {
            yield return Of(chart.At(RefStep.Create(RefStepKind.Title)), [(title.Text, drawn.Bounds)]);
        }

        foreach (AxisLayout axis in layout.Axes)
        {
            if (input.FindAxis(axis.Role) is not { } source)
            {
                continue;
            }

            if (axis.TickLabels.Count > 0)
            {
                yield return Of(chart.At(axis.Role), [.. axis.TickLabels.Select(tick => (new ChartTextInput(tick.Text, source.Text), tick.Bounds))]);
            }

            if (source.Title is { } name && axis.Title is { } shown)
            {
                yield return Of(chart.At(axis.Role).Append(RefStep.Create(RefStepKind.Title)), [(name.Text, shown.Bounds)]);
            }
        }

        if (input.Legend is { } legend && layout.Legend is { Entries.Count: > 0 } entries)
        {
            yield return Of(chart.At(RefStep.Create(RefStepKind.Legend)), [.. entries.Entries.Select(entry => (new ChartTextInput(entry.Text.Text, legend.Text), entry.Text.Bounds))]);
        }

        if (input.DataTable is { } table && layout.DataTable is { } box)
        {
            yield return Of(chart.At(RefStep.Create(RefStepKind.DataTable)), [(new ChartTextInput("0", table.Text), box)]);
        }

        foreach (PlottedSeries series in input.Groups.SelectMany(static group => group.Series).Where(static series => series.Labels is not null).OrderBy(static series => series.Position))
        {
            var texts = series.Labels!.Labels.ToDictionary(static label => label.Point, static label => label.Text);
            (ChartTextInput, ChartBox)[] labels =
            [
                .. layout.Series[series.Position].Points.Where(point => point.Label is not null && texts.ContainsKey(point.PointIndex)).Select(point => (texts[point.PointIndex], point.Label!.Text.Bounds)),
            ];
            if (labels.Length > 0)
            {
                ElementRef target = chart.AtSeries(series.Position);
                yield return new ChartTextPart(target.Append(RefStep.Create(RefStepKind.DataLabels)), target, labels);
            }
        }
    }

    /// <summary>Gets the formats of a text: those of its runs, or its only one.</summary>
    internal static IEnumerable<(double Size, bool IsBold, Fill Color)> GetFormats(ChartTextInput text)
    {
        if (!text.IsRich)
        {
            return [(text.Style.Size, text.Style.IsBold, text.Style.Color)];
        }

        return text.CreateBody(wraps: false).Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>().Where(static run => !string.IsNullOrWhiteSpace(run.Text))
            .Select(static run => (run.Properties.Size!.Value.ToPoints(), run.Properties.Bold == true, run.Properties.Fill!));
    }

    private static ChartTextPart Of(ElementRef reference, IReadOnlyList<(ChartTextInput, ChartBox)> texts)
    {
        return new ChartTextPart(reference, reference, texts);
    }
}

/// <summary>PSL1706: text of a chart that is too small on the slide (T17.25.04).</summary>
internal sealed class SmallChartTextRule(ILayoutMeasurement measurement) : ChartLayoutRule(
    "PSL1706", measurement, new LintThreshold(Minimum, ChartLintContext.SmallestSize, 1, 400, "The smallest font size, in points, that is not reported."))
{
    private const string Minimum = "minChartTextSize";

    // Sizes have two decimals in files, and a scale makes no more of them.
    private const double Tolerance = 0.05;

    protected override void Check(ChartLintContext chart)
    {
        double minimum = chart.Lint.GetThreshold(Minimum);
        double scale = chart.GetScale();
        foreach (ChartTextPart part in ChartTextPart.Find(chart))
        {
            double size = part.Texts.SelectMany(static text => ChartTextPart.GetFormats(text.Input)).Select(static format => format.Size).DefaultIfEmpty(double.MaxValue).Min() * scale;
            if (size < minimum - Tolerance)
            {
                chart.Report(
                    part.Ref,
                    "The text is {size} points high.",
                    [new LintValue("size", Round(size))],
                    new SetChartTextOperation { Target = part.Target.ToString(), FontSize = Math.Min(400, Math.Ceiling(minimum / scale * 10) / 10) });
            }
        }
    }
}

/// <summary>PSL1707: text of a chart with less contrast than WCAG 2.2 AA asks for (T17.25.04, WCAG 1.4.3).</summary>
internal sealed class ChartTextContrastRule(ILayoutMeasurement measurement) : ChartLayoutRule(
    "PSL1707",
    measurement,
    new LintThreshold(Normal, 4.5, 1, 21, "The contrast ratio that text needs."),
    new LintThreshold(Large, 3, 1, 21, "The contrast ratio that large text needs: 18 points, or 14 points and bold."))
{
    private const string Normal = "minRatio";
    private const string Large = "minLargeRatio";
    private const int MaxTexts = 200;

    protected override void Check(ChartLintContext chart)
    {
        (double normal, double large) = (chart.Lint.GetThreshold(Normal), chart.Lint.GetThreshold(Large));
        double scale = chart.GetScale();
        foreach (ChartTextPart part in ChartTextPart.Find(chart))
        {
            (ChartTextInput Input, ChartBox Bounds)[] texts = [.. part.Texts.Take(MaxTexts)];
            IReadOnlyList<IReadOnlyList<ColorF>> backgrounds = chart.GetBackgrounds([.. texts.Select(static text => text.Bounds)]);
            (double Ratio, double Required)? worst = null;
            var behind = new List<(IReadOnlyList<ColorF> Colors, double Required)>();
            for (int i = 0; i < texts.Length; i++)
            {
                if (backgrounds[i].Count == 0)
                {
                    continue;
                }

                foreach ((double size, bool isBold, Fill color) in ChartTextPart.GetFormats(texts[i].Input))
                {
                    double required = size * scale >= 18 || (isBold && size * scale >= 14) ? large : normal;
                    behind.Add((backgrounds[i], required));
                    if (LayoutMeasurement.ColorOf(color, chart.Theme) is { } shown && GetRatio(shown, backgrounds[i]) is var ratio && ratio < required && !(worst?.Ratio <= ratio))
                    {
                        worst = (ratio, required);
                    }
                }
            }

            if (worst is { } found)
            {
                chart.Report(
                    part.Ref,
                    "The contrast is {ratio}:1, and {required}:1 is needed.",
                    [new LintValue("ratio", Math.Round(found.Ratio, 2, MidpointRounding.ToZero)), new LintValue("required", found.Required)],
                    Suggest(chart, part, found.Ratio, behind));
            }
        }
    }

    // The better one of dark 1 and light 1, when it is better than what is there.
    private static SetChartTextOperation? Suggest(ChartLintContext chart, ChartTextPart part, double current, List<(IReadOnlyList<ColorF> Colors, double Required)> behind)
    {
        (ColorSpec Color, double Share, double Ratio) best = new[] { SchemeColor.Dark1, SchemeColor.Light1 }.Select(slot =>
        {
            var color = ColorSpec.FromScheme(slot);
            ColorF shown = chart.Theme.Resolve(color);
            return (color, behind.Min(text => GetRatio(shown, text.Colors) / text.Required), behind.Min(text => GetRatio(shown, text.Colors)));
        }).MaxBy(static candidate => candidate.Item2);
        return best.Ratio > current ? new SetChartTextOperation { Target = part.Target.ToString(), Color = ColorValueJson.FromColor(best.Color) } : null;
    }

    // As for the text of shapes: all but the worst tenth, which are mostly edges.
    private static double GetRatio(ColorF text, IReadOnlyList<ColorF> backgrounds)
    {
        double[] ratios = [.. backgrounds.Select(background => ContrastFixSuggester.Ratio(text, background))];
        Array.Sort(ratios);
        return ratios[ratios.Length / 10];
    }
}
