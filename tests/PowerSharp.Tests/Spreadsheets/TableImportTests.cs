// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of the rows, columns, size and place of tables that are made of ranges (T31.27.01, FR-IMP-440, FR-IMP-448).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TableImportTests
{
    // Column widths of 5, 10 and 20 characters with the digit width 7 are 40, 75 and 145 px; column B is hidden, and so is row 2.
    private const string Sheet = "<sheetFormatPr defaultRowHeight=\"15\"/><cols><col min=\"1\" max=\"1\" width=\"5\" customWidth=\"1\"/><col min=\"2\" max=\"2\" width=\"10\" hidden=\"1\" customWidth=\"1\"/>"
        + "<col min=\"3\" max=\"3\" width=\"20\" customWidth=\"1\"/></cols><sheetData><row r=\"1\"><c r=\"A1\"><v>11</v></c><c r=\"B1\"><v>12</v></c><c r=\"C1\"><v>13</v></c></row>"
        + "<row r=\"2\" hidden=\"1\"><c r=\"A2\"><v>21</v></c></row><row r=\"3\" ht=\"30\" customHeight=\"1\"><c r=\"A3\"><v>31</v></c><c r=\"C3\"><v>33</v></c></row></sheetData>";

    [TestMethod]
    [Requirement("FR-IMP-440")]
    public void HiddenRowsAndColumns_AreLeftOut_UnlessAskedFor()
    {
        using Workbook workbook = SheetPackages.Open(Sheet);
        using var host = new ImportHost();
        Table shown = host.Table(workbook, "Sheet1!A1:C3");
        Table all = host.Table(workbook, "Sheet1!A1:C3", new WorkbookTableImportOptions { IncludeHidden = true });

        Assert.AreEqual("11|13/31|33", Text(shown));
        Assert.AreEqual("11|12|13/21||/31||33", Text(all));
        CollectionAssert.AreEqual(
            new[] { workbook.Worksheets[0].Columns[0].Size, workbook.Worksheets[0].Columns[2].Size }, shown.Columns.Select(static column => column.Width).ToArray());
        CollectionAssert.AreEqual(new[] { Length.FromPoints(15), Length.FromPoints(30) }, shown.Rows.Select(static row => row.Height).ToArray());
        Assert.AreEqual(2, host.Shapes.Count);
    }

    [TestMethod]
    [Requirement("FR-IMP-440")]
    public void Bounds_PlaceAndScaleTheTable_InBothDirectionsAlike()
    {
        using Workbook workbook = SheetPackages.Open(Sheet);
        using var host = new ImportHost();
        Table plain = host.Table(workbook, "A1:C3");
        long width = plain.Columns.Sum(static column => column.Width.Emu);
        long height = plain.Rows.Sum(static row => row.Height.Emu);
        var place = new Point2D(new Length(1_000), new Length(2_000));

        // Twice as wide and five times as high: the smaller factor counts.
        Table scaled = host.Table(workbook, "A1:C3", new WorkbookTableImportOptions { Bounds = new Rect2D(place, new Size2D(new Length(width * 2), new Length(height * 5))) });
        Assert.AreEqual(place, scaled.Transform!.Offset);
        CollectionAssert.AreEqual(plain.Columns.Select(static column => column.Width.Emu * 2).ToArray(), scaled.Columns.Select(static column => column.Width.Emu).ToArray());
        CollectionAssert.AreEqual(plain.Rows.Select(static row => row.Height.Emu * 2).ToArray(), scaled.Rows.Select(static row => row.Height.Emu).ToArray());
        Assert.AreEqual(Length.FromPoints(22), scaled[0, 0].TextBody!.Paragraphs[0].Runs.First().Properties.Size);

        // Half as high, and the width is not bounded.
        Table low = host.Table(workbook, "A1:C3", new WorkbookTableImportOptions { Bounds = new Rect2D(place, new Size2D(Length.Zero, new Length(height / 2))) });
        Assert.AreEqual(height / 2, low.Rows.Sum(static row => row.Height.Emu));

        Table same = host.Table(
            workbook, "A1:C3", new WorkbookTableImportOptions { ScaleToFitBounds = false, Bounds = new Rect2D(place, new Size2D(new Length(width * 2), new Length(height * 5))) });
        Assert.AreEqual(place, same.Transform!.Offset);
        Assert.AreEqual(width, same.Columns.Sum(static column => column.Width.Emu));
    }

    [TestMethod]
    [Requirement("FR-IMP-440")]
    public void WithoutBounds_TheTableIsAtTheContentPlaceholder_OrAtAMargin()
    {
        using Workbook workbook = SheetPackages.Open(Sheet);
        using var host = new ImportHost();
        Point2D margin = ContentArea.GetTopLeft(host.Shapes, host.Presentation);
        Table table = host.Table(workbook, "A1:C3");
        Assert.AreEqual(margin, table.Transform!.Offset);
        Assert.IsTrue(margin.X > Length.Zero && margin.Y > Length.Zero);
    }

    [TestMethod]
    [Requirement("FR-IMP-448")]
    public void ALimitOrABadRange_IsRefused_BeforeAnythingChanges()
    {
        using Workbook workbook = SheetPackages.Open(Sheet);
        using var host = new ImportHost();
        byte[] before = host.Save();

        ArgumentException tooMany = Assert.ThrowsExactly<ArgumentException>(() => host.Table(workbook, "A1:C3", new WorkbookTableImportOptions { MaxCells = 3 }));
        Assert.AreEqual("range", tooMany.ParamName);
        StringAssert.Contains(tooMany.Message, "4 cells");
        _ = Assert.ThrowsExactly<ArgumentException>(() => host.Table(workbook, "A1:CV103"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => host.Table(workbook, "Missing!A1"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => host.Table(workbook, "B1:B3"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => host.Table(workbook, "A1", new WorkbookTableImportOptions { MaxCells = 0 }));
        _ = Assert.ThrowsExactly<ArgumentException>(
            () => host.Table(workbook, "A1", new WorkbookTableImportOptions { Bounds = new Rect2D(Point2D.Zero, new Size2D(new Length(-1), Length.Zero)) }));

        Assert.AreEqual(0, host.Shapes.Count);
        CollectionAssert.AreEqual(before, host.Save());
        Assert.AreEqual("11|13/31|33", Text(host.Table(workbook, "A1:C3", new WorkbookTableImportOptions { MaxCells = 4 })));
    }

    [TestMethod]
    [Requirement("FR-IMP-440")]
    public void TheReport_NamesTheRangeAndTheTable_AndProvenanceIsOnlyRecordedWhenAskedFor()
    {
        using Workbook workbook = SheetPackages.Open(Sheet);
        using var host = new ImportHost();
        WorkbookTableImportResult result = WorkbookImporter.ImportTable(host.Shapes, workbook, "a1:c3");

        ImportedUnitReport unit = result.Report.Units.Single();
        Assert.AreEqual("range:Sheet1!A1:C3", unit.Unit);
        Assert.AreEqual(1, unit.Tables);
        Assert.IsNotNull(unit.Created);
        Assert.AreEqual(ImportSourceKind.Workbook, result.Report.Source);
        Assert.IsFalse(host.SavedFrame().Descendants().Any(static element => element.Name.LocalName == "custDataLst"));

        Table recorded = host.Table(workbook, "A1:C3", new WorkbookTableImportOptions { RecordProvenance = true });
        Assert.IsTrue(ProvenanceTags.TryRead(recorded.CustomData, out ImportProvenance? provenance));
        Assert.AreEqual("Sheet1!A1:C3", provenance.Range);
        Assert.AreEqual(ImportSourceKind.Workbook, provenance.Kind);
    }

    [TestMethod]
    [Requirement("FR-IMP-440")]
    public void Csv_BecomesATable()
    {
        using var workbook = Workbook.FromCsv(new StringReader("Name,Amount\nNorth,\"1,5\"\n"));
        using var host = new ImportHost();
        Assert.AreEqual("Name|Amount/North|1,5", Text(host.Table(workbook, "Sheet1!A1:B2")));
        XElement[] texts = [.. host.SavedFrame().Descendants(ImportHost.A + "t")];
        string[] expected = ["Name", "Amount", "North", "1,5"];
        CollectionAssert.AreEqual(expected, texts.Select(static text => text.Value).ToArray());
    }

    private static string Text(Table table)
    {
        return string.Join('/', table.Rows.Select((row, r) => string.Join('|', table.Columns.Select((column, c) => table[r, c].TextBody?.GetPlainText() ?? string.Empty))));
    }
}
