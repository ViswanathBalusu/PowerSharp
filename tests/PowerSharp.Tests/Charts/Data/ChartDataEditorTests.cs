// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Data;

/// <summary>The path of every data edit (T16.17.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-250")]
[Requirement("FR-CHM-259")]
[Requirement("FR-CHM-260")]
[Requirement("FR-CHM-261")]
public sealed class ChartDataEditorTests
{
    [TestMethod]
    public void NewChart_HasCellsReferencesCachesAndATable()
    {
        Chart chart = DataCharts.Small();

        Assert.AreEqual("B1:A2:A3:B2:B3 C1:A2:A3:C2:C3", DataCharts.Refs(chart));
        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
        Assert.AreEqual("a,b", DataCharts.Labels(chart));
        Assert.AreEqual("Column1 North South / a 1 3 / b 2 4", DataCharts.Cells(chart, 3, 3));
        SpreadsheetTable table = Assert.ContainsSingle(chart.Data.GetWorkbook().Worksheets[0].Tables);
        Assert.AreEqual((0, 0, 2, 2), (table.Range.Start.Row, table.Range.Start.Column, table.Range.End.Row, table.Range.End.Column));
    }

    [TestMethod]
    public void Edit_IsOneVersion_AndOneUndo()
    {
        Chart chart = DataCharts.Small();
        Presentation presentation = chart.Presentation!;
        long version = presentation.Version;

        chart.Series[0].SetValues([10, 20, 30]);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual("Column1 North South / a 10 3 / b 20 4 / _ 30 _", DataCharts.Cells(chart, 4, 3));

        _ = presentation.History!.Undo();

        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
        Assert.AreEqual("Column1 North South / a 1 3 / b 2 4 / _ _ _", DataCharts.Cells(chart, 4, 3));
        Assert.AreEqual(2, chart.Data.GetWorkbook().Worksheets[0].Tables[0].Range.End.Row);

        _ = presentation.History!.Redo();

        Assert.AreEqual("North 10,20,30 / South 3,4", DataCharts.Values(chart));
        Assert.AreEqual("Column1 North South / a 10 3 / b 20 4 / _ 30 _", DataCharts.Cells(chart, 4, 3));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void FailedEdit_LeavesCellsReferencesAndCaches(bool isInPresentation)
    {
        Chart chart = DataCharts.Small();
        if (!isInPresentation)
        {
            chart = DataCharts.Copy(chart).Chart;
            Assert.IsNull(chart.Presentation);
        }

        string references = DataCharts.Refs(chart);

        _ = Assert.ThrowsExactly<FormulaSyntaxException>(() => ChartDataEditor.Run(chart, editor =>
        {
            chart.Series[0].SetValues([7, 8, 9]);
            chart.Data.Categories.Set(["x", "y", "z"]);
            chart.Series[1].Values.SetReference("Sheet1!$B$");
        }));

        Assert.AreEqual(references, DataCharts.Refs(chart));
        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
        Assert.AreEqual("Column1 North South / a 1 3 / b 2 4 / _ _ _", DataCharts.Cells(chart, 4, 3));

        // The path is free again.
        chart.Series[0].SetValues([5, 6]);
        Assert.AreEqual("North 5,6 / South 3,4", DataCharts.Values(chart));
    }

    [TestMethod]
    [Requirement("FR-CHM-008")]
    public void PivotChart_IsRefusedWithItsSource()
    {
        var deck = new ChartDeck
        {
            Space = "<c:pivotSource><c:name>[Book.xlsx]Sheet4!PivotTable1</c:name><c:fmtId val=\"0\"/></c:pivotSource><c:chart><c:plotArea><c:pieChart>" + ChartDeck.Series + "</c:pieChart></c:plotArea></c:chart>",
        };
        Chart chart = ChartDeck.FrameOf(deck.Load()).Chart;

        Assert.Contains("[Book.xlsx]Sheet4!PivotTable1", Assert.ThrowsExactly<FeatureNotSupportedException>(() => chart.Series[0].SetValues([1])).Message);
        Assert.Contains("PivotTable1", Assert.ThrowsExactly<FeatureNotSupportedException>(() => chart.Data.Categories.Set(["a"])).Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-340")]
    public void Caches_OfNumbersTextsAndBoth_FollowTheCells()
    {
        Chart chart = DataCharts.Small();
        Worksheet sheet = chart.Data.GetWorkbook().Worksheets[0];
        sheet[1, 0].SetValue(1.5);
        sheet[1, 0].SetNumberFormat("0.00");
        sheet[2, 0].SetValue(2);
        ChartValues categories = chart.Series[0].Categories;

        categories.SetReference("Sheet1!$A$2:$A$3");
        Assert.AreEqual((ChartValueSource.Reference, true, "0.00"), (categories.Source, categories.IsNumeric, categories.FormatCode));

        // Among texts a number has the text of its cell.
        sheet[2, 0].SetValue("two");
        categories.SetReference("Sheet1!$A$2:$A$3");
        Assert.IsFalse(categories.IsNumeric);
        Assert.AreEqual("1.50,two", DataCharts.Text(categories));

        // A text is 0 in the values, as Office writes it, and only #N/A is kept as an error.
        sheet[1, 1].SetValue("text");
        chart.Series[0].Values.SetReference("Sheet1!$B$2:$B$3");
        Assert.AreEqual("0,2", DataCharts.Text(chart.Series[0].Values));
    }

    [TestMethod]
    public void FormulaCells_AreCalculatedAfterAnEdit()
    {
        Chart chart = DataCharts.New(ChartType.ClusteredColumn, new ChartSampleData([new("North", [1, 2]), new("South", [3, 4])]) { Levels = [["a", "b"]] });
        Worksheet sheet = chart.Data.GetWorkbook().Worksheets[0];
        sheet[1, 2].SetFormula("B2*10");
        chart.Series[1].Values.SetReference("Sheet1!$C$2:$C$3");
        bool isEdit = chart.Data.GetWorkbook().Options.Calculation != CalculationMode.Manual;

        chart.Series[0].SetValues([5, 2]);

        Assert.IsTrue(isEdit);
        Assert.AreEqual("North 5,2 / South 50,4", DataCharts.Values(chart));
    }

    [TestMethod]
    [Requirement("FR-CHM-280")]
    public void SavedChart_HasItsWorkbook_WhichIsKeptUntilAnEdit()
    {
        Chart chart = DataCharts.Small();
        byte[] saved = ChartDeck.Save(chart.Presentation!);
        Assert.AreEqual("Microsoft_Excel_Worksheet.xlsx", ChartDeck.Parts(saved, "ppt/embeddings/"));

        Chart again = DataCharts.Reload(chart);
        Assert.AreEqual((ChartDataSourceKind.EmbeddedWorkbook, WorkbookFormat.Xlsx), (again.Data.SourceKind, again.Data.WorkbookFormat));
        Assert.AreEqual("Column1 North South / a 1 3 / b 2 4", DataCharts.Cells(again, 3, 3));
        again.RoundedCorners = true;
        byte[] kept = ChartDeck.Save(again.Presentation!);
        CollectionAssert.AreEqual(ChartDeck.Bytes(saved, "ppt/embeddings/Microsoft_Excel_Worksheet.xlsx"), ChartDeck.Bytes(kept, "ppt/embeddings/Microsoft_Excel_Worksheet.xlsx"));

        again.Series[0].SetName("West");
        Chart last = DataCharts.Reload(again);
        Assert.AreEqual("West 1,2 / South 3,4", DataCharts.Values(last));
        Assert.AreEqual("Column1 West South / a 1 3 / b 2 4", DataCharts.Cells(last, 3, 3));
        Assert.AreEqual("Microsoft_Excel_Worksheet.xlsx", ChartDeck.Parts(ChartDeck.Save(last.Presentation!), "ppt/embeddings/"));
    }

    [TestMethod]
    [Requirement("FR-CHM-270")]
    public void DirectChangeOfACell_IsSaved()
    {
        Chart chart = DataCharts.Reload(DataCharts.Small());
        chart.Data.GetWorkbook().Worksheets[0][1, 1].SetValue(99);

        Assert.AreEqual("Column1 North South / a 99 3 / b 2 4", DataCharts.Cells(DataCharts.Reload(chart), 3, 3));
    }

    [TestMethod]
    [Requirement("FR-CHM-282")]
    public void CopyOfAChart_HasItsOwnWorkbook()
    {
        Chart chart = DataCharts.Small();
        ChartFrame frame = DataCharts.Copy(chart);
        chart.Presentation!.Slides[0].Shapes.Shapes.Add(frame);
        Chart copy = frame.Chart;

        copy.Series[0].SetValues([8, 9]);

        Assert.AreEqual("Column1 North South / a 1 3 / b 2 4", DataCharts.Cells(chart, 3, 3));
        Assert.AreEqual("Column1 North South / a 8 3 / b 9 4", DataCharts.Cells(copy, 3, 3));
        Assert.HasCount(2, ChartDeck.Parts(ChartDeck.Save(chart.Presentation!), "ppt/embeddings/").Split(' '));
    }

    [TestMethod]
    [Requirement("FR-CHM-270")]
    public void MissingAndDamagedWorkbooks_HaveTheirCodes()
    {
        Chart literal = DataCharts.Literal();
        Assert.AreEqual("PS1607", Assert.ThrowsExactly<ChartWorkbookException>(() => literal.Data.GetWorkbook()).Code.ToString());

        Chart damaged = ChartDeck.FrameOf(ChartSaveIntegrationTests.WithParts().Load(new LoadOptions { Charts = new ChartWorkbookOptions { RecoverWorkbookFromCache = false } })).Chart;
        Assert.AreEqual("PS1607", Assert.ThrowsExactly<ChartWorkbookException>(() => damaged.Data.GetWorkbook()).Code.ToString());
    }
}
