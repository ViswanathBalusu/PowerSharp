// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Data;

[TestClass]
public sealed class WorkbookRecoveryTests
{
    private const string Series = "<c:barChart><c:barDir val=\"col\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>"
        + "<c:tx><c:strRef><c:f>Data!$B$1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>North</c:v></c:pt></c:strCache></c:strRef></c:tx>"
        + "<c:cat><c:strRef><c:f>Data!$A$2:$A$3</c:f><c:strCache><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>a</c:v></c:pt><c:pt idx=\"1\"><c:v>b</c:v></c:pt></c:strCache></c:strRef></c:cat>"
        + "<c:val><c:numRef><c:f>Data!$B$2:$B$3</c:f><c:numCache><c:formatCode>0.00</c:formatCode><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>5</c:v></c:pt><c:pt idx=\"1\"><c:v>#N/A</c:v></c:pt></c:numCache></c:numRef></c:val></c:ser>";

    private static ChartDeck Deck()
    {
        return new ChartDeck { PlotArea = "<c:layout/>" + Series + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes };
    }

    [TestMethod]
    public void AMissingWorkbookIsBuiltFromTheCachesAtTheCellsOfTheReferences()
    {
        ChartDeck deck = Deck();
        Chart chart = deck.LoadChart();

        ChartWorkbook workbook = chart.Data.GetWorkbook();

        Worksheet sheet = workbook.Worksheets.Single(static one => one.Name == "Data");
        Assert.AreEqual("North", sheet[0, 1].Value.Text);
        Assert.AreEqual("b", sheet[2, 0].Value.Text);
        Assert.AreEqual(5, sheet[1, 1].Value.Number);
        Assert.AreEqual(CellValueKind.Error, sheet[2, 1].Value.Kind);
        Assert.AreEqual("0.00", sheet[1, 1].NumberFormatCode);
        Assert.IsTrue(chart.Data.IsWorkbookRecovered);
        Assert.Contains("PS1607", deck.Codes);
    }

    [TestMethod]
    public void ARecoveredWorkbookIsSavedOnlyAfterAnEdit()
    {
        Chart chart = Deck().LoadChart();
        _ = chart.Data.GetWorkbook();

        byte[] unchanged = ChartDeck.Save(chart.Presentation!);
        chart.Data.GetWorkbook().Worksheets.Single(static one => one.Name == "Data")[1, 1].SetValue(7.0);
        byte[] changed = ChartDeck.Save(chart.Presentation!);

        Assert.AreEqual(string.Empty, ChartDeck.Parts(unchanged, "ppt/embeddings/"));
        Assert.AreNotEqual(string.Empty, ChartDeck.Parts(changed, "ppt/embeddings/"));
        Chart reloaded = ChartDeck.FrameOf(Presentation.Load(new MemoryStream(changed))).Chart;
        Assert.AreEqual(7, reloaded.Series[0].Values.GetValue(0, 0).Number);
        Assert.AreEqual(ChartDataSourceKind.EmbeddedWorkbook, reloaded.Data.SourceKind);
        Assert.IsFalse(reloaded.Data.IsWorkbookRecovered);
    }

    [TestMethod]
    public void WithoutRecoveryAMissingWorkbookIsAnError()
    {
        Chart chart = Deck().LoadChart(new LoadOptions { Charts = new ChartWorkbookOptions { RecoverWorkbookFromCache = false } });

        ChartWorkbookException error = Assert.ThrowsExactly<ChartWorkbookException>(() => chart.Data.GetWorkbook());

        Assert.AreEqual("PS1607", error.Code.ToString());
    }

    [TestMethod]
    public void ADamagedWorkbookIsReplacedByTheRecoveredOneWhenItIsEdited()
    {
        ChartDeck deck = Deck();
        deck.More = static (builder, slide, chart) =>
        {
            _ = chart.AddRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/package", "../embeddings/book.xlsx", id: "rId1");
            _ = builder.AddPart("/ppt/embeddings/book.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", new byte[] { 1, 2, 3 });
        };
        deck.Space = "<c:chart><c:plotArea>" + deck.PlotArea + "</c:plotArea></c:chart><c:externalData r:id=\"rId1\"><c:autoUpdate val=\"0\"/></c:externalData>";
        Chart chart = deck.LoadChart();

        using var copy = new MemoryStream();
        chart.Data.CopyWorkbookTo(copy);
        chart.Data.GetWorkbook().Worksheets.Single(static one => one.Name == "Data")[1, 1].SetValue(7.0);
        byte[] saved = ChartDeck.Save(chart.Presentation!);

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, copy.ToArray());
        Assert.AreEqual(7, ChartDeck.FrameOf(Presentation.Load(new MemoryStream(saved))).Chart.Data.GetWorkbook().Worksheets.Single(static one => one.Name == "Data")[1, 1].Value.Number);
    }

    [TestMethod]
    public void CreateWorkbookFromCachesGivesLiteralValuesCells()
    {
        Chart chart = DataCharts.Literal();

        chart.Data.CreateWorkbookFromCaches();

        Assert.AreEqual(ChartDataSourceKind.EmbeddedWorkbook, chart.Data.SourceKind);
        Assert.AreEqual("_ North / a 1 / b 2", DataCharts.Cells(chart, 3, 2));
        Assert.AreEqual("B1:A2:A3:B2:B3", DataCharts.Refs(chart));
    }
}
