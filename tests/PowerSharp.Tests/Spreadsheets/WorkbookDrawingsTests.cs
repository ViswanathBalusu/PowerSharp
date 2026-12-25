// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of finding the charts of a workbook (T31.27.04, FR-IMP-450, FR-IMP-453, SR-IMP-110, SR-IMP-111).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WorkbookDrawingsTests
{
    private const double Inch = 72;

    private const string Waterfall =
        "<cx:chartSpace xmlns:cx=\"http://schemas.microsoft.com/office/drawing/2014/chartex\"><cx:chart><cx:plotArea><cx:plotAreaRegion><cx:series layoutId=\"waterfall\"/></cx:plotAreaRegion></cx:plotArea></cx:chart></cx:chartSpace>";

    [TestMethod]
    [Requirement("FR-IMP-450")]
    public void Charts_AreFoundInTheOrderOfTheDrawingWithEachAnchor()
    {
        string combo = DrawingPackages.BarChart(after: string.Empty).Replace("<c:catAx>", "<c:lineChart/><c:catAx>", StringComparison.Ordinal);
        using Workbook workbook = Open(
            new TestChart("Cells", DrawingPackages.TwoCells(1, 2, 3, 4, 9_525, 12_700, 19_050, 25_400), DrawingPackages.BarChart()),
            new TestChart("Size", DrawingPackages.OneCell(1, 1, 914_400, 1_828_800), combo),
            new TestChart("Place", DrawingPackages.Absolute(914_400, 457_200, 1_828_800, 914_400), Waterfall, IsExtended: true));
        IReadOnlyList<WorkbookChartInfo> charts = workbook.Worksheets[0].Charts;

        CollectionAssert.AreEqual(new[] { (0, "Cells", "bar"), (1, "Size", "combo"), (2, "Place", "waterfall") }, charts.Select(static c => (c.Index, c.Name, c.ChartKind)).ToArray());

        // Columns are 61 pixels wide and rows 15 points high by default.
        AssertBounds(charts[0], (61 + 1) * 0.75, 31, ((2 * 61) + 1) * 0.75, 31);
        AssertBounds(charts[1], 61 * 0.75, 15, Inch, 2 * Inch);
        AssertBounds(charts[2], Inch, Inch / 2, 2 * Inch, Inch);
        CollectionAssert.AreEqual(new[] { "B3:D5", "B2", null }, workbook.Describe().Sheets[0].Charts.Select(static c => c.AnchorRange).ToArray());
    }

    [TestMethod]
    [Requirement("FR-IMP-450")]
    public void ChartSheet_HasOneChart()
    {
        using Workbook workbook = SheetPackages.Open(DrawingPackages.Package(
            [new TestSheet("Data"), new TestSheet("Figure", "chartsheet")],
            [DrawingPackages.Rows(1, 2, 3), string.Empty],
            [[], [new TestChart("Chart 1", DrawingPackages.Absolute(0, 0, 9_144_000, 6_858_000), DrawingPackages.BarChart())]]));

        Assert.IsEmpty(workbook.Worksheets[0].Charts);
        WorkbookChartInfo chart = workbook.Worksheets[1].Charts.Single();
        Assert.AreEqual("bar", chart.ChartKind);
        AssertBounds(chart, 0, 0, 720, 540);
    }

    [TestMethod]
    [Requirement("FR-IMP-453")]
    public void Anchor_LeavesOutHiddenRowsAndColumns()
    {
        using Workbook workbook = SheetPackages.Open(DrawingPackages.Package(
            [new TestSheet("Data")],
            ["<cols><col min=\"2\" max=\"2\" width=\"9.140625\" hidden=\"1\"/><col min=\"4\" max=\"4\" width=\"9.140625\"/></cols><sheetData><row r=\"3\" ht=\"40\" customHeight=\"1\"/><row r=\"4\" hidden=\"1\"/></sheetData>"],
            [[new TestChart("Chart 1", DrawingPackages.TwoCells(1, 1, 4, 5), DrawingPackages.BarChart())]]));

        AssertBounds(workbook.Worksheets[0].Charts[0], 61 * 0.75, 15, (61 + 64) * 0.75, 15 + 40 + 15);
    }

    [TestMethod]
    [Requirement("FR-IMP-450")]
    public void Find_TakesTheNameOrThePosition()
    {
        using Workbook workbook = Open(
            new TestChart("Sales", DrawingPackages.OneCell(0, 0, 1, 1), DrawingPackages.BarChart()), new TestChart("Costs", DrawingPackages.OneCell(0, 0, 1, 1), DrawingPackages.BarChart()));

        Assert.AreEqual("Costs", Find(new WorkbookChartSelector("data", "COSTS")));
        Assert.AreEqual("Costs", Find(new WorkbookChartSelector("Data", Index: 1)));
        Assert.AreEqual("Sales", Find(new WorkbookChartSelector("Data")));
        Assert.IsNull(Find(new WorkbookChartSelector("Data", Index: 2)));
        Assert.IsNull(Find(new WorkbookChartSelector("Data", Index: -1)));
        Assert.IsNull(Find(new WorkbookChartSelector("Data", "Other")));
        Assert.IsNull(Find(new WorkbookChartSelector("Other")));

        string? Find(WorkbookChartSelector selector)
        {
            return workbook.Read(() => WorkbookDrawings.Find(workbook, selector, out _)?.Info.Name);
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-450")]
    public void DamagedDrawing_GivesTheChartsBeforeTheDamage()
    {
        WorkbookOpenOptions options = SheetPackages.Collect(out CollectingDiagnosticsSink sink);
        using Workbook workbook = SheetPackages.Open(DrawingPackages.OneChart("<c:chartSpace", anchor: DrawingPackages.OneCell(0, 0, 914_400, 914_400)), options);

        Assert.AreEqual("unknown", workbook.Worksheets[0].Charts.Single().ChartKind);
        Assert.AreEqual("PS1607", SheetPackages.Codes(sink));
    }

    private static Workbook Open(params TestChart[] charts)
    {
        return SheetPackages.Open(DrawingPackages.Package([new TestSheet("Data")], [DrawingPackages.Rows(10, 20, 30)], [charts]));
    }

    private static void AssertBounds(WorkbookChartInfo chart, double x, double y, double width, double height)
    {
        Assert.AreEqual(x, chart.AnchorBounds.X.ToPoints(), 1e-9);
        Assert.AreEqual(y, chart.AnchorBounds.Y.ToPoints(), 1e-9);
        Assert.AreEqual(width, chart.AnchorBounds.Width.ToPoints(), 1e-9);
        Assert.AreEqual(height, chart.AnchorBounds.Height.ToPoints(), 1e-9);
    }
}
