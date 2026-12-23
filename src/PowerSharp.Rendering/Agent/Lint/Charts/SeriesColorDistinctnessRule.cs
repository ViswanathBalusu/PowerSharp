// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Lint.Color;

namespace PowerSharp.Rendering.Lint.Charts;

/// <summary>PSL1705: series, or the points of a series with a color each, that look alike (T17.25.03).</summary>
internal sealed class SeriesColorDistinctnessRule(ILayoutMeasurement measurement) : ChartLayoutRule(
    "PSL1705",
    measurement,
    new LintThreshold(MinDifference, 10, 0, 100, "The smallest difference (CIEDE2000) between two colors."),
    new LintThreshold(MinSimulated, 6, 0, 100, "The smallest difference between two colors as people with protanopia or deuteranopia see them."))
{
    private const string MinDifference = "minDifference";
    private const string MinSimulated = "minSimulatedDifference";

    private static readonly string[] s_accents = ["accent1", "accent2", "accent3", "accent4", "accent5", "accent6"];
    private static readonly string[] s_palettes = ["Colorful", "Accessible1", "Accessible2"];

    internal override void Check(ChartLintContext chart)
    {
        Item[] items = [.. GetItems(chart).Take(ChartColorLook.MaxItems)];
        (double plain, double simulated) = (chart.GetThreshold(MinDifference), chart.GetThreshold(MinSimulated));
        var pairs = new List<(int First, int Second, ChartColorDifference Difference)>();
        for (int second = 1; second < items.Length; second++)
        {
            for (int first = 0; first < second; first++)
            {
                ChartColorDifference difference = items[first].Look.CompareTo(items[second].Look);
                if (difference.IsTooSmall(plain, simulated))
                {
                    pairs.Add((first, second, difference));
                }
            }
        }

        if (pairs.Count == 0)
        {
            return;
        }

        (int one, int two, ChartColorDifference worst) = pairs.MinBy(pair => Math.Min(pair.Difference.Plain / plain, pair.Difference.Simulated / simulated));
        chart.Report(
            items[two].Ref,
            "Pairs of similar colors: {pairs}. The closest one is with {other}: a difference of {difference}, and of {simulated} with {deficiency}.",
            [
                new LintValue("pairs", pairs.Count), new LintValue("other", items[one].Ref.ToString()), new LintValue("difference", Round(worst.Plain)),
                new LintValue("simulated", Round(worst.Simulated)), new LintValue("deficiency", worst.Deficiency),
            ],
            Suggest(chart, items, pairs.Count, plain, simulated));
    }

    private static IEnumerable<Item> GetItems(ChartLintContext chart)
    {
        return ChartColorLook.GetKeys(chart.Input, chart.Layout).Select(item =>
        {
            ElementRef at = chart.AtSeries(item.Series.Position);
            return item.Point is { } point
                ? Item.Create(chart, at.Append(RefStep.WithIndex(RefStepKind.Point, point)), item.Key, true, false)
                : Item.Create(chart, at, item.Key, false, item.Series.Marker is not null);
        }).OfType<Item>();
    }
    private static DeckOperation?[] Suggest(ChartLintContext chart, Item[] items, int pairs, double plain, double simulated)
    {
        bool Differs(ChartColorLook one, ChartColorLook other)
        {
            return !one.CompareTo(other).IsTooSmall(plain, simulated);
        }

        (string Name, ChartColorLook Look)[] accents = [.. s_accents.Select((name, i) => (name, ChartColorLook.Of(chart.Theme.Resolve(ColorSpec.FromScheme(SchemeColor.Accent1 + i)))))];
        ChartColorLook[] looks = [.. items.Select(static item => item.Look)];
        var operations = new List<DeckOperation?>();
        bool clears = true;
        for (int i = 1; i < items.Length; i++)
        {
            if (looks.Take(i).All(other => Differs(looks[i], other)))
            {
                continue;
            }

            int free = Array.FindIndex(accents, accent => looks.Where((_, at) => at != i).All(other => Differs(accent.Look, other)));
            if (free < 0)
            {
                clears = false;
                continue;
            }

            looks[i] = accents[free].Look;
            operations.Add(items[i].Recolor(accents[free].Name));
        }

        if (clears)
        {
            return [.. operations];
        }

        // The accents are too few or too similar: the first palette that helps most.
        (string? palette, int left) = s_palettes.Select(name => ((string?)name, CountPairs([.. items.Select((_, i) => ChartColorLook.Of(chart.Theme.Resolve(ChartPalettes.Color(name, chart.Chart.Style, i, items.Length))))])))
            .MinBy(static item => item.Item2);
        return left < pairs ? [new SetChartStyleOperation { Target = chart.Ref.ToString(), Palette = palette }] : [.. operations];

        int CountPairs(ChartColorLook[] colors)
        {
            return colors.Select((color, i) => colors.Take(i).Count(other => !Differs(color, other))).Sum();
        }
    }

    private sealed record Item(ElementRef Ref, ChartColorLook Look, bool IsPoint, bool IsLine, bool HasMarker)
    {
        internal static Item? Create(ChartLintContext chart, ElementRef reference, ChartKeyColor key, bool isPoint, bool hasMarker)
        {
            return chart.Theme.Resolve(key.Color) is { A: > 0 } resolved ? new Item(reference, ChartColorLook.Of(resolved), isPoint, key.IsLine, hasMarker) : null;
        }

        internal DeckOperation Recolor(string slot)
        {
            var fill = new FillSpecJson(ChartLintContext.Json("\"" + slot + "\""));
            LineSpecJson? line = IsLine ? new LineSpecJson(ChartLintContext.Json("{\"color\":\"" + slot + "\"}")) : null;
            ChartMarkerJson? marker = IsLine && HasMarker ? new ChartMarkerJson { Fill = fill, Line = line } : null;
            FillSpecJson? area = IsLine ? null : fill;
            return IsPoint
                ? new SetPointFormatOperation { Target = Ref.ToString(), Fill = area, Line = line }
                : new SetSeriesFormatOperation { Target = Ref.ToString(), Fill = area, Line = line, Marker = marker };
        }
    }
}
