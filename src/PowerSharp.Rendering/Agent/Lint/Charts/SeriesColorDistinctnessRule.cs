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
    private const int MaxItems = 50;

    private static readonly string[] s_accents = ["accent1", "accent2", "accent3", "accent4", "accent5", "accent6"];
    private static readonly string[] s_palettes = ["Colorful", "Accessible1", "Accessible2"];

    protected override void Check(ChartLintContext chart)
    {
        Item[] items = [.. GetItems(chart).Take(MaxItems)];
        (double plain, double simulated) = (chart.Lint.GetThreshold(MinDifference), chart.Lint.GetThreshold(MinSimulated));
        var pairs = new List<(int First, int Second, Difference Difference)>();
        for (int second = 1; second < items.Length; second++)
        {
            for (int first = 0; first < second; first++)
            {
                Difference difference = Compare(items[first].Look, items[second].Look);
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

        (int one, int two, Difference worst) = pairs.MinBy(pair => Math.Min(pair.Difference.Plain / plain, pair.Difference.Simulated / simulated));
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
        if (ChartColors.FindVaried(chart.Input) is { } varied)
        {
            (PlottedGroup group, PlottedSeries series) = varied;
            ElementRef at = chart.AtSeries(series.Position);
            return chart.Layout.Series[series.Position].Points.Where(static point => !point.NotPlotted)
                .Select(point => Item.Create(chart, at.Append(RefStep.WithIndex(RefStepKind.Point, point.PointIndex)), ChartColors.GetKey(group, series, point.PointIndex), true, false)).OfType<Item>();
        }

        return chart.Input.Groups.Where(static group => group.Renderer is { IsAvailable: true } && group.Kind is not (ChartGroupKind.Surface or ChartGroupKind.Surface3D or ChartGroupKind.Stock))
            .SelectMany(static group => group.Series.Select(series => (Group: group, Series: series)))
            .Where(item => chart.Layout.Series[item.Series.Position].Points.Any(static point => !point.NotPlotted))
            .OrderBy(static item => item.Series.Position)
            .Select(item => Item.Create(chart, chart.AtSeries(item.Series.Position), ChartColors.GetKey(item.Group, item.Series), false, item.Series.Marker is not null)).OfType<Item>();
    }

    private static DeckOperation?[] Suggest(ChartLintContext chart, Item[] items, int pairs, double plain, double simulated)
    {
        bool Differs(Look one, Look other)
        {
            return !Compare(one, other).IsTooSmall(plain, simulated);
        }

        (string Name, Look Look)[] accents = [.. s_accents.Select((name, i) => (name, Look.Of(chart.Theme.Resolve(ColorSpec.FromScheme(SchemeColor.Accent1 + i)))))];
        Look[] looks = [.. items.Select(static item => item.Look)];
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
        (string? palette, int left) = s_palettes.Select(name => ((string?)name, CountPairs([.. items.Select((_, i) => Look.Of(chart.Theme.Resolve(ChartPalettes.Color(name, chart.Chart.Style, i, items.Length))))])))
            .MinBy(static item => item.Item2);
        return left < pairs ? [new SetChartStyleOperation { Target = chart.Ref.ToString(), Palette = palette }] : [.. operations];

        int CountPairs(Look[] colors)
        {
            return colors.Select((color, i) => colors.Take(i).Count(other => !Differs(color, other))).Sum();
        }
    }

    private static Difference Compare(Look first, Look second)
    {
        double protanopia = Ciede2000.GetDifference(first.Protanopia, second.Protanopia);
        double deuteranopia = Ciede2000.GetDifference(first.Deuteranopia, second.Deuteranopia);
        return new Difference(
            Ciede2000.GetDifference(first.Plain, second.Plain),
            Math.Min(protanopia, deuteranopia),
            protanopia <= deuteranopia ? ColorVisionDeficiency.Protanopia.Name : ColorVisionDeficiency.Deuteranopia.Name);
    }

    private readonly record struct Difference(double Plain, double Simulated, string Deficiency)
    {
        internal bool IsTooSmall(double plain, double simulated)
        {
            return Plain < plain || Simulated < simulated;
        }
    }

    // A color as it is and as it looks with each deficiency.
    private sealed record Look(LabColor Plain, LabColor Protanopia, LabColor Deuteranopia)
    {
        internal static Look Of(ColorF color)
        {
            return new Look(LabColor.From(color), ColorVisionDeficiency.Protanopia.Simulate(color), ColorVisionDeficiency.Deuteranopia.Simulate(color));
        }
    }

    private sealed record Item(ElementRef Ref, Look Look, bool IsPoint, bool IsLine, bool HasMarker)
    {
        internal static Item? Create(ChartLintContext chart, ElementRef reference, ChartKeyColor? key, bool isPoint, bool hasMarker)
        {
            return key is { } color && chart.Theme.Resolve(color.Color) is { A: > 0 } resolved ? new Item(reference, Look.Of(resolved), isPoint, color.IsLine, hasMarker) : null;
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
