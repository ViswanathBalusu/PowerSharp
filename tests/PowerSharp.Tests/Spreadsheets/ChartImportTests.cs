// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;
using PowerSharp.Tests.Formats.Pptx.Tables;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of the import of charts (T31.27.05, FR-IMP-452, FR-IMP-453, FR-IMP-459, FR-IMP-460).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ChartImportTests
{
    private const string User = "<c:userShapes xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:cdr=\"http://schemas.openxmlformats.org/drawingml/2006/chartDrawing\">"
        + "<cdr:relSizeAnchor><cdr:from><cdr:x>0.1</cdr:x><cdr:y>0.1</cdr:y></cdr:from><cdr:to><cdr:x>0.4</cdr:x><cdr:y>0.3</cdr:y></cdr:to><cdr:sp macro=\"\" textlink=\"\"><cdr:nvSpPr><cdr:cNvPr id=\"2\" name=\"Note\"/><cdr:cNvSpPr/></cdr:nvSpPr>"
        + "<cdr:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"10\" cy=\"10\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></cdr:spPr>"
        + "<cdr:style><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"1\"><a:schemeClr val=\"accent2\"/></a:fillRef><a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef><a:fontRef idx=\"minor\"><a:schemeClr val=\"lt1\"/></a:fontRef></cdr:style>"
        + "<cdr:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Hello</a:t></a:r></a:p></cdr:txBody></cdr:sp></cdr:relSizeAnchor></c:userShapes>";

    public static IEnumerable<object[]> Types => ChartTypes.All.Where(static type => type is not (ChartType.Combination or ChartType.Unknown)).Select(static type => new object[] { type });

    [TestMethod]
    [Requirement("FR-IMP-452")]
    [DynamicData(nameof(Types))]
    public void EveryType_IsTheChartOfTheWorkbook(ChartType type)
    {
        (byte[] deck, byte[] file) = ChartWorkbooks.Of(type);
        using Workbook workbook = SheetPackages.Open(file, SheetPackages.Collect(out CollectingDiagnosticsSink sink));
        using var host = new ImportHost();
        ChartFrame frame = Import(host, workbook).Chart;
        Assert.AreEqual(type, frame.Chart.Type);

        byte[] saved = host.Save();
        TableHarness.AssertXml(ChartWorkbooks.WithoutData(ImportHost.Part(deck, ChartWorkbooks.ChartPart(deck))), ChartWorkbooks.WithoutData(ImportHost.Part(saved, ChartWorkbooks.ChartPart(saved))), type.ToString());
        foreach (string name in new[] { "ppt/charts/style", "ppt/charts/colors" })
        {
            string part = ImportHost.Names(deck, name).Single();
            CollectionAssert.AreEqual(ImportHost.Bytes(deck, part), ImportHost.Bytes(saved, ImportHost.Names(saved, name).Single()), name);
        }

        Chart expected = ChartDeck.FrameOf(Presentation.Load(new MemoryStream(deck))).Chart;
        Chart actual = ChartDeck.FrameOf(Presentation.Load(new MemoryStream(saved))).Chart;
        Assert.AreEqual((DataCharts.Refs(expected), DataCharts.Values(expected)), (DataCharts.Refs(actual), DataCharts.Values(actual)));
        Assert.AreEqual(string.Empty, SheetPackages.Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMP-453")]
    public void TheChart_HasTheSizeOfItsAnchor_OrOfTheBounds()
    {
        using Workbook workbook = SheetPackages.Open(DrawingPackages.OneChart(DrawingPackages.BarChart(), anchor: DrawingPackages.OneCell(3, 1, 3_000_000, 2_000_000)));
        using var host = new ImportHost();
        ChartFrame frame = Import(host, workbook).Chart;
        Assert.AreEqual(ContentArea.GetTopLeft(host.Shapes, host.Presentation), frame.Transform!.Offset);
        Assert.AreEqual(new Size2D(new Length(3_000_000), new Length(2_000_000)), frame.Transform.Extent);
        Assert.AreEqual("Chart 1", frame.Name);
        Assert.AreEqual("About Chart 1", frame.AltText);

        var bounds = new Rect2D(new Length(10), new Length(20), new Length(1_000_000), Length.Zero);
        ChartFrame placed = Import(host, workbook, new WorkbookChartImportOptions { Bounds = bounds }).Chart;
        Assert.AreEqual(bounds.Location, placed.Transform!.Offset);
        Assert.AreEqual(new Size2D(new Length(1_000_000), new Length(2_000_000)), placed.Transform.Extent);
    }

    [TestMethod]
    [Requirement("FR-IMP-451")]
    public void AMissingChartOrSheet_IsRefused_WithTheNamesThatExist()
    {
        using Workbook workbook = SheetPackages.Open(DrawingPackages.OneChart(DrawingPackages.BarChart()));
        using var host = new ImportHost();
        ArgumentException chart = Assert.ThrowsExactly<ArgumentException>(() => WorkbookImporter.ImportChart(host.Shapes, workbook, new WorkbookChartSelector("Data", "Other")));
        StringAssert.Contains(chart.Message, "'Chart 1'");
        ArgumentException index = Assert.ThrowsExactly<ArgumentException>(() => WorkbookImporter.ImportChart(host.Shapes, workbook, new WorkbookChartSelector("Data", Index: 3)));
        StringAssert.Contains(index.Message, "'Chart 1'");
        ArgumentException sheet = Assert.ThrowsExactly<ArgumentException>(() => WorkbookImporter.ImportChart(host.Shapes, workbook, new WorkbookChartSelector("Other")));
        StringAssert.Contains(sheet.Message, "'Data'");
        Assert.AreEqual(0, host.Shapes.Count);
        Assert.AreEqual("Chart 1", WorkbookImporter.ImportChart(host.Shapes, workbook, new WorkbookChartSelector("data", "CHART 1")).Chart.Name);
    }

    [TestMethod]
    [Requirement("FR-IMP-459")]
    public void APivotChart_BecomesAPlainChart()
    {
        string part = DrawingPackages.BarChart(beforeChart: "<c:pivotSource><c:name>[Book1.xlsx]Data!PivotTable1</c:name><c:fmtId val=\"0\"/></c:pivotSource>");
        using Workbook workbook = SheetPackages.Open(DrawingPackages.OneChart(part), SheetPackages.Collect(out CollectingDiagnosticsSink sink));
        using var host = new ImportHost();
        WorkbookChartImportResult result = Import(host, workbook, new WorkbookChartImportOptions { RefreshCaches = false });

        Assert.AreEqual("PS3153", SheetPackages.Codes(sink));
        Assert.AreEqual(1, result.Report.DiagnosticCounts["PS3153"]);
        Assert.IsFalse(result.Chart.Chart.IsPivotChart);
        byte[] saved = host.Save();
        XElement chart = ImportHost.Part(saved, ChartWorkbooks.ChartPart(saved));
        Assert.IsFalse(chart.Descendants().Any(static element => element.Name.LocalName == "pivotSource"));
        string[] expected = ["10", "20", "30"];
        CollectionAssert.AreEqual(expected, Values(chart));
    }

    [TestMethod]
    [Requirement("FR-IMP-459")]
    public void AChartOfAnotherWorkbook_KeepsItsValues()
    {
        string part = DrawingPackages.BarChart(sheet: "[1]Other", points: "7 8 9");
        using Workbook workbook = SheetPackages.Open(DrawingPackages.OneChart(part), SheetPackages.Collect(out CollectingDiagnosticsSink sink));
        using var host = new ImportHost();
        _ = Import(host, workbook);

        Assert.AreEqual("PS3154", SheetPackages.Codes(sink));
        byte[] saved = host.Save();
        string[] expected = ["7", "8", "9"];
        CollectionAssert.AreEqual(expected, Values(ImportHost.Part(saved, ChartWorkbooks.ChartPart(saved))));
    }

    [TestMethod]
    [Requirement("FR-IMP-460")]
    [DataRow("<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart><c:plotArea><c:futureChart/></c:plotArea></c:chart></c:chartSpace>", false)]
    [DataRow("<c:chartSpace", false)]
    [DataRow("<cx:chartSpace xmlns:cx=\"http://schemas.microsoft.com/office/drawing/2014/chartex\"><cx:chartData/><cx:chart><cx:plotArea><cx:plotAreaRegion><cx:series layoutId=\"future\"/></cx:plotAreaRegion></cx:plotArea></cx:chart></cx:chartSpace>", true)]
    public void AnUnknownType_IsRefused_AndNothingChanges(string part, bool isExtended)
    {
        using Workbook workbook = SheetPackages.Open(DrawingPackages.OneChart(part, isExtended: isExtended), SheetPackages.Collect(out CollectingDiagnosticsSink sink));
        using var host = new ImportHost();
        byte[] before = host.Save();
        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(() => Import(host, workbook));

        Assert.AreEqual("PS3153", exception.Code.ToString());
        StringAssert.Contains(SheetPackages.Codes(sink), "PS3153");
        CollectionAssert.AreEqual(before, host.Save());
    }

    [TestMethod]
    [Requirement("FR-IMP-452")]
    [Requirement("SR-IMP-112")]
    public void UserShapes_AreImported()
    {
        using Workbook workbook = SheetPackages.Open(WithUserShapes());
        using var host = new ImportHost();
        ChartFrame frame = Import(host, workbook).Chart;
        Assert.AreEqual(1, frame.Chart.UserShapes!.Shapes.Count);

        byte[] saved = host.Save();
        XElement drawing = ImportHost.Part(saved, ImportHost.Names(saved, "ppt/drawings/drawing").Single());
        Assert.AreEqual("Hello", drawing.Descendants(ImportHost.A + "t").Single().Value);
    }

    [TestMethod]
    [Requirement("FR-IMP-452")]
    public void ExtendedCharts_OfExcel_GetTheCellsThatTheirNamesStandFor()
    {
        const string Part = "<cx:chartSpace xmlns:cx=\"http://schemas.microsoft.com/office/drawing/2014/chartex\"><cx:chartData><cx:data id=\"0\"><cx:strDim type=\"cat\"><cx:f>_xlchart.v1.0</cx:f></cx:strDim>"
            + "<cx:numDim type=\"val\"><cx:f>_xlchart.v1.2</cx:f></cx:numDim></cx:data></cx:chartData><cx:chart><cx:plotArea><cx:plotAreaRegion><cx:series layoutId=\"waterfall\"><cx:tx><cx:txData><cx:f>_xlchart.v1.1</cx:f></cx:txData></cx:tx>"
            + "<cx:dataId val=\"0\"/></cx:series></cx:plotAreaRegion></cx:plotArea></cx:chart></cx:chartSpace>";
        byte[] file = ChartWorkbooks.Edit(DrawingPackages.OneChart(Part, isExtended: true), "xl/workbook.xml", static text => text.Replace(
            "</sheets>",
            "</sheets><definedNames><definedName name=\"_xlchart.v1.0\" hidden=\"1\">Data!$A$2:$A$4</definedName><definedName name=\"_xlchart.v1.1\" hidden=\"1\">Data!$B$1</definedName>"
                + "<definedName name=\"_xlchart.v1.2\" hidden=\"1\">Data!$B$2:$B$4</definedName></definedNames>",
            StringComparison.Ordinal));
        using Workbook workbook = SheetPackages.Open(file);
        using var host = new ImportHost();
        Chart chart = Import(host, workbook, new WorkbookChartImportOptions { RefreshCaches = false }).Chart.Chart;

        Assert.AreEqual(ChartType.Waterfall, chart.Type);
        ChartSeries series = chart.Series.Single();
        Assert.AreEqual("Data!$B$2:$B$4", series.Values.Formula);
        CollectionAssert.AreEqual(new[] { 10d, 20, 30 }, Enumerable.Range(0, 3).Select(index => series.Values.GetValue(index, 0).Number).ToArray());
        Assert.AreEqual("c2", series.Categories.GetValue(1, 0).Text);
    }

    [TestMethod]
    [Requirement("FR-IMP-452")]
    public void ProvenanceAndReport_NameTheChart()
    {
        using Workbook workbook = SheetPackages.Open(DrawingPackages.OneChart(DrawingPackages.BarChart()));
        using var host = new ImportHost();
        WorkbookChartImportResult result = Import(host, workbook, new WorkbookChartImportOptions { RecordProvenance = true });
        Assert.AreEqual("chart:Data!Chart 1", result.Report.Units.Single().Unit);
        Assert.IsTrue(ProvenanceTags.TryRead(result.Chart.CustomData, out ImportProvenance? provenance));
        Assert.AreEqual("Data!Chart 1", provenance.Chart);
    }

    internal static byte[] WithUserShapes(params TestWorkbookPart[] parts)
    {
        string part = DrawingPackages.BarChart(after: "<c:userShapes r:id=\"rId1\"/>");
        return DrawingPackages.Package(
            [new TestSheet("Data")], [DrawingPackages.Rows(10, 20, 30)], [[new TestChart("Chart 1", DrawingPackages.TwoCells(3, 1, 9, 16), part, false, User)]], parts);
    }

    internal static WorkbookChartImportResult Import(ImportHost host, Workbook workbook, WorkbookChartImportOptions? options = null)
    {
        return WorkbookImporter.ImportChart(host.Shapes, workbook, new WorkbookChartSelector(workbook.Worksheets[0].Name), options);
    }

    internal static string[] Values(XElement chart)
    {
        return [.. chart.Descendants().Where(static element => element.Name.LocalName == "numCache").First().Descendants().Where(static element => element.Name.LocalName == "v").Select(static element => element.Value)];
    }
}
