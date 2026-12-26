// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Charts;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// The lint rules PSL2301 to PSL2303, which say what a deck loses in the OpenDocument formats of <see cref="LintOptions.TargetFormats"/> (spec 23 section 12.3,
/// FR-ODP-504). They take it from <see cref="OdfConversionPlanner"/>, so a finding is what a save would report. The plan is made once in a run.
/// </summary>
internal static class OdfTargetLintRules
{
    private const string ThemeCode = "PS2340";
    private const string ChartCode = "PS2348";
    private const string MinSeverity = "minSeverity";

    /// <summary>Gets the rules of this file.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () =>
    [
        new Rule(
            "PSL2301",
            [new LintThreshold(MinSeverity, (double)LossSeverity.Major, (double)LossSeverity.Info, (double)LossSeverity.DataLoss, "The lowest severity of a loss that is reported: 0 info, 1 minor, 2 major, 3 data loss.")],
            Losses),
        new Rule("PSL2302", [], ThemeReferences),
        new Rule("PSL2303", [], ChartsWithoutAClass),
    ]);

    private static void Losses(LintContext context, IReadOnlyList<ConversionLoss> losses)
    {
        double least = context.GetThreshold(MinSeverity);
        foreach (ConversionLoss loss in losses)
        {
            if ((double)loss.Severity >= least)
            {
                context.Report(
                    loss.Target ?? ElementRef.Deck,
                    "The feature {feature} is {action} ({code}, {lossSeverity}, {occurrences} times).",
                    [
                        new LintValue("feature", loss.Feature), new LintValue("action", loss.Action), new LintValue("code", loss.Code),
                        new LintValue("lossSeverity", JsonNamingPolicy.CamelCase.ConvertName(loss.Severity.ToString())), new LintValue("occurrences", loss.Occurrences),
                    ]);
            }
        }
    }

    private static void ThemeReferences(LintContext context, IReadOnlyList<ConversionLoss> losses)
    {
        if (losses.Any(static loss => loss.Code == ThemeCode))
        {
            context.Report(ElementRef.Deck);
        }
    }

    private static void ChartsWithoutAClass(LintContext context, IReadOnlyList<ConversionLoss> losses)
    {
        HashSet<ElementRef> pictures = [.. losses.Where(static loss => loss.Code == ChartCode && loss.Target is not null).Select(static loss => loss.Target!.WithRange(null))];
        if (pictures.Count == 0)
        {
            return;
        }

        foreach (Slide slide in context.Presentation.Slides)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            foreach (ChartFrame frame in slide.Shapes.Descendants().OfType<ChartFrame>())
            {
                if (ElementRef.TryOf(frame, out ElementRef? target) && pictures.Contains(target))
                {
                    ChartType type = frame.Chart.IsReadable ? frame.Chart.Type : ChartType.Unknown;
                    context.Report(target, "The type is {type}.", [new LintValue("type", Name(type))], Replace(slide, frame, target, type));
                }
            }
        }
    }

    // The nearest type of the table in spec 23 section 5.9 for a chart whose type OpenDocument does not have; null for one without a sensible one.
    private static ChartType? NearestType(ChartType type)
    {
        return type switch
        {
            ChartType.Treemap or ChartType.Funnel or ChartType.RegionMap => ChartType.ClusteredBar,
            ChartType.Sunburst => ChartType.Doughnut,
            ChartType.Waterfall or ChartType.Histogram or ChartType.Pareto or ChartType.BoxAndWhisker => ChartType.ClusteredColumn,
            _ => null,
        };
    }

    // These types are extended charts, which setChartType cannot turn into classic ones (spec 16 FR-CHM-233). A new chart with the same data takes the place of the old one.
    private static DeckOperation[]? Replace(Slide slide, ChartFrame frame, ElementRef target, ChartType type)
    {
        if (NearestType(type) is not { } nearest || frame.ParentGroup is not null)
        {
            return null;
        }

        ShapeFrame box = frame.GetEffectiveFrame().Value;
        Chart chart = frame.Chart;
        (ChartSeries Series, ChartValues Values)[] numbers = [.. chart.Series.Select(static item => (item, NumbersOf(item)!)).Where(static pair => pair.Item2 is not null)];
        int points = numbers.Select(static pair => pair.Values.PointCount).DefaultIfEmpty().Max();
        AddChartSeriesJson[] series = [.. numbers.Select(pair => new AddChartSeriesJson { Name = pair.Series.GetEffectiveName(), Values = Numbers(pair.Values, points) })];
        if (points == 0 || series.Length == 0)
        {
            return null;
        }

        ChartValues categories = chart.Series[0].Categories;
        string[] names = new string[points];
        for (int i = 0; i < points; i++)
        {
            string name = i < categories.PointCount ? categories[i].ToString() : string.Empty;
            names[i] = name.Length > 0 ? name : (i + 1).ToString(CultureInfo.InvariantCulture);
        }

        return
        [
            new AddChartOperation
            {
                Slide = ElementRef.Of(slide).ToString(),
                Bounds = BoundsJson.Create(LengthJson.FromLength(box.X), LengthJson.FromLength(box.Y), LengthJson.FromLength(box.Width), LengthJson.FromLength(box.Height)),
                Type = Name(nearest),
                Data = new AddChartDataJson { Categories = Texts(names), Series = nearest == ChartType.Doughnut ? series[..1] : series },
                Title = chart.GetEffectiveTitle() is { Length: > 0 } title ? Text(title) : default,
                AltText = string.IsNullOrEmpty(frame.AltText) ? null : frame.AltText,
            },
            new DeleteElementOperation { Targets = [target.ToString()] },
        ];
    }

    // A treemap has sizes and a map has colors in place of values.
    private static ChartValues? NumbersOf(ChartSeries series)
    {
        return series.Values.IsNumeric ? series.Values : ChartReferences.GetDimensions(series).FirstOrDefault(static values => values.IsNumeric);
    }

    private static double?[] Numbers(ChartValues values, int points)
    {
        double?[] numbers = new double?[points];
        for (int i = 0; i < values.PointCount; i++)
        {
            numbers[i] = values[i] is { Kind: ChartValueKind.Number } value ? value.Number : null;
        }

        return numbers;
    }

    private static string Name(ChartType type)
    {
        return JsonNamingPolicy.CamelCase.ConvertName(type.ToString());
    }

    private static JsonElement Text(string value)
    {
        return JsonElement.Parse("\"" + JsonEncodedText.Encode(value) + "\"");
    }

    private static JsonElement Texts(string[] values)
    {
        return JsonElement.Parse("[" + string.Join(',', values.Select(static value => "\"" + JsonEncodedText.Encode(value) + "\"")) + "]");
    }

    private sealed class Rule(string code, LintThreshold[] thresholds, Action<LintContext, IReadOnlyList<ConversionLoss>> check) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(code, LintRuleTarget.Deck, thresholds);

        public void Check(LintContext context)
        {
            DocumentFormat[] formats = [.. (context.Options.TargetFormats ?? []).Where(static format => format is DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp).Distinct()];
            if (formats.Length > 0)
            {
                check(context, context.GetShared("odf.losses", () => Plan(context, formats)));
            }
        }

        // What more than one of the formats loses is one finding.
        private static List<ConversionLoss> Plan(LintContext context, DocumentFormat[] formats)
        {
            var losses = new List<ConversionLoss>();
            var seen = new HashSet<(string Code, string Feature, ElementRef? Target)>();
            var options = new SaveOptions { Limits = context.Options.Limits, TimeProvider = context.Options.TimeProvider };
            foreach (DocumentFormat format in formats)
            {
                foreach (ConversionLoss loss in OdfConversionPlanner.ListLosses(context.Presentation, options, format, context.CancellationToken))
                {
                    if (seen.Add((loss.Code, loss.Feature, loss.Target)))
                    {
                        losses.Add(loss);
                    }
                }
            }

            return losses;
        }
    }
}
