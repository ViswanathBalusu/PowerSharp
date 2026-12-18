// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Package;

/// <summary>
/// Tests of the read of styles, number formats and tables (T16.19.05, spec 16 FR-CHM-274, sections 5.13.7 and 5.13.8): the number format of a cell
/// from its <c>s</c> index through <c>x:cellXfs/x:xf@numFmtId</c> to an <c>x:numFmt</c> or the built-in table whatever <c>applyNumberFormat</c> says,
/// the style of a cell without <c>s</c> (its row's with <c>customFormat</c>, else its column's, else <c>xf</c> 0), IDs and codes that do not
/// resolve (General with PS1614 and the code kept), the indexed colors, and table parts. The fixtures of the task (<c>numfmt-custom.xlsx</c>,
/// <c>numfmt-builtin-override.xlsx</c>, <c>row-col-styles.xlsx</c>, <c>numfmt-unresolved-id.xlsx</c>, <c>numfmt-invalid-code.xlsx</c>,
/// <c>apply-number-format-zero.xlsx</c>, <c>indexed-colors.xlsx</c> and <c>table-with-totals.xlsx</c>) are built in code, one test or group of
/// tests per name, as the fixtures of T16.19.03 and T16.19.04 are. Expected values are written out by hand from the standard.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-274")]
public sealed class StylesAndTablesReadTests
{
    private const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string StrictNs = "http://purl.oclc.org/ooxml/spreadsheetml/main";
    private const string RelationshipsNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationshipsNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string StylesContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";
    private const string TableContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml";
    private const string TableRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/table";

    private sealed class Harness : IDisposable
    {
        public Harness()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public ChartWorkbook Read(byte[] bytes, ChartWorkbookOptions? options = null)
        {
            WorkbookReadResult result = WorkbookPackageReader.Read(new MemorySource(bytes), options ?? ChartWorkbookOptions.Default, Scope);
            Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
            return result.Workbook!;
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }

    // ------------------------------------------------------------------ helpers

    private static byte[] Utf8(string text)
    {
        return WorkbookTestPackages.Utf8(text);
    }

    // A cell with a number; s is the style index text or null for a cell without s.
    private static string C(string reference, string? style, string value = "1")
    {
        return "<c r=\"" + reference + "\"" + (style is null ? string.Empty : " s=\"" + style + "\"") + "><v>" + value + "</v></c>";
    }

    private static byte[] Sheet(string sheetData, string cols = "", string tableParts = "")
    {
        return Utf8("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<worksheet xmlns=\"" + Ns + "\" xmlns:r=\"" + RelationshipsNs + "\">"
            + cols + "<sheetData>" + sheetData + "</sheetData>" + tableParts + "</worksheet>");
    }

    private static string Xf(int numFmtId, string? apply = "1")
    {
        return "<xf numFmtId=\"" + numFmtId + "\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\""
            + (apply is null ? string.Empty : " applyNumberFormat=\"" + apply + "\"") + "/>";
    }

    // numFmts is the content of x:numFmts, or null for no element; the cell formats are the content of x:cellXfs.
    private static TestWorkbookPart Styles(string? numFmts, string cellXfs, string colors = "", string ns = Ns)
    {
        string numFmtsElement = numFmts is null ? string.Empty : "<numFmts count=\"1\">" + numFmts + "</numFmts>";
        return new TestWorkbookPart(
            "styles.xml",
            StylesContentType,
            "styles",
            Utf8("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<styleSheet xmlns=\"" + ns + "\">" + numFmtsElement
                + "<fonts count=\"1\"><font><sz val=\"11\"/></font></fonts><fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills>"
                + "<borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf numFmtId=\"0\"/></cellStyleXfs>"
                + "<cellXfs count=\"1\">" + cellXfs + "</cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>"
                + colors + "</styleSheet>"));
    }

    private static string NumFmt(int id, string code)
    {
        return "<numFmt numFmtId=\"" + id + "\" formatCode=\"" + code.Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal) + "\"/>";
    }

    private static ChartWorkbook Open(Harness harness, byte[] sheet, TestWorkbookPart? styles, ChartWorkbookOptions? options = null, IReadOnlyList<TestPackageEntry>? entries = null)
    {
        return harness.Read(
            WorkbookTestPackages.Package(worksheetParts: [sheet], extraParts: styles is null ? null : [styles], extraEntries: entries),
            options);
    }

    private static Worksheet Load(Harness harness, byte[] sheet, TestWorkbookPart? styles, ChartWorkbookOptions? options = null)
    {
        return Open(harness, sheet, styles, options).Worksheets[0];
    }

    private static void AssertFormat(Worksheet sheet, string reference, string code, int? builtInId)
    {
        Assert.IsTrue(WorksheetReader.TryParseCell(reference, out int row, out int column), reference);
        Cell cell = sheet[row, column];
        Assert.AreEqual(code, cell.NumberFormatCode, reference);
        Assert.AreEqual(builtInId, cell.BuiltInNumberFormatId, reference);
    }

