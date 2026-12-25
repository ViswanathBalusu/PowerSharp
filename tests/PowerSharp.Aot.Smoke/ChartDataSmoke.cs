// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Data;
using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Smoke.Scenarios;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Aot.Smoke;

/// <summary>The chart steps of the NativeAOT smoke app (T16.29.08, NFR-CHM-012): binding, editing, recalculating, refreshing, summaries and number formats.</summary>
internal static class ChartDataSmoke
{
    public static bool Run(ISmokeHost host)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            Charts();
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"SMOKE charts PASS {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:0}"));
            return true;
        }
#pragma warning disable CA1031 // The smoke app reports any failure of a step.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            host.WriteLine("SMOKE charts FAIL " + exception);
            return false;
        }
    }

    private static void Charts()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(400), Length.FromPoints(200));
        Chart chart = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, bounds).Chart;

        using var table = new DataTable { Locale = CultureInfo.InvariantCulture };
        _ = table.Columns.Add("Quarter", typeof(string));
        _ = table.Columns.Add("Sales", typeof(double));
        _ = table.Rows.Add("Q1", 1.5);
        _ = table.Rows.Add("Q2", 2.5);
        Require(chart.Data.Bind(ChartDataBinding.FromDataTable(table)).IsApplied, "The table was not bound.");
        Require(chart.Data.Bind(ChartDataBinding.FromJson(JsonElement.Parse("""[{"k":"a","v":1},{"k":"b","v":2}]"""))).IsApplied, "The JSON was not bound.");
        _ = chart.Data.GetWorkbook().Recalculate();
        _ = chart.Data.Refresh();

        ChartSummary summary = chart.CreateSummary();
        Require(JsonSerializer.Serialize(summary, ChartSerialization.Summary).Contains(summary.TypePhrase, StringComparison.Ordinal), "The summary did not serialize.");
        ChartSpec spec = chart.ToSpec();
        Require(JsonSerializer.Serialize(spec, ChartSerialization.Spec).Length > 0, "The specification did not serialize.");
        Require(presentation.Describe(new DescribeOptions { Detail = DetailLevel.Full }).ToJson().Contains("summary", StringComparison.Ordinal), "The DeckView has no summary.");
        Span<char> text = stackalloc char[32];
        Require(NumberFormatter.TryFormat(1234.5, NumberFormatCode.Parse("#,##0.00"), NumberFormatContext.Default, text, out int written) && text[..written].SequenceEqual("1,234.50"), "The number format is wrong.");

        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using var loaded = Presentation.Load(saved);
        Require(loaded.Slides[0].Shapes.Shapes.Count > 0, "The chart did not come back.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
