// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Spreadsheet;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guide/charts.md</c> and <c>chart-workbooks.md</c> (T16.30.02) and checks that both are in step with it.</summary>
[TestClass]
public sealed partial class ChartGuideSnippetTests
{
    [TestMethod]
    public void GuidePrograms_Run()
    {
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(5));
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var data = new NewChartData(["Q1", "Q2", "Q3"], [new NewChartSeries("North", [10, 12, 15]), new NewChartSeries("South", [7, 9, 11])]);
        Chart chart = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, bounds, data).Chart;
        _ = slide.Shapes.Shapes.AddChart(ChartType.Pie, bounds);
        var points = new NewChartData([new NewChartSeries("Height", [3, 5, 4])]) { XValues = [1, 2, 3] };
        _ = slide.Shapes.Shapes.AddChart(ChartType.ScatterWithMarkers, bounds, points);
        var hierarchy = new NewChartData([new NewChartSeries("Sales", [5, 3, 2])]) { Levels = [["a", "b", "c"], ["x", null, "y"]] };
        _ = slide.Shapes.Shapes.AddChart(ChartType.Treemap, bounds, hierarchy);
        _ = slide.Shapes.Shapes.AddChart(ChartType.Waterfall, bounds);
        chart.Series[0].SetValues([11, 13, 16]);
        _ = chart.Data.AddSeries("East", [4, 5, 6]);
        chart.Data.Categories.Set(["Jan", "Feb", "Mar"]);
        chart.Data.SwitchRowColumn();
        chart.Data.SwitchRowColumn();
        chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.NumberFormat = new AxisNumberFormat("#,##0.0", false);
        _ = chart.SetType(ChartType.Line);
        chart.ApplyStyle(new ChartStyle(10), "Accessible1");
        _ = chart.SetTitle("Revenue");
        _ = chart.ShowLegend(LegendPosition.Bottom);
        ChartSpec spec = chart.ToSpec();
        string json = JsonSerializer.Serialize(spec, ChartSerialization.Spec);
        _ = slide.Shapes.Shapes.AddChart(JsonSerializer.Deserialize(json, ChartSerialization.Spec)!, bounds);
        ChartSummary summary = chart.CreateSummary();
        chart.Frame.AltText = summary.AltText;
        ChartWorkbook workbook = chart.Data.GetWorkbook();
        Worksheet sheet = workbook.Worksheets[0];
        sheet[1, 1].SetFormula("10+2");
        _ = workbook.Recalculate();
        _ = chart.Data.Refresh();
        ChartBindingResult bound = chart.Data.Bind(ChartDataBinding.FromCsv("Month,North,South\r\nJan,10,7\r\nFeb,12,9"));
        using var copy = new MemoryStream();
        chart.Data.CopyWorkbookTo(copy);
        chart.Data.LinkExternalWorkbook(new Uri("sales.xlsx", UriKind.Relative), new ExternalWorkbookLinkOptions { UpdateChartData = false });
        chart.Data.EmbedWorkbook();

        Assert.IsTrue(bound.IsApplied);
        Assert.AreEqual(ChartType.Line, chart.Type);
        Assert.IsTrue(chart.Data.HasWorkbook);
    }

    [TestMethod]
    [DataRow("charts.md")]
    [DataRow("chart-workbooks.md")]
    public void GuideCode_IsTheCodeThatThisTestCompiles(string article)
    {
        var compiled = File.ReadAllLines(RepositoryFiles.Path("tests/PowerSharp.Tests/Docs/ChartGuideSnippetTests.cs")).Select(static line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        string[] blocks = [.. CodeBlock().Matches(File.ReadAllText(RepositoryFiles.Path("docs/guide/" + article))).Select(static match => match.Groups[1].Value)];

        Assert.AreNotEqual(0, blocks.Length);
        foreach (string line in blocks.SelectMany(static block => block.Split('\n')).Select(static line => line.Trim()))
        {
            Assert.IsTrue(line.Length == 0 || compiled.Contains(line), "The guide has a line that the test does not compile: " + line);
        }
    }

    [GeneratedRegex("```csharp\r?\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();
}
