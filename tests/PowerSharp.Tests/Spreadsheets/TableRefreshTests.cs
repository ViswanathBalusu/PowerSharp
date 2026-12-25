// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of reading the range of an imported table again (T31.20.06, FR-IMP-449).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TableRefreshTests
{
    /// <summary>A worksheet whose first and last cell have a value.</summary>
    internal const string LastCell = "<sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>first</v></c></row><row r=\"1048576\"><c r=\"XFD1048576\" t=\"str\"><v>last</v></c></row></sheetData>";

    private static readonly WorkbookTableImportOptions s_record = new() { RecordProvenance = true };

    private static byte[] Book(string range, params string[][] rows)
    {
        string cells = string.Concat(rows.Select(static (row, r) => "<row r=\"" + (r + 1) + "\">"
            + string.Concat(row.Select((text, c) => "<c r=\"" + (char)('A' + c) + (r + 1) + "\" t=\"str\"><v>" + text + "</v></c>")) + "</row>"));
        return SheetPackages.File("<sheetData>" + cells + "</sheetData>", "<definedName name=\"Area\">" + range + "</definedName>");
    }

    private static string Texts(Table table)
    {
        return string.Join('|', table.Rows.Select(static row => string.Join(',', row.Cells.Select(static cell => cell.TextBody?.GetPlainText()))));
    }

    private static Table Import(ImportHost host, byte[] book, string range = "Area")
    {
        using Workbook workbook = SheetPackages.Open(book);
        return host.Table(workbook, range, s_record);
    }

    private static ImportReport Refresh(Table table, byte[] book, WorkbookRefreshOptions? options = null)
    {
        using Workbook workbook = SheetPackages.Open(book);
        return WorkbookImporter.Refresh(table, workbook, options);
    }

    [TestMethod]
    [Requirement("FR-IMP-449")]
    public void ChangedCells_AreWritten_AndKeepTheirFormatting()
    {
        using var host = new ImportHost();
        Table table = Import(host, Book("Data!$A$1:$B$2", ["a", "b"], ["c", "d"]));
        Fill red = Fill.Solid(ColorSpec.FromSrgb(new Rgb24(255, 0, 0)));
        table[1, 1].Format.Fill = red;
        table[1, 1].TextBody!.Paragraphs[0].Runs.First().Properties.Size = Length.FromPoints(33);
        table[0, 0].TextBody!.Paragraphs[0].Runs.First().Properties.Bold = true;
        Length width = table.Columns[0].Width;

        ImportReport report = Refresh(table, Book("Data!$A$1:$B$2", ["a", "b"], ["c", "D2"]));
        Assert.AreEqual("a,b|c,D2", Texts(table));
        Assert.AreEqual(red, table[1, 1].Format.Fill);
        Assert.AreEqual(Length.FromPoints(33), table[1, 1].TextBody!.Paragraphs[0].Runs.First().Properties.Size);
        Assert.IsTrue(table[0, 0].TextBody!.Paragraphs[0].Runs.First().Properties.Bold);
        Assert.AreEqual(width, table.Columns[0].Width);
        Assert.AreEqual("range:Data!A1:B2", report.Units.Single().Unit);
    }

    [TestMethod]
    [Requirement("FR-IMP-449")]
    public void AName_GrowsAndShrinksTheTable()
    {
        using var host = new ImportHost();
        Table table = Import(host, Book("Data!$A$1:$B$2", ["a", "b"], ["c", "d"]));
        Fill red = Fill.Solid(ColorSpec.FromSrgb(new Rgb24(255, 0, 0)));
        table[1, 0].Format.Fill = red;

        _ = Refresh(table, Book("Data!$A$1:$C$4", ["a", "b", "x"], ["c", "d", "y"], ["e", "f", "z"], ["g", "h", "w"]));
        Assert.AreEqual("a,b,x|c,d,y|e,f,z|g,h,w", Texts(table));
        Assert.AreEqual(red, table[3, 0].Format.Fill);

        _ = Refresh(table, Book("Data!$A$1:$A$1", ["n"]));
        Assert.AreEqual("n", Texts(table));

        // The name is still what the table remembers.
        Assert.IsTrue(ProvenanceTags.TryRead(table.CustomData, out ImportProvenance? provenance));
        Assert.AreEqual("Area", provenance.Range);
    }

    // The name of the second file stands for the whole sheet, and a value in the last cell keeps the range from ending earlier.
    [TestMethod]
    [Requirement("FR-IMP-448")]
    [Requirement("FR-IMP-449")]
    public void ANameThatGrowsOverTheLimit_IsRefused_AndNothingChanges()
    {
        using var host = new ImportHost();
        Table table = Import(host, Book("Data!$A$1:$B$2", ["a", "b"], ["c", "d"]));
        byte[] before = host.Save();
        byte[] huge = SheetPackages.File(LastCell, "<definedName name=\"Area\">Data!$A$1:$XFD$1048576</definedName>");

        ArgumentException refused = Assert.ThrowsExactly<ArgumentException>(() => Refresh(table, huge));
        StringAssert.Contains(refused.Message, "MaxCells");
        CollectionAssert.AreEqual(before, host.Save());

        byte[] six = Book("Data!$A$1:$C$2", ["a", "b", "c"], ["d", "e", "f"]);
        _ = Assert.ThrowsExactly<ArgumentException>(() => Refresh(table, six, new WorkbookRefreshOptions { MaxCells = 5 }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Refresh(table, six, new WorkbookRefreshOptions { MaxCells = 0 }));
        CollectionAssert.AreEqual(before, host.Save());
        _ = Refresh(table, six, new WorkbookRefreshOptions { MaxCells = 6 });
        Assert.AreEqual("a,b,c|d,e,f", Texts(table));
    }

    [TestMethod]
    [Requirement("FR-IMP-449")]
    public void ReapplyStyles_BringsTheLookOfTheWorkbookBack()
    {
        byte[] book = Book("Data!$A$1:$B$2", ["a", "b"], ["c", "d"]);
        using var host = new ImportHost();
        Table table = Import(host, book);
        Fill? fill = table[0, 0].Format.Fill;
        Length? size = table[0, 0].TextBody!.Paragraphs[0].Runs.First().Properties.Size;
        table[0, 0].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(new Rgb24(255, 0, 0)));
        table[0, 0].TextBody!.Paragraphs[0].Runs.First().Properties.Size = Length.FromPoints(33);

        _ = Refresh(table, book, new WorkbookRefreshOptions { ReapplyStyles = true });
        Assert.AreEqual("a,b|c,d", Texts(table));
        Assert.AreEqual(fill, table[0, 0].Format.Fill);
        Assert.AreEqual(size, table[0, 0].TextBody!.Paragraphs[0].Runs.First().Properties.Size);
    }

    [TestMethod]
    [Requirement("FR-IMP-449")]
    public void MergedCells_AreThoseOfTheRange()
    {
        const string Cells = "<sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>a</v></c><c r=\"B1\" t=\"str\"><v>b</v></c></row><row r=\"2\"><c r=\"A2\" t=\"str\"><v>c</v></c><c r=\"B2\" t=\"str\"><v>d</v></c></row></sheetData>";
        using var host = new ImportHost();
        Table table = Import(host, SheetPackages.File(Cells + "<mergeCells><mergeCell ref=\"A1:B1\"/></mergeCells>"), "A1:B2");
        Assert.AreEqual(2, table[0, 0].ColumnSpan);
        _ = Refresh(table, SheetPackages.File(Cells + "<mergeCells><mergeCell ref=\"A1:A2\"/></mergeCells>"));
        Assert.AreEqual((2, 1, false), (table[0, 0].RowSpan, table[0, 0].ColumnSpan, table[0, 1].IsHorizontalContinuation));
        Assert.AreEqual("a", table[0, 0].TextBody!.GetPlainText());
        Assert.AreEqual("b", table[0, 1].TextBody!.GetPlainText());
    }

    [TestMethod]
    [Requirement("FR-IMP-449")]
    public void WithoutProvenance_OrTheRange_NothingChanges()
    {
        byte[] book = Book("Data!$A$1:$B$1", ["a", "b"]);
        using var host = new ImportHost();
        using Workbook workbook = SheetPackages.Open(book);
        Table plain = host.Table(workbook, "Area");
        _ = Assert.ThrowsExactly<ArgumentException>(() => WorkbookImporter.Refresh(plain, workbook));

        Table table = host.Table(workbook, "Area", s_record);
        byte[] before = host.Save();
        _ = Assert.ThrowsExactly<ArgumentException>(() => Refresh(table, SheetPackages.File("<sheetData/>")));
        using var csv = Workbook.FromCsv(new StringReader("a,b"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => WorkbookImporter.Refresh(table, csv));
        CollectionAssert.AreEqual(before, host.Save());
    }
}
