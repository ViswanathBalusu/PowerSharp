// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of reading the data of an imported chart again (T31.20.07, FR-IMP-461).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ChartRefreshTests
{
    private static readonly Fill s_red = Fill.Solid(ColorSpec.FromSrgb(new Rgb24(255, 0, 0)));

    private static byte[] Book(int categories, double factor, params string[] series)
    {
        string rows = "<sheetData><row r=\"1\">" + string.Concat(series.Select(static (name, s) => "<c r=\"" + (char)('B' + s) + "1\" t=\"str\"><v>" + name + "</v></c>")) + "</row>"
            + string.Concat(Enumerable.Range(1, categories).Select(row => "<row r=\"" + (row + 1) + "\"><c r=\"A" + (row + 1) + "\" t=\"str\"><v>c" + row + "</v></c>"
                + string.Concat(series.Select((_, s) => System.FormattableString.Invariant($"<c r=\"{(char)('B' + s)}{row + 1}\"><v>{row * factor * (s + 1)}</v></c>"))) + "</row>")) + "</sheetData>";
        string last = (categories + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        string chart = "<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart><c:plotArea><c:layout/><c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/>"
            + string.Concat(series.Select((_, s) => "<c:ser><c:idx val=\"" + s + "\"/><c:order val=\"" + s + "\"/><c:tx><c:strRef><c:f>Data!$" + (char)('B' + s) + "$1</c:f></c:strRef></c:tx><c:cat><c:strRef><c:f>Data!$A$2:$A$" + last
                + "</c:f></c:strRef></c:cat><c:val><c:numRef><c:f>Data!$" + (char)('B' + s) + "$2:$" + (char)('B' + s) + "$" + last + "</c:f></c:numRef></c:val></c:ser>"))
            + "<c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart><c:catAx><c:axId val=\"1\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:catAx>"
            + "<c:valAx><c:axId val=\"2\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx></c:plotArea></c:chart></c:chartSpace>";
        return DrawingPackages.OneChart(chart, rows);
    }

    private static string Show(Chart chart)
    {
        return string.Join('|', chart.Series.Select(static series => series.GetEffectiveName() + ":" + string.Join(' ', Enumerable.Range(0, series.PointCount).Select(index =>
            System.FormattableString.Invariant($"{series.Categories.GetValue(index, 0).Text}={series.Values.GetValue(index, 0).Number}")))));
    }

    private static ChartFrame Import(ImportHost host, byte[] book, EmbeddedWorkbookPolicy policy = EmbeddedWorkbookPolicy.Full)
    {
        using Workbook workbook = SheetPackages.Open(book);
        ChartFrame frame = ChartImportTests.Import(host, workbook, new WorkbookChartImportOptions { RecordProvenance = true, EmbedWorkbook = policy }).Chart;
        frame.Chart.Series[0].Format.Fill = s_red;
        return frame;
    }

    private static ImportReport Refresh(ChartFrame frame, byte[] book, WorkbookRefreshOptions? options = null)
    {
        using Workbook workbook = SheetPackages.Open(book);
        return WorkbookImporter.Refresh(frame, workbook, options);
    }

    [TestMethod]
    [Requirement("FR-IMP-461")]
    [DataRow(EmbeddedWorkbookPolicy.Full)]
    [DataRow(EmbeddedWorkbookPolicy.ReferencedRangesOnly)]
    public void ChangedValues_GoToTheCachesAndTheWorkbook(EmbeddedWorkbookPolicy policy)
    {
        using var host = new ImportHost();
        ChartFrame frame = Import(host, Book(2, 1, "One"), policy);
        Assert.AreEqual("One:c1=1 c2=2", Show(frame.Chart));
        ImportReport report = Refresh(frame, Book(2, 5, "First"));
        Assert.AreEqual("First:c1=5 c2=10", Show(frame.Chart));
        Assert.AreEqual(s_red, frame.Chart.Series[0].Format.Fill);
        Assert.AreEqual("chart:Data!Chart 1", report.Units.Single().Unit);
        Assert.AreEqual(10, frame.Chart.Data.GetWorkbook().Worksheets[0][2, 1].Value.Number);
        _ = frame.Chart.Data.Refresh();
        Assert.AreEqual("First:c1=5 c2=10", Show(frame.Chart));
    }

    [TestMethod]
    [Requirement("FR-IMP-461")]
    public void AddedSeries_AndRemovedOnes_AreReported()
    {
        using var host = new ImportHost();
        ChartFrame frame = Import(host, Book(2, 1, "One"));
        ImportReport more = Refresh(frame, Book(2, 1, "One", "Two"));
        Assert.AreEqual("One:c1=1 c2=2|Two:c1=2 c2=4", Show(frame.Chart));
        string[] expected = ["chart:Data!Chart 1", "addedSeries:Two"];
        CollectionAssert.AreEqual(expected, more.Units.Select(static unit => unit.Unit).ToArray());

        ImportReport less = Refresh(frame, Book(2, 1, "One"));
        Assert.AreEqual("One:c1=1 c2=2", Show(frame.Chart));
        string[] expected2 = ["chart:Data!Chart 1", "removedSeries:Two"];
        CollectionAssert.AreEqual(expected2, less.Units.Select(static unit => unit.Unit).ToArray());
        Assert.AreEqual(s_red, frame.Chart.Series[0].Format.Fill);
        _ = host.Save();
    }

    [TestMethod]
    [Requirement("FR-IMP-461")]
    public void ARemovedCategory_LeavesTheChart()
    {
        using var host = new ImportHost();
        ChartFrame frame = Import(host, Book(3, 1, "One"));
        _ = Refresh(frame, Book(2, 1, "One"));
        Assert.AreEqual("One:c1=1 c2=2", Show(frame.Chart));
        Assert.AreEqual("Data!$B$2:$B$3", frame.Chart.Series[0].Values.Formula);
    }

    [TestMethod]
    [Requirement("FR-IMP-461")]
    public void TheKindOfWorkbook_StaysUnlessItIsNamed()
    {
        byte[] whole = DrawingPackages.Package(
            [new TestSheet("Data"), new TestSheet("Private")], ["<sheetData><row r=\"2\"><c r=\"B2\"><v>1</v></c></row></sheetData>", "<sheetData><row r=\"1\"><c r=\"A1\"><v>4711</v></c></row></sheetData>"],
            [[new TestChart("Chart 1", DrawingPackages.TwoCells(3, 1, 9, 16), DrawingPackages.BarChart())], []]);
        using var host = new ImportHost();
        Assert.AreEqual(1, Sheets(Import(host, whole, EmbeddedWorkbookPolicy.ReferencedRangesOnly), null));
        Assert.AreEqual(2, Sheets(Import(host, whole), null));
        Assert.AreEqual(1, Sheets(Import(host, whole), EmbeddedWorkbookPolicy.ReferencedRangesOnly));
        ChartFrame none = Import(host, whole, EmbeddedWorkbookPolicy.None);
        _ = Refresh(none, whole);
        Assert.AreEqual(ChartDataSourceKind.None, none.Chart.Data.SourceKind);

        int Sheets(ChartFrame frame, EmbeddedWorkbookPolicy? policy)
        {
            _ = Refresh(frame, whole, new WorkbookRefreshOptions { EmbedWorkbook = policy });
            return frame.Chart.Data.GetWorkbook().Worksheets.Count;
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-461")]
    public void AMissingChart_ChangesNothing()
    {
        using var host = new ImportHost();
        ChartFrame frame = Import(host, Book(2, 1, "One"));
        byte[] before = host.Save();
        _ = Assert.ThrowsExactly<ArgumentException>(() => Refresh(frame, SheetPackages.File("<sheetData/>")));
        CollectionAssert.AreEqual(before, host.Save());
    }
}