    private static void AssertCodes(Harness harness, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, harness.Codes, "Reported: " + string.Join(",", harness.Codes));
    }

    // The worksheet that has the given table parts (names are relative to /xl/tables/) and the part texts.
    private static ChartWorkbook OpenWithTables(Harness harness, string tablePartsXml, string relationships, params (string Name, string Xml)[] tables)
    {
        var entries = new List<TestPackageEntry>
        {
            new("xl/worksheets/_rels/sheet1.xml.rels", null, Utf8("<Relationships xmlns=\"" + PackageRelationshipsNs + "\">" + relationships + "</Relationships>")),
        };
        foreach ((string name, string xml) in tables)
        {
            entries.Add(new TestPackageEntry("xl/tables/" + name, TableContentType, Utf8(xml)));
        }

        return Open(harness, Sheet("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>", tableParts: tablePartsXml), null, entries: entries);
    }

    private static string TableRel(string id, string target, string type = TableRelationshipType)
    {
        return "<Relationship Id=\"" + id + "\" Type=\"" + type + "\" Target=\"" + target + "\"/>";
    }

    private static string TableParts(params string[] ids)
    {
        return "<tableParts count=\"" + ids.Length + "\">" + string.Concat(ids.Select(static id => "<tablePart r:id=\"" + id + "\"/>")) + "</tableParts>";
    }

    private static string Table(string attributes, string columns)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<table xmlns=\"" + Ns + "\" " + attributes + ">"
            + "<autoFilter ref=\"A1:C4\"/><tableColumns count=\"3\">" + columns + "</tableColumns><tableStyleInfo name=\"TableStyleMedium2\" showRowStripes=\"1\"/></table>";
    }

    private static CellRange Range(string sheet, int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        return new CellRange(
            new CellReference(firstRow, firstColumn, RowAbsolute: false, ColumnAbsolute: false, sheet),
            new CellReference(lastRow, lastColumn, RowAbsolute: false, ColumnAbsolute: false, sheet));
    }

    // ------------------------------------------------------------------ numfmt-custom.xlsx

    [TestMethod]
    public void CustomNumberFormats_ResolveFromTheStyleIndexToTheirCodeWithNoBuiltInId()
    {
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + C("B1", "2") + C("C1", "3") + C("D1", null) + C("E1", "0") + C("F1", "4") + "</row>");
        TestWorkbookPart styles = Styles(
            NumFmt(164, "0.000") + NumFmt(165, "#,##0.00\" EUR\";[Red]-#,##0.00\" EUR\"") + NumFmt(166, "General"),
            Xf(0) + Xf(164) + Xf(165) + Xf(9) + Xf(166));
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, styles);

        AssertFormat(worksheet, "A1", "0.000", null);
        AssertFormat(worksheet, "B1", "#,##0.00\" EUR\";[Red]-#,##0.00\" EUR\"", null);
        AssertFormat(worksheet, "C1", "0%", 9);
        AssertFormat(worksheet, "D1", "General", 0);
        AssertFormat(worksheet, "E1", "General", 0);

        // A custom format that is General is the format of a cell that has none.
        AssertFormat(worksheet, "F1", "General", 0);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void NumberFormats_AreReadFromTheStylesPartOnlyWhenACellIsLoaded()
    {
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + "</row>");
        TestWorkbookPart damaged = new("styles.xml", StylesContentType, "styles", Utf8("<styleSheet xmlns=\"" + Ns + "\"><numFmts>"));
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, damaged);

        Assert.IsEmpty(harness.Codes, "Opening the workbook reads neither the worksheet nor the styles.");
        Assert.IsTrue(worksheet.IsPending);

        AssertFormat(worksheet, "A1", "General", 0);
        AssertCodes(harness, "PS1607");
    }

    [TestMethod]
    public void StylesPart_IsReadOnceForAllWorksheetsOfTheWorkbook()
    {
        byte[] first = Sheet("<row r=\"1\">" + C("A1", "1") + "</row>");
        byte[] second = Sheet("<row r=\"1\">" + C("A1", "2") + "</row>");
        byte[] package = WorkbookTestPackages.Package(
            sheets: [new TestSheet("One"), new TestSheet("Two")],
            worksheetParts: [first, second],
            extraParts: [Styles(NumFmt(164, "0.0"), Xf(0) + Xf(164) + Xf(10))]);
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(package);

        AssertFormat(workbook.Worksheets[1], "A1", "0.00%", 10);
        AssertFormat(workbook.Worksheets[0], "A1", "0.0", null);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void StyledBlankCells_TakeTheirFormatFromTheirStyle()
    {
        byte[] sheet = Sheet("<row r=\"1\"><c r=\"A1\" s=\"1\"/><c r=\"B1\"/></row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, Styles(null, Xf(0) + Xf(2)));

        AssertFormat(worksheet, "A1", "0.00", 2);
        Assert.AreEqual(1, worksheet.Store.Count, "A blank cell without a style takes no room.");
    }

    [TestMethod]
    public void TheStyleIndexOfACell_StaysWhatTheFileWrote()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\" s=\"2\" customFormat=\"1\">" + C("A1", null) + C("B1", "1") + "</row>",
            "<cols><col min=\"3\" max=\"3\" style=\"1\"/></cols>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, Styles(null, Xf(0) + Xf(2) + Xf(9)));

        Assert.IsTrue(worksheet.Store.TryGet(0, 0, out CellRecord withoutStyle));
        Assert.AreEqual(0, withoutStyle.StyleIndex, "The writer must not write an s that the file did not have.");
        Assert.IsTrue(worksheet.Store.TryGet(0, 1, out CellRecord withStyle));
        Assert.AreEqual(1, withStyle.StyleIndex);
        AssertFormat(worksheet, "A1", "0%", 9);
        AssertFormat(worksheet, "B1", "0.00", 2);
    }

    // ------------------------------------------------------------------ numfmt-builtin-override.xlsx

    [TestMethod]
    public void NumFmtWithABuiltInId_OverridesTheBuiltInCodeAndKeepsTheId()
    {
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + C("B1", "2") + C("C1", "3") + "</row>");
        TestWorkbookPart styles = Styles(NumFmt(14, "yyyy\\-mm\\-dd") + NumFmt(9, "0.0%"), Xf(0) + Xf(14) + Xf(15) + Xf(9));
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, styles);

        AssertFormat(worksheet, "A1", "yyyy\\-mm\\-dd", 14);
        AssertFormat(worksheet, "B1", "d-mmm-yy", 15);
        AssertFormat(worksheet, "C1", "0.0%", 9);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void BuiltInCodesThatDependOnTheCulture_FollowTheFormatCultureOfTheOptions()
    {
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + "</row>");
        using var invariant = new Harness();
        AssertFormat(Load(invariant, sheet, Styles(null, Xf(0) + Xf(14))), "A1", "m/d/yyyy", 14);

        using var british = new Harness();
        ChartWorkbookOptions options = ChartWorkbookOptions.Default with { FormatCulture = NumberFormatCulture.FromLanguageTag("en-GB") };
        AssertFormat(Load(british, sheet, Styles(null, Xf(0) + Xf(14)), options), "A1", "dd/mm/yyyy", 14);
    }

    // ------------------------------------------------------------------ row-col-styles.xlsx

    [TestMethod]
    public void CellWithoutS_UsesItsRowStyleWithCustomFormatElseItsColumnStyleElseXfZero()
    {
        // xf 1 is 0.00, xf 2 is 0%, xf 3 is 0.00%, xf 4 is #,##0. Column A has xf 1 and columns B and C have xf 2.
        byte[] sheet = Sheet(
            "<row r=\"1\" s=\"3\" customFormat=\"1\">" + C("A1", null) + C("B1", null) + C("C1", "4") + C("D1", "0") + C("E1", "1") + "</row>"
            + "<row r=\"2\" s=\"3\">" + C("A2", null) + C("B2", null) + C("D2", null) + "</row>"
            + "<row r=\"3\" s=\"0\" customFormat=\"1\">" + C("A3", null) + C("B3", null) + "</row>"
            + "<row r=\"4\" customFormat=\"1\">" + C("A4", null) + "</row>"
            + "<row r=\"5\">" + C("A5", null) + C("B5", null) + C("C5", null) + C("D5", null) + "</row>",
            "<cols><col min=\"1\" max=\"1\" width=\"9\" style=\"1\"/><col min=\"2\" max=\"3\" style=\"2\"/></cols>");
        TestWorkbookPart styles = Styles(null, Xf(0) + Xf(2) + Xf(9) + Xf(10) + Xf(3));
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, styles);

        // Row 1 has customFormat: its style 3 wins over the columns for cells without s, and an s of the cell wins over the row.
        AssertFormat(worksheet, "A1", "0.00%", 10);
        AssertFormat(worksheet, "B1", "0.00%", 10);
        AssertFormat(worksheet, "C1", "#,##0", 3);
        AssertFormat(worksheet, "D1", "General", 0);
        AssertFormat(worksheet, "E1", "0.00", 2);

        // Row 2 has s and no customFormat: the row style does not count and the column's does.
        AssertFormat(worksheet, "A2", "0.00", 2);
        AssertFormat(worksheet, "B2", "0%", 9);
        AssertFormat(worksheet, "D2", "General", 0);

        // A row with customFormat and style 0 uses xf 0, not the column.
        AssertFormat(worksheet, "A3", "General", 0);
        AssertFormat(worksheet, "B3", "General", 0);

        // customFormat without s is style 0 as well.
        AssertFormat(worksheet, "A4", "General", 0);

        // Row 5 is plain: columns A to C use theirs, D has none.
        AssertFormat(worksheet, "A5", "0.00", 2);
        AssertFormat(worksheet, "B5", "0%", 9);
        AssertFormat(worksheet, "C5", "0%", 9);
        AssertFormat(worksheet, "D5", "General", 0);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void RowStyle_DoesNotLeakIntoTheNextRow()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\" s=\"1\" customFormat=\"1\">" + C("A1", null) + "</row><row r=\"2\">" + C("A2", null) + "</row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, Styles(null, Xf(0) + Xf(9)));

        AssertFormat(worksheet, "A1", "0%", 9);
        AssertFormat(worksheet, "A2", "General", 0);
    }

    [TestMethod]
    public void OverlappingColumnSpans_TheFirstCounts()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\">" + C("A1", null) + C("B1", null) + C("C1", null) + "</row>",
            "<cols><col min=\"1\" max=\"2\" style=\"1\"/><col min=\"2\" max=\"3\" style=\"2\"/></cols>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, Styles(null, Xf(0) + Xf(2) + Xf(9)));

        AssertFormat(worksheet, "A1", "0.00", 2);
        AssertFormat(worksheet, "B1", "0.00", 2);
        AssertFormat(worksheet, "C1", "0%", 9);
    }

    [TestMethod]
    public void ACellThatIsNotInTheFile_ReadsAsGeneralWhateverItsRowAndColumnSay()
    {
        // Spec 16 section 3.15: a cell that was never set reads as empty with the format General; only cells of the file get a format.
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", null) + "</row>", "<cols><col min=\"1\" max=\"2\" style=\"1\"/></cols>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, Styles(null, Xf(0) + Xf(2)));

        AssertFormat(worksheet, "A1", "0.00", 2);
        AssertFormat(worksheet, "B1", "General", 0);
    }

    // ------------------------------------------------------------------ numfmt-unresolved-id.xlsx

    [TestMethod]
    public void IdsThatResolveToNothing_FormatAsGeneralWithPs1614OncePerProblem()
    {
        // xf 1 names the undefined custom ID 200, xf 2 the built-in ID 23 that has no code, xf 3 the ID 29 that has none for the Invariant culture,
        // and the cell of A5 names a style index beyond x:cellXfs.
        byte[] sheet = Sheet(
            "<row r=\"1\">" + C("A1", "1") + C("A2", "1") + C("A3", "2") + C("A4", "3") + C("A5", "9") + C("A6", "9") + C("A7", "4") + "</row>");
        TestWorkbookPart styles = Styles(NumFmt(164, "0.0"), Xf(0) + Xf(200) + Xf(23) + Xf(29) + Xf(164));
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, styles);

        foreach (string reference in new[] { "A1", "A2", "A3", "A4", "A5", "A6" })
        {
            AssertFormat(worksheet, reference, "General", 0);
        }

        AssertFormat(worksheet, "A7", "0.0", null);
        AssertCodes(harness, "PS1614", "PS1614", "PS1614", "PS1614");
    }

    [TestMethod]
    public void WorkbookWithoutAStylesPart_HasNoFormatsAndReportsNothing()
    {
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "3") + C("B1", null) + "</row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, null);

        AssertFormat(worksheet, "A1", "General", 0);
        AssertFormat(worksheet, "B1", "General", 0);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void StylesPartThatIsNotAStyleSheet_IsReportedOnceAndLeavesEveryCellGeneral()
    {
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + C("B1", "2") + "</row>");
        TestWorkbookPart wrongRoot = new("styles.xml", StylesContentType, "styles", Utf8("<workbook xmlns=\"" + Ns + "\"/>"));
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, wrongRoot);

        AssertFormat(worksheet, "A1", "General", 0);
        AssertFormat(worksheet, "B1", "General", 0);
        AssertCodes(harness, "PS1607");
    }

    // ------------------------------------------------------------------ numfmt-invalid-code.xlsx

    [TestMethod]
    public void CodesThatDoNotParse_AreKeptAndFormatAsGeneralWithPs1614()
    {
        string tooManySections = "0.00;0.00;0.00;@;0";
        string unclosedQuote = "0.00\" EUR";
        string unknownBracket = "[Chartreuse]0.00";
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + C("B1", "1") + C("C1", "2") + C("D1", "3") + C("E1", "4") + "</row>");
        TestWorkbookPart styles = Styles(
            NumFmt(164, tooManySections) + NumFmt(165, unclosedQuote) + NumFmt(166, unknownBracket) + NumFmt(167, "0.00"),
            Xf(0) + Xf(164) + Xf(165) + Xf(166) + Xf(167));
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, styles);

        AssertFormat(worksheet, "A1", tooManySections, null);
        AssertFormat(worksheet, "B1", tooManySections, null);
        AssertFormat(worksheet, "C1", unclosedQuote, null);
        AssertFormat(worksheet, "D1", unknownBracket, null);
        AssertFormat(worksheet, "E1", "0.00", null);
        foreach (string code in new[] { tooManySections, unclosedQuote, unknownBracket })
        {
            var parsed = NumberFormatCode.Parse(code);
            Assert.IsTrue(parsed.IsGeneral, code);
            Assert.IsNotEmpty(parsed.Errors, code);
        }

        AssertCodes(harness, "PS1614", "PS1614", "PS1614");
    }

    [TestMethod]
    public void CodeLongerThan255Characters_IsKeptAndFormatsAsGeneralWithPs1614()
    {
        string code = "0." + new string('0', 260);
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + "</row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, Styles(NumFmt(164, code), Xf(0) + Xf(164)));

        AssertFormat(worksheet, "A1", code, null);
        Assert.IsTrue(NumberFormatCode.Parse(worksheet[0, 0].NumberFormatCode).IsGeneral);
        AssertCodes(harness, "PS1614");
    }

    [TestMethod]
    public void BuiltInIdWhoseOverrideDoesNotParse_KeepsTheCodeAndTheId()
    {
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + "</row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, Styles(NumFmt(2, "0.0\"x"), Xf(0) + Xf(2)));

        AssertFormat(worksheet, "A1", "0.0\"x", 2);
        AssertCodes(harness, "PS1614");
    }

    // ------------------------------------------------------------------ apply-number-format-zero.xlsx

    [TestMethod]
    public void ApplyNumberFormat_IsIgnoredOnRead()
    {
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + C("B1", "2") + C("C1", "3") + C("D1", "4") + "</row>");
        TestWorkbookPart styles = Styles(
            NumFmt(164, "0.0"),
            Xf(0) + Xf(10, apply: "0") + Xf(164, apply: "false") + Xf(9, apply: null) + Xf(2, apply: "1"));
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, styles);

        AssertFormat(worksheet, "A1", "0.00%", 10);
        AssertFormat(worksheet, "B1", "0.0", null);
        AssertFormat(worksheet, "C1", "0%", 9);
        AssertFormat(worksheet, "D1", "0.00", 2);
        Assert.IsEmpty(harness.Codes);
    }

    // ------------------------------------------------------------------ malformed styles

    [TestMethod]
    public void NumFmtsAndXfsThatCannotBeRead_AreReportedWithPs1602AndLeftOut()
    {
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + C("B1", "2") + C("C1", "3") + "</row>");
        TestWorkbookPart styles = Styles(
            "<numFmt numFmtId=\"x\" formatCode=\"0.0\"/><numFmt numFmtId=\"164\"/>" + NumFmt(165, "0.0") + NumFmt(165, "0.00"),
            Xf(0) + "<xf numFmtId=\"164\"/><xf numFmtId=\"165\"/><xf numFmtId=\"zz\"/>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, styles);

        // The numFmt of 164 has no code: the xf that names it resolves to nothing. A second definition of 165 replaces the first.
        AssertFormat(worksheet, "A1", "General", 0);
        AssertFormat(worksheet, "B1", "0.00", null);
        AssertFormat(worksheet, "C1", "General", 0);
        AssertCodes(harness, "PS1602", "PS1602", "PS1602", "PS1614");
    }

    [TestMethod]
    public void StylesInTheStrictNamespace_AreRead()
    {
        string strictSheet = "<worksheet xmlns=\"" + StrictNs + "\"><sheetData><row r=\"1\"><c r=\"A1\" s=\"1\"><v>1</v></c></row></sheetData></worksheet>";
        TestWorkbookPart styles = Styles(NumFmt(164, "0.0"), Xf(0) + Xf(164), ns: StrictNs);
        using var harness = new Harness();
        byte[] package = WorkbookTestPackages.Package(strict: true, worksheetParts: [Utf8(strictSheet)], extraParts: [styles]);
        Worksheet worksheet = harness.Read(package).Worksheets[0];

        AssertFormat(worksheet, "A1", "0.0", null);
        Assert.IsEmpty(harness.Codes);
    }

    // ------------------------------------------------------------------ indexed-colors.xlsx

    private static string IndexedColors(params string[] rgb)
    {
        return "<colors><indexedColors>" + string.Concat(rgb.Select(static value => "<rgbColor rgb=\"" + value + "\"/>")) + "</indexedColors><mruColors><color rgb=\"FF112233\"/></mruColors></colors>";
    }

    [TestMethod]
    public void IndexedColors_ReplaceTheDefaultTableForNumberFormatColors()
    {
        // Twelve entries from index 0; [Red] is color 3, which is index 3 + 7 = 10.
        string[] palette = ["FF000000", "FFFFFFFF", "FFFF0000", "FF00FF00", "FF0000FF", "FFFFFF00", "FFFF00FF", "FF00FFFF", "FF000000", "FFFFFFFF", "FFAA5500", "FF0A0B0C"];
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + "</row>");
        using var harness = new Harness();
        ChartWorkbook workbook = Open(harness, sheet, Styles(null, Xf(0) + Xf(2), IndexedColors(palette)));

        IReadOnlyList<Rgb24>? colors = workbook.IndexedColors;

        Assert.IsNotNull(colors);
        Assert.HasCount(12, colors);
        Assert.AreEqual(new Rgb24(0x00, 0x00, 0x00), colors[0]);
        Assert.AreEqual(new Rgb24(0xAA, 0x55, 0x00), colors[10]);
        Assert.AreEqual(new Rgb24(0xAA, 0x55, 0x00), new NumberFormatColor(3).GetRgb(colors), "[Red] takes index 10 of the workbook palette.");
        Assert.AreEqual(new Rgb24(0x0A, 0x0B, 0x0C), new NumberFormatColor(4).GetRgb(colors));
        Assert.AreEqual(new Rgb24(0x00, 0x00, 0xFF), new NumberFormatColor(5).GetRgb(colors), "Index 12 is beyond the palette: the default table answers.");
        AssertFormat(workbook.Worksheets[0], "A1", "0.00", 2);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void WorkbookWithoutIndexedColors_HasNoPaletteAndTheDefaultTableApplies()
    {
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + "</row>");
        using var harness = new Harness();
        ChartWorkbook withStyles = Open(harness, sheet, Styles(null, Xf(0) + Xf(2), "<colors><mruColors><color rgb=\"FF112233\"/></mruColors></colors>"));
        Assert.IsNull(withStyles.IndexedColors);
        Assert.AreEqual(new Rgb24(0xFF, 0x00, 0x00), new NumberFormatColor(3).GetRgb(withStyles.IndexedColors));

        using var other = new Harness();
        Assert.IsNull(Open(other, sheet, null).IndexedColors);
        Assert.IsNull(other.Read(WorkbookTestPackages.Package()).IndexedColors, "Nothing is reported for a workbook without styles.");
        Assert.IsEmpty(harness.Codes);
        Assert.IsEmpty(other.Codes);
    }

    [TestMethod]
    public void IndexedColors_AcceptSixDigitsAndKeepTheDefaultAtAnIndexThatCannotBeRead()
    {
        byte[] sheet = Sheet("<row r=\"1\">" + C("A1", "1") + "</row>");
        using var harness = new Harness();
        ChartWorkbook workbook = Open(harness, sheet, Styles(null, Xf(0), IndexedColors("123456", "not-a-color", "GG000000", "FF10", "FFABCDEF")));

        IReadOnlyList<Rgb24>? colors = workbook.IndexedColors;

        Assert.IsNotNull(colors);
        Assert.HasCount(5, colors);
        Assert.AreEqual(new Rgb24(0x12, 0x34, 0x56), colors[0]);
        Assert.AreEqual(new Rgb24(0xFF, 0xFF, 0xFF), colors[1], "Default table, index 1.");
        Assert.AreEqual(new Rgb24(0xFF, 0x00, 0x00), colors[2], "Default table, index 2.");
        Assert.AreEqual(new Rgb24(0x00, 0xFF, 0x00), colors[3], "Default table, index 3.");
        Assert.AreEqual(new Rgb24(0xAB, 0xCD, 0xEF), colors[4]);
        AssertCodes(harness, "PS1602");
    }

    // ------------------------------------------------------------------ table-with-totals.xlsx

    [TestMethod]
    public void TableParts_LoadWithNamesRangeHeaderAndTotalsRowsAndColumnNames()
    {
        string table = Table(
            "id=\"1\" name=\"Sales\" displayName=\"SalesTable\" ref=\"A1:C5\" headerRowCount=\"1\" totalsRowCount=\"1\" totalsRowShown=\"1\"",
            "<tableColumn id=\"1\" name=\"Region\" totalsRowLabel=\"Total\"/><tableColumn id=\"2\" name=\"Q1\" totalsRowFunction=\"sum\"/><tableColumn id=\"3\" name=\"Q_x0020_2&#10;(units)\"/>");
        using var harness = new Harness();
        ChartWorkbook workbook = OpenWithTables(harness, TableParts("rId1"), TableRel("rId1", "../tables/table1.xml"), ("table1.xml", table));

        SpreadsheetTable loaded = workbook.Worksheets[0].Tables.Single();

        Assert.AreEqual("Sales", loaded.Name);
        Assert.AreEqual("SalesTable", loaded.DisplayName);
        Assert.AreEqual(Range("Sheet1", 0, 0, 4, 2), loaded.Range);
        Assert.AreEqual(1, loaded.HeaderRowCount);
        Assert.AreEqual(1, loaded.TotalsRowCount);
        string[] expectedColumns = ["Region", "Q1", "Q 2\n(units)"];
        CollectionAssert.AreEqual(expectedColumns, loaded.Columns.ToArray());
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void TableParts_DefaultToOneHeaderRowAndNoTotalsRow_AndKeepTheOrderOfTableParts()
    {
        string second = Table("id=\"2\" name=\"Second\" displayName=\"Second\" ref=\"E2:G6\"", "<tableColumn id=\"1\" name=\"a\"/>");
        string first = Table("id=\"1\" name=\"First\" displayName=\"First\" ref=\"A1:A3\" headerRowCount=\"0\"", "<tableColumn id=\"1\" name=\"b\"/>");
        using var harness = new Harness();

        // The worksheet lists rId2 before rId1, and the relationships part the other way round: x:tableParts decides.
        ChartWorkbook workbook = OpenWithTables(
            harness,
            TableParts("rId2", "rId1"),
            TableRel("rId1", "../tables/table1.xml") + TableRel("rId2", "../tables/table2.xml"),
            ("table1.xml", first),
            ("table2.xml", second));

        IReadOnlyList<SpreadsheetTable> tables = workbook.Worksheets[0].Tables;

        Assert.HasCount(2, tables);
        Assert.AreEqual("Second", tables[0].Name);
        Assert.AreEqual(Range("Sheet1", 1, 4, 5, 6), tables[0].Range);
        Assert.AreEqual(1, tables[0].HeaderRowCount);
        Assert.AreEqual(0, tables[0].TotalsRowCount);
        Assert.AreEqual("First", tables[1].Name);
        Assert.AreEqual(0, tables[1].HeaderRowCount);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void TableParts_AreLoadedWhenTheWorksheetIsFirstAccessedAndNotBefore()
    {
        string table = Table("name=\"T\" displayName=\"T\" ref=\"A1:B2\"", "<tableColumn id=\"1\" name=\"x\"/>");
        using var harness = new Harness();
        ChartWorkbook workbook = OpenWithTables(harness, TableParts("rId1"), TableRel("rId1", "../tables/table1.xml"), ("table1.xml", table));
        Worksheet worksheet = workbook.Worksheets[0];

        Assert.IsTrue(worksheet.IsPending);
        Assert.HasCount(1, worksheet.Tables);
        Assert.IsFalse(worksheet.IsPending);
        Assert.AreEqual(1, worksheet.Store.Count);
    }

    [TestMethod]
    public void WorksheetWithoutTableParts_HasNoTables()
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>"), null);

        Assert.IsEmpty(worksheet.Tables);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void TableRange_IsQualifiedWithTheNameOfItsWorksheet()
    {
        string table = Table("name=\"T\" displayName=\"T\" ref=\"b2\"", "<tableColumn id=\"1\" name=\"x\"/>");
        var entries = new List<TestPackageEntry>
        {
            new("xl/worksheets/_rels/sheet2.xml.rels", null, Utf8("<Relationships xmlns=\"" + PackageRelationshipsNs + "\">" + TableRel("rId1", "../tables/table1.xml") + "</Relationships>")),
            new("xl/tables/table1.xml", TableContentType, Utf8(table)),
        };
        byte[] package = WorkbookTestPackages.Package(
            sheets: [new TestSheet("Data"), new TestSheet("It's here")],
            worksheetParts: [Sheet(string.Empty), Sheet(string.Empty, tableParts: TableParts("rId1"))],
            extraEntries: entries);
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(package);

        Assert.IsEmpty(workbook.Worksheets[0].Tables);
        Assert.AreEqual(Range("It's here", 1, 1, 1, 1), workbook.Worksheets[1].Tables.Single().Range);
    }

    [TestMethod]
    public void TableThatHasOnlyOneOfNameAndDisplayName_UsesItForBoth()
    {
        string byName = Table("name=\"OnlyName\" ref=\"A1:A2\"", "<tableColumn id=\"1\" name=\"x\"/>");
        string byDisplay = Table("displayName=\"OnlyDisplay\" ref=\"C1:C2\"", "<tableColumn id=\"1\" name=\"x\"/>");
        using var harness = new Harness();
        ChartWorkbook workbook = OpenWithTables(
            harness,
            TableParts("rId1", "rId2"),
            TableRel("rId1", "../tables/table1.xml") + TableRel("rId2", "../tables/table2.xml"),
            ("table1.xml", byName),
            ("table2.xml", byDisplay));

        IReadOnlyList<SpreadsheetTable> tables = workbook.Worksheets[0].Tables;

        Assert.HasCount(2, tables);
        Assert.AreEqual("OnlyName", tables[0].Name);
        Assert.AreEqual("OnlyName", tables[0].DisplayName);
        Assert.AreEqual("OnlyDisplay", tables[1].Name);
        Assert.AreEqual("OnlyDisplay", tables[1].DisplayName);
        Assert.IsEmpty(harness.Codes);
    }

    // ------------------------------------------------------------------ table problems

    [TestMethod]
    public void TableAttributesThatCannotBeRead_AreReportedWithPs1602()
    {
        string noRef = Table("name=\"NoRef\" displayName=\"NoRef\"", "<tableColumn id=\"1\" name=\"x\"/>");
        string badRef = Table("name=\"BadRef\" displayName=\"BadRef\" ref=\"Sheet1!A1\"", "<tableColumn id=\"1\" name=\"x\"/>");
        string noName = Table("ref=\"A1:A2\"", "<tableColumn id=\"1\" name=\"x\"/>");
        string badCounts = Table("name=\"Counts\" displayName=\"Counts\" ref=\"A1:B3\" headerRowCount=\"2\" totalsRowCount=\"x\"", "<tableColumn id=\"1\" name=\"x\"/>");
        string unnamedColumn = Table("name=\"Cols\" displayName=\"Cols\" ref=\"A1:C3\"", "<tableColumn id=\"1\" name=\"a\"/><tableColumn id=\"2\"/><tableColumn id=\"3\" name=\"\"/>");
        using var harness = new Harness();
        ChartWorkbook workbook = OpenWithTables(
            harness,
            TableParts("rId1", "rId2", "rId3", "rId4", "rId5"),
            TableRel("rId1", "../tables/table1.xml") + TableRel("rId2", "../tables/table2.xml") + TableRel("rId3", "../tables/table3.xml")
                + TableRel("rId4", "../tables/table4.xml") + TableRel("rId5", "../tables/table5.xml"),
            ("table1.xml", noRef),
            ("table2.xml", badRef),
            ("table3.xml", noName),
            ("table4.xml", badCounts),
            ("table5.xml", unnamedColumn));

        IReadOnlyList<SpreadsheetTable> tables = workbook.Worksheets[0].Tables;

        Assert.HasCount(2, tables, "A table without a readable ref or any name is left out.");
        Assert.AreEqual("Counts", tables[0].Name);
        Assert.AreEqual(1, tables[0].HeaderRowCount, "A count other than 0 or 1 has its default.");
        Assert.AreEqual(0, tables[0].TotalsRowCount);
        string[] expectedColumns = ["a", "Column2", "Column3"];
        CollectionAssert.AreEqual(expectedColumns, tables[1].Columns.ToArray());
        Assert.IsTrue(harness.Codes.All(static code => code == "PS1602"));
        Assert.AreEqual(1 + 1 + 1 + 2 + 1, harness.Codes.Length, "One report per attribute and table: ref, ref, name, two counts, and the column names of one table.");
    }

    [TestMethod]
    public void TablePartsThatAreMissingDamagedOrNotTables_AreReportedWithPs1607AndLeftOut()
    {
        string good = Table("name=\"Good\" displayName=\"Good\" ref=\"A1:A2\"", "<tableColumn id=\"1\" name=\"x\"/>");
        using var harness = new Harness();
        ChartWorkbook workbook = OpenWithTables(
            harness,
            TableParts("rId1", "rId2", "rId3", "rId4"),
            TableRel("rId1", "../tables/missing.xml") + TableRel("rId2", "../tables/table2.xml") + TableRel("rId3", "../tables/table3.xml")
                + TableRel("rId4", "../tables/table4.xml"),
            ("table2.xml", "<table xmlns=\"" + Ns + "\" name=\"Cut\" ref=\"A1:B2\"><tableColumns>"),
            ("table3.xml", "<worksheet xmlns=\"" + Ns + "\"/>"),
            ("table4.xml", good));

        IReadOnlyList<SpreadsheetTable> tables = workbook.Worksheets[0].Tables;

        Assert.AreEqual("Good", tables.Single().Name);

        // PS0633 is the package's report of the relationship whose part is not there; the other three are the missing, cut and foreign parts.
        AssertCodes(harness, "PS0633", "PS1607", "PS1607", "PS1607");
    }

    [TestMethod]
    public void TablePartEntries_WithoutARelationshipOfTheTableTypeAreReportedAndSkipped()
    {
        string table = Table("name=\"T\" displayName=\"T\" ref=\"A1:A2\"", "<tableColumn id=\"1\" name=\"x\"/>");
        using var harness = new Harness();
        ChartWorkbook workbook = OpenWithTables(
            harness,
            TableParts("rId1", "rId2", "rId9"),
            TableRel("rId1", "../tables/table1.xml", RelationshipsNs + "/hyperlink") + TableRel("rId2", "../tables/table1.xml"),
            ("table1.xml", table));

        Assert.AreEqual("T", workbook.Worksheets[0].Tables.Single().Name);

        // rId1 has another type and rId9 does not exist; both are the same attribute of the same element, reported once.
        AssertCodes(harness, "PS1602");
    }

    [TestMethod]
    public void TwoTablePartsThatNameTheSamePart_AreOneTable()
    {
        string table = Table("name=\"T\" displayName=\"T\" ref=\"A1:A2\"", "<tableColumn id=\"1\" name=\"x\"/>");
        using var harness = new Harness();
        ChartWorkbook workbook = OpenWithTables(
            harness,
            TableParts("rId1", "rId2"),
            TableRel("rId1", "../tables/table1.xml") + TableRel("rId2", "../tables/table1.xml"),
            ("table1.xml", table));

        Assert.HasCount(1, workbook.Worksheets[0].Tables);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void WorksheetThatIsDamagedBeforeItsTableParts_HasNoTables()
    {
        byte[] cut = Utf8("<worksheet xmlns=\"" + Ns + "\"><sheetData><row r=\"1\"><c r=\"A1\"><v>1");
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(WorkbookTestPackages.Package(worksheetParts: [cut]));

        Assert.IsEmpty(workbook.Worksheets[0].Tables);
        AssertCodes(harness, "PS1607");
    }
}
