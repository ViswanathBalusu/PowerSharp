// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;

namespace PowerSharp.AgentInterface.Lint.Charts;

/// <summary>The structural lint rules of charts, <c>PSL1601</c> to <c>PSL1614</c> (spec 16 section 12.5). They read the model and render nothing.</summary>
/// <remarks>
/// A finding is about one chart. It suggests an operation only when that operation removes the finding; the rules whose fix needs an operation that is not
/// there yet (refresh, embedding, styles) suggest nothing.
/// </remarks>
internal static class ChartLintRules
{
    private const string AccessiblePalette = "Accessible1";

    /// <summary>Gets the rules of this file.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () =>
    [
        new Rule("PSL1601", [], PieNegative),
        new Rule("PSL1602", [new LintThreshold("maxSlices", 7, 2, 1000, "The most slices of a pie or doughnut.")], ManySlices),
        new Rule("PSL1603", [], ThreeD),
        new Rule("PSL1604", [], StaleCache),
        new Rule("PSL1605", [], ExternalData),
        new Rule("PSL1606", [], BarMinimum),
        new Rule("PSL1607", [], SecondaryAxisTitles),
        new Rule("PSL1608", [], LoneLegend),
        new Rule("PSL1609", [], NoTitle),
        new Rule("PSL1610", [], EmptySeries),
        new Rule("PSL1611", [new LintThreshold("maxSeries", 8, 1, 255, "The most series that a reader can tell apart.")], ManySeries),
        new Rule("PSL1612", [], ErrorValues),
        new Rule("PSL1613", [], StackedNegative),
        new Rule("PSL1614", [], UnsupportedFunctions),
    ]);

    private sealed class Rule(string code, LintThreshold[] thresholds, Action<LintContext, Chart, ElementRef> check) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(code, LintRuleTarget.Slide, thresholds);

        public void Check(LintContext context)
        {
            foreach (ChartFrame frame in Lint.Rules.ContentRules.Shapes(context.Slide!).OfType<ChartFrame>())
            {
                Chart chart = frame.Chart;
                if (chart.IsReadable)
                {
                    check(context, chart, ElementRef.Of(chart));
                }
            }
        }
    }

    private static string Say(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    private static IEnumerable<double> Numbers(ChartSeries series)
    {
        ChartValues values = series.Values;
        for (int i = 0; i < values.PointCount; i++)
        {
            if (values[i] is { Kind: ChartValueKind.Number } value)
            {
                yield return value.Number;
            }
        }
    }

    private static JsonElement Text(string value)
    {
        return JsonElement.Parse("\"" + JsonEncodedText.Encode(value) + "\"");
    }

    // setChartType to the named type, when there is one of that name.
    private static IReadOnlyList<DeckOperation>? ToType(ElementRef chart, string name)
    {
        return Enum.TryParse(name, out ChartType type) && type != ChartType.Unknown
            ? [new SetChartTypeOperation { Target = chart.ToString(), Type = char.ToLowerInvariant(name[0]) + name[1..] }]
            : null;
    }

    private static bool HasPieGroup(Chart chart)
    {
        return chart.PlotArea.Groups.Any(static group => ChartKindCapabilities.IsPieFamily(group.Kind));
    }

    private static void PieNegative(LintContext context, Chart chart, ElementRef target)
    {
        foreach (ChartSeries series in chart.PlotArea.Groups.Where(static group => ChartKindCapabilities.IsPieFamily(group.Kind)).SelectMany(static group => group.Series))
        {
            double[] numbers = [.. Numbers(series)];
            int negative = numbers.Count(static number => number < 0);
            double total = numbers.Sum();
            if (numbers.Length > 0 && (negative > 0 || total == 0))
            {
                context.Report(target, "Negative values: {negative}; total: {total}.", [new LintValue("negative", negative), new LintValue("total", total)], ToType(target, "ClusteredColumn"));
                return;
            }
        }
    }

    private static void ManySlices(LintContext context, Chart chart, ElementRef target)
    {
        foreach (ChartGroup group in chart.PlotArea.Groups)
        {
            if (group.Kind is ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut && group.Series.Count > 0)
            {
                int slices = group.Series.Max(static series => series.Values.PointCount);
                if (slices > context.GetThreshold("maxSlices"))
                {
                    context.Report(target, "Slices: {slices}.", [new LintValue("slices", slices)], ToType(target, "ClusteredBar"));
                    return;
                }
            }
        }
    }

    private static void ThreeD(LintContext context, Chart chart, ElementRef target)
    {
        ChartType type = chart.Type;
        if (!chart.Traits.Is3D || type is ChartType.Combination or ChartType.Unknown)
        {
            return;
        }

        string name = type.ToString();
        string flat = name.Replace("HorizontalCylinder", "Bar", StringComparison.Ordinal).Replace("HorizontalCone", "Bar", StringComparison.Ordinal)
            .Replace("HorizontalPyramid", "Bar", StringComparison.Ordinal).Replace("Cylinder", "Column", StringComparison.Ordinal).Replace("Cone", "Column", StringComparison.Ordinal)
            .Replace("Pyramid", "Column", StringComparison.Ordinal).Replace("WireframeSurface3D", "WireframeContour", StringComparison.Ordinal)
            .Replace("Surface3D", "Contour", StringComparison.Ordinal).Replace("BubbleWith3D", "Bubble", StringComparison.Ordinal).Replace("3D", string.Empty, StringComparison.Ordinal);
        if (flat is "Column" or "Bar")
        {
            flat = "Clustered" + flat;
        }

        if (flat != name && Enum.TryParse(flat, out ChartType _))
        {
            context.Report(target, "The 2D equivalent is " + flat + ".", null, ToType(target, flat));
        }
    }

    private static void StaleCache(LintContext context, Chart chart, ElementRef target)
    {
        int stale = chart.Series.Count(static series => series.Values.IsCacheStale || series.Categories.IsCacheStale);
        if (stale > 0)
        {
            // A link that nothing can resolve cannot be refreshed.
            bool refreshable = chart.Data.SourceKind != ChartDataSourceKind.ExternalWorkbook || chart.Presentation?.ChartResources is not null;
            context.Report(target, "Series with stale cached values: {series}.", [new LintValue("series", stale)],
                refreshable ? [new RefreshChartDataOperation { Target = target.ToString() }] : null);
        }
    }

    private static void ExternalData(LintContext context, Chart chart, ElementRef target)
    {
        if (chart.Data.SourceKind == ChartDataSourceKind.ExternalWorkbook)
        {
            context.Report(target, suggestedOps: [new EmbedWorkbookOperation { Target = target.ToString() }]);
        }
    }

    private static void BarMinimum(LintContext context, Chart chart, ElementRef target)
    {
        foreach (ChartGroup group in chart.PlotArea.Groups.Where(static group => group.Kind is ChartGroupKind.Bar or ChartGroupKind.Bar3D))
        {
            foreach (ChartAxis axis in group.Axes)
            {
                if (axis.Kind == AxisKind.Value && axis.Scaling.Minimum is { } minimum && minimum > 0)
                {
                    context.Report(
                        target, "The value axis starts at {minimum}.", [new LintValue("minimum", minimum)],
                        [new SetAxisOperation { Target = ElementRef.Of(axis).ToString(), Min = Text("auto") }]);
                    return;
                }
            }
        }
    }

    private static void SecondaryAxisTitles(LintContext context, Chart chart, ElementRef target)
    {
        if (chart.PlotArea.GetAxis(AxisRole.SecondaryValue) is not { IsDeleted: false } secondary)
        {
            return;
        }

        List<DeckOperation> fixes = [];
        foreach ((ChartAxis? axis, AxisGroup side) in new[] { (chart.PlotArea.GetAxis(AxisRole.PrimaryValue), AxisGroup.Primary), (secondary, AxisGroup.Secondary) })
        {
            if (axis is { IsDeleted: false, Title: null })
            {
                string title = chart.PlotArea.Groups.Where(group => group.AxisGroup == side).SelectMany(static group => group.Series).FirstOrDefault()?.GetEffectiveName() is { Length: > 0 } name ? name : "Value";
                fixes.Add(new SetAxisOperation { Target = ElementRef.Of(axis).ToString(), Title = Text(title) });
            }
        }

        if (fixes.Count > 0)
        {
            context.Report(target, "Value axes without a title: {axes}.", [new LintValue("axes", fixes.Count)], fixes);
        }
    }

    private static void LoneLegend(LintContext context, Chart chart, ElementRef target)
    {
        if (chart.Legend is not null && chart.Series.Count == 1 && !HasPieGroup(chart))
        {
            context.Report(target, null, null, [new SetLegendOperation { Target = target.ToString(), Visible = false }]);
        }
    }

    // An automatic title of several series reads "Chart Title", which names nothing.
    private static bool HasTitle(Chart chart)
    {
        return chart.Title is { Text: { Kind: not ChartTextKind.None } text } ? !string.IsNullOrWhiteSpace(text.PlainText)
            : chart.Series.Count == 1 && !string.IsNullOrWhiteSpace(chart.GetEffectiveTitle());
    }

    private static void NoTitle(LintContext context, Chart chart, ElementRef target)
    {
        if (!HasTitle(chart) && chart.PlotArea.Axes.All(static axis => axis.IsDeleted || axis.Title is null))
        {
            string title = chart.Series.Count > 0 && chart.Series[0].GetEffectiveName() is { Length: > 0 } name ? name : "Chart";
            context.Report(target, null, null, [new SetChartTitleOperation { Target = target.ToString(), Text = Text(title) }]);
        }
    }

    private static void EmptySeries(LintContext context, Chart chart, ElementRef target)
    {
        ChartSeries[] empty = [.. chart.Series.Where(static series => !Numbers(series).Any())];
        if (empty.Length > 0)
        {
            // The last series goes first, so that the refs of the others stay. A chart keeps one series.
            DeckOperation[]? fixes = empty.Length < chart.Series.Count
                ? [.. empty.Reverse().Select(static series => new DeleteSeriesOperation { Target = ElementRef.Of(series).ToString() })]
                : null;
            context.Report(target, "Series without values: {series}.", [new LintValue("series", empty.Length)], fixes);
        }
    }

    private static void ManySeries(LintContext context, Chart chart, ElementRef target)
    {
        if (chart.Series.Count > context.GetThreshold("maxSeries") && !WearsAccessiblePalette(chart))
        {
            context.Report(target, "Series: {series}.", [new LintValue("series", chart.Series.Count)],
                [new SetChartStyleOperation { Target = target.ToString(), Palette = AccessiblePalette }]);
        }
    }

    // Every series has the color that an accessible palette gives it, so someone has chosen colors that stay apart.
    private static bool WearsAccessiblePalette(Chart chart)
    {
        return new[] { AccessiblePalette, "Accessible2" }.Any(palette => chart.Series.All(series =>
            (series.Format.Fill as SolidFill ?? series.Format.Line?.Fill as SolidFill)?.Color is { } color
            && color.Equals(ChartPalettes.Color(palette, chart.Style, (int)series.Index, chart.Series.Count))));
    }

    private static IReadOnlyList<Cell> CellsOf(ChartData data, string formula)
    {
        try
        {
            return data.GetWorkbook().GetCells(formula);
        }
        catch (Exception exception) when (exception is ChartWorkbookException or ArgumentException or InvalidCellReferenceException)
        {
            return [];
        }
    }

    private static void ErrorValues(LintContext context, Chart chart, ElementRef target)
    {
        List<string> places = [];
        int count = 0;
        for (int s = 0; s < chart.Series.Count; s++)
        {
            ChartValues values = chart.Series[s].Values;
            for (int i = 0; i < values.PointCount; i++)
            {
                if (values[i] is { Kind: ChartValueKind.Error } value && value.Text != "#N/A" && ++count <= 5)
                {
                    places.Add(Say($"series {s} point {i} ({value.Text})"));
                }
            }
        }

        // The caches keep no errors but #N/A, so the cells that the series plot are read too.
        if (count == 0 && chart.Data.HasWorkbook)
        {
            foreach (string formula in chart.Series.Select(static series => series.Values.Formula).OfType<string>())
            {
                foreach (Cell cell in CellsOf(chart.Data, formula))
                {
                    if (cell.Value is { Kind: CellValueKind.Error, Error: not CellError.NA } && ++count <= 5)
                    {
                        places.Add(Say($"row {cell.Row + 1} column {cell.Column + 1}"));
                    }
                }
            }
        }

        if (count > 0)
        {
            context.Report(target, "Error values: {errors}; " + string.Join(", ", places) + ".", [new LintValue("errors", count)]);
        }
    }

    private static void StackedNegative(LintContext context, Chart chart, ElementRef target)
    {
        if (!chart.PlotArea.Groups.Any(static group => ChartKindCapabilities.IsStacked(group) && group.Series.Any(static series => Numbers(series).Any(static number => number < 0))))
        {
            return;
        }

        ChartType type = chart.Type;
        string name = type.ToString();
        string flat = name.Replace("PercentStacked", string.Empty, StringComparison.Ordinal).Replace("Stacked", string.Empty, StringComparison.Ordinal);
        if (flat.Contains("Column", StringComparison.Ordinal) || flat.Contains("Bar", StringComparison.Ordinal))
        {
            flat = "Clustered" + flat;
        }

        context.Report(target, "Negative values stack below the axis, apart from the positive ones.", null, type == ChartType.Combination || flat == name ? null : ToType(target, flat));
    }

    private static void UnsupportedFunctions(LintContext context, Chart chart, ElementRef target)
    {
        if (!chart.Data.HasWorkbook)
        {
            return;
        }

        ChartWorkbookSummary summary;
        try
        {
            summary = ChartWorkbookSummary.Of(chart.Data);
        }
        catch (ChartWorkbookException)
        {
            return;
        }

        if (summary.UnsupportedFunctions.Count > 0)
        {
            context.Report(target, "Functions that cannot be calculated: " + string.Join(", ", summary.UnsupportedFunctions) + ".");
        }
    }
}
