// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Package;

/// <summary>
/// Tests of the read of worksheets, cells, values and formulas (T16.19.04, spec 16 FR-CHM-272 and FR-CHM-273, sections 5.13.3 to 5.13.6): the lazy
/// parse, rows and cells without <c>r</c>, the value table, error literals, <c>_xHHHH_</c> escapes, shared strings with rich runs, values that
/// contradict their type, shared, array, dynamic-array and data-table formulas, hidden rows and columns, styles of rows and columns, and
/// <c>MaxCells</c> end to end. Every fixture of the task (<c>all-value-types.xlsx</c>, <c>rows-without-r.xlsx</c>, <c>rich-shared-strings.xlsx</c>,
/// <c>escapes.xlsx</c>, <c>contradicting-types.xlsx</c>, <c>shared-formulas.xlsx</c>, <c>array-formula.xlsx</c>, <c>dynamic-array.xlsx</c>,
/// <c>data-table-formula.xlsx</c>, <c>hidden-rows-cols.xlsx</c>, <c>unknown-error-literal.xlsx</c>) and the too-many-cells workbook of T16.19.03 is
/// built in code, as the fixtures of that task are. Expected values are written out by hand from the standard.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-272")]
[Requirement("FR-CHM-273")]
public sealed class WorksheetReadTests
{
    private const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string StrictNs = "http://purl.oclc.org/ooxml/spreadsheetml/main";
    private const string SstType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml";
    private const string MetadataType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheetMetadata+xml";

    private sealed class Harness : IDisposable
    {
        public Harness(ResourceLimits? limits = null, CancellationToken cancellation = default)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public WorkbookReadResult Read(byte[] bytes, ChartWorkbookOptions? options = null)
        {
            return WorkbookPackageReader.Read(new MemorySource(bytes), options ?? ChartWorkbookOptions.Default, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public long BytesRead { get; set; }

        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new CountingStream(bytes, this);
        }
    }

    private sealed class CountingStream(byte[] bytes, MemorySource owner) : MemoryStream(bytes, writable: false)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            owner.BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            owner.BytesRead += read;
            return read;
        }
    }

    // ------------------------------------------------------------------ helpers

    private static byte[] Sheet(string sheetData, string before = "", string ns = Ns)
    {
        return WorkbookTestPackages.Utf8("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<worksheet xmlns=\"" + ns + "\">" + before + "<sheetData>" + sheetData + "</sheetData></worksheet>");
    }

    private static TestWorkbookPart Sst(string items, string ns = Ns)
    {
        return new TestWorkbookPart("sharedStrings.xml", SstType, "sharedStrings", WorkbookTestPackages.Utf8("<sst xmlns=\"" + ns + "\">" + items + "</sst>"));
    }

    private static TestWorkbookPart Metadata(string content)
    {
        return new TestWorkbookPart(
            "metadata.xml",
            MetadataType,
            "sheetMetadata",
            WorkbookTestPackages.Utf8("<metadata xmlns=\"" + Ns + "\" xmlns:xda=\"http://schemas.microsoft.com/office/spreadsheetml/2017/dynamicarray\">" + content + "</metadata>"));
    }

    private static byte[] Workbook(byte[] sheet, TestWorkbookPart? part = null, string? workbookAttributes = null, bool strict = false)
    {
        return WorkbookTestPackages.Package(
            worksheetParts: [sheet],
            extraParts: part is null ? null : [part],
            workbookAttributes: workbookAttributes,
            strict: strict);
    }

    private static Worksheet Load(Harness harness, byte[] sheet, TestWorkbookPart? part = null, string? workbookAttributes = null, ChartWorkbookOptions? options = null)
    {
        WorkbookReadResult result = harness.Read(Workbook(sheet, part, workbookAttributes), options);
        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        return result.Workbook!.Worksheets[0];
    }

    private static CellRecord RecordAt(Worksheet sheet, int row, int column)
    {
        Assert.IsTrue(sheet.Store.TryGet(row, column, out CellRecord record), "Cell (" + row + ", " + column + ") should be stored.");
        return record;
    }

    private static void AssertNotStored(Worksheet sheet, int row, int column)
    {
        Assert.IsFalse(sheet.Store.TryGet(row, column, out _), "Cell (" + row + ", " + column + ") should not be stored.");
    }

    private static void AssertValue(CellValue expected, Worksheet sheet, int row, int column)
    {
        Assert.AreEqual(expected, sheet[row, column].Value);
    }

    private static CellValue Num(double number)
    {
        return CellValue.FromNumber(number);
    }

    private static CellValue Text(string text)
    {
        return CellValue.FromText(text);
    }

    private static void AssertCodes(Harness harness, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, harness.Codes);
    }

    // ------------------------------------------------------------------ lazy parse

    [TestMethod]
    public void Worksheet_IsNotParsedUntilItsCellsAreFirstAccessed()
    {
        byte[] sheet = Sheet("<row r=\"1\"><c r=\"A1\"><v>7</v></c></row>");
        var source = new MemorySource(WorkbookTestPackages.Package(worksheetParts: [sheet]));
        using var harness = new Harness();
        Worksheet worksheet = WorkbookPackageReader.Read(source, ChartWorkbookOptions.Default, harness.Scope).Workbook!.Worksheets[0];
        long afterOpen = source.BytesRead;

        Assert.IsTrue(worksheet.IsPending);
        Assert.AreEqual("Sheet1", worksheet.Name);
        Assert.IsEmpty(harness.Codes);

        AssertValue(Num(7), worksheet, 0, 0);

        Assert.IsFalse(worksheet.IsPending);
        Assert.IsGreaterThan(afterOpen, source.BytesRead, "The worksheet part is read on first access.");
    }

    [TestMethod]
    public void Worksheet_EveryEntryPointParsesTheWorksheetOnce()
    {
        byte[] sheet = Sheet(
            "<row r=\"2\" hidden=\"1\"><c r=\"B2\"><v>1</v></c></row>",
            "<cols><col min=\"3\" max=\"3\" hidden=\"1\" style=\"2\"/></cols>");
        using var harness = new Harness();

        Worksheet byRow = Load(harness, sheet);
        Assert.IsTrue(byRow.IsRowHidden(1));
        Assert.IsFalse(byRow.IsPending);

        Worksheet byColumn = Load(harness, sheet);
        Assert.IsTrue(byColumn.IsColumnHidden(2));

        Worksheet byRange = Load(harness, sheet);
        Assert.IsNotNull(byRange.UsedRange);

        Worksheet byStore = Load(harness, sheet);
        Assert.AreEqual(1, byStore.Store.Count);

        Worksheet byRowStyles = Load(harness, sheet);
        Assert.AreEqual(1, byRowStyles.ColumnStyles.Count);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void Worksheet_OfASecondWorksheetReadsItsOwnPartEvenWhenOtherSheetsAreNotWorksheets()
    {
        byte[] first = Sheet("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>");
        byte[] chart = Sheet(string.Empty);
        byte[] third = Sheet("<row r=\"1\"><c r=\"A1\"><v>3</v></c></row>");
        byte[] package = WorkbookTestPackages.Package(
            sheets: [new TestSheet("One"), new TestSheet("Chart", "chartsheet"), new TestSheet("Three")],
            worksheetParts: [first, chart, third]);
        using var harness = new Harness();

        ChartWorkbook workbook = harness.Read(package).Workbook!;

        AssertValue(Num(3), workbook.Worksheets[1], 0, 0);
        AssertValue(Num(1), workbook.Worksheets[0], 0, 0);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void Worksheet_ThatIsDamagedOrForeign_IsEmptyAndReportedOnce()
    {
        byte[] garbage = WorkbookTestPackages.Utf8("not xml at all");
        byte[] foreign = WorkbookTestPackages.Utf8("<workbook xmlns=\"" + Ns + "\"/>");
        byte[] fine = Sheet("<row r=\"1\"><c r=\"A1\"><v>9</v></c></row>");
        byte[] package = WorkbookTestPackages.Package(
            sheets: [new TestSheet("Fine"), new TestSheet("Garbage"), new TestSheet("Foreign")],
            worksheetParts: [fine, garbage, foreign]);
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(package).Workbook!;

        Assert.IsEmpty(harness.Codes, "Opening the workbook parses no worksheet.");
        AssertValue(Num(9), workbook.Worksheets[0], 0, 0);
        Assert.IsNull(workbook.Worksheets[1].UsedRange);
        Assert.IsNull(workbook.Worksheets[1].UsedRange);
        Assert.IsNull(workbook.Worksheets[2].UsedRange);

        AssertCodes(harness, "PS1607", "PS1607");
    }

    [TestMethod]
    public void Worksheet_CutOffInTheMiddle_KeepsTheCellsBeforeTheDamage()
    {
        byte[] sheet = WorkbookTestPackages.Utf8(
            "<worksheet xmlns=\"" + Ns + "\"><sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"><v>2");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet);

        AssertValue(Num(1), worksheet, 0, 0);
        AssertNotStored(worksheet, 0, 1);

        AssertCodes(harness, "PS1607");
    }

    [TestMethod]
    public void Worksheet_AccessAfterCancellation_ThrowsAndKeepsThrowing()
    {
        using var cancellation = new CancellationTokenSource();
        using var harness = new Harness(cancellation: cancellation.Token);
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>"));
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => worksheet.UsedRange);
        Assert.Throws<OperationCanceledException>(() => worksheet.IsRowHidden(0));
    }

    [TestMethod]
    public void Worksheet_InAStrictPackage_ReadsThroughTheNamespaceMapping()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\" hidden=\"true\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"b\"><v>1</v></c><c r=\"C1\"><f>A1</f><v>4</v></c></row>",
            ns: StrictNs);
        byte[] package = Workbook(sheet, Sst("<si><t>strict</t></si>", StrictNs), strict: true);
        using var harness = new Harness();

        Worksheet worksheet = harness.Read(package).Workbook!.Worksheets[0];

        AssertValue(Text("strict"), worksheet, 0, 0);
        AssertValue(CellValue.FromBoolean(true), worksheet, 0, 1);
        AssertValue(Num(4), worksheet, 0, 2);
        Assert.AreEqual("A1", worksheet[0, 2].Formula);
        Assert.IsTrue(worksheet.IsRowHidden(0));
        Assert.IsEmpty(harness.Codes);
    }

    // ------------------------------------------------------------------ all-value-types

    [TestMethod]
    public void Cells_OfAllValueTypes_AreTypedByTheValueTable()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\">"
            + "<c r=\"A1\"><v>1.5</v></c>"
            + "<c r=\"B1\" t=\"n\"><v>42</v></c>"
            + "<c r=\"C1\" t=\"s\"><v>1</v></c>"
            + "<c r=\"D1\" t=\"str\"><f>\"x\"&amp;\"y\"</f><v>xy</v></c>"
            + "<c r=\"E1\" t=\"inlineStr\"><is><t>inline</t></is></c>"
            + "<c r=\"F1\" t=\"b\"><v>1</v></c>"
            + "<c r=\"G1\" t=\"b\"><v>0</v></c>"
            + "<c r=\"H1\" t=\"e\"><v>#DIV/0!</v></c>"
            + "<c r=\"I1\" t=\"str\"><f>\"\"</f><v></v></c>"
            + "<c r=\"J1\" t=\"str\"><f>\"\"</f><v/></c>"
            + "</row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, Sst("<si><t>zero</t></si><si><t>one</t></si>"));

        AssertValue(Num(1.5), worksheet, 0, 0);
        AssertValue(Num(42), worksheet, 0, 1);
        AssertValue(Text("one"), worksheet, 0, 2);
        AssertValue(Text("xy"), worksheet, 0, 3);
        AssertValue(Text("inline"), worksheet, 0, 4);
        AssertValue(CellValue.FromBoolean(true), worksheet, 0, 5);
        AssertValue(CellValue.FromBoolean(false), worksheet, 0, 6);
        AssertValue(CellValue.FromError(CellError.Div0), worksheet, 0, 7);
        AssertValue(Text(string.Empty), worksheet, 0, 8);
        AssertValue(Text(string.Empty), worksheet, 0, 9);
        Assert.AreEqual(2, RecordAt(worksheet, 0, 2).SharedStringIndexPlusOne);
        Assert.AreEqual(0, RecordAt(worksheet, 0, 0).SharedStringIndexPlusOne);
        Assert.AreEqual("\"x\"&\"y\"", worksheet[0, 3].Formula);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    [DataRow("1.5", 1.5)]
    [DataRow("-0.25", -0.25)]
    [DataRow(".5", 0.5)]
    [DataRow("5.", 5.0)]
    [DataRow("+7", 7.0)]
    [DataRow("1E3", 1000.0)]
    [DataRow("2.5e-1", 0.25)]
    [DataRow("  12  ", 12.0)]
    [DataRow("123456789012345678", 123456789012345678.0)]
    public void Number_InInvariantForm_Loads(string text, double expected)
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\"><v>" + text + "</v></c></row>"));

        AssertValue(Num(expected), worksheet, 0, 0);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    [DataRow("INF")]
    [DataRow("-INF")]
    [DataRow("NaN")]
    [DataRow("1e999")]
    [DataRow("-1e999")]
    public void Number_ThatIsNotFinite_LoadsAsNumError(string text)
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\"><v>" + text + "</v></c></row>"));

        AssertValue(CellValue.FromError(CellError.Num), worksheet, 0, 0);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    [DataRow("Infinity")]
    [DataRow("0x10")]
    [DataRow("1,5")]
    [DataRow("1.5.2")]
    [DataRow("inf")]
    [DataRow("one")]
    public void Number_ThatIsNotANumber_ContradictsItsType(string text)
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\"><v>" + text + "</v></c></row>"));

        AssertNotStored(worksheet, 0, 0);
        AssertCodes(harness, "PS1607");
    }

    [TestMethod]
    public void NumberWithoutText_IsAnEmptyCellWithoutDiagnostics()
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\"><v></v></c><c r=\"B1\"><v/></c><c r=\"C1\"/></row>"));

        Assert.IsNull(worksheet.UsedRange);
        Assert.IsEmpty(harness.Codes);
    }

    // ------------------------------------------------------------------ dates (t="d")

    [TestMethod]
    [DataRow("2024-03-15", 45366.0)]
    [DataRow("2024-03-15T12:00:00", 45366.5)]
    [DataRow("2024-03-15T12:00:00Z", 45366.5)]
    [DataRow("2024-03-15T12:00:00+05:30", 45366.5)]
    [DataRow("2024-03-15T12:00:00-08:00", 45366.5)]
    [DataRow("2024-03-15T06:00", 45366.25)]
    [DataRow("2024-03-15T06:00:00.000", 45366.25)]
    [DataRow("2024-03-15Z", 45366.0)]
    [DataRow("1900-01-01", 1.0)]
    [DataRow("1900-03-01", 61.0)]
    [DataRow("06:00:00", 0.25)]
    [DataRow("18:00", 0.75)]
    [DataRow("18:00:00-05:00", 0.75)]
    [DataRow("00:00:00", 0.0)]
    public void IsoDate_ConvertsToASerialOfThe1900System(string text, double expected)
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\" t=\"d\"><v>" + text + "</v></c></row>"));

        AssertValue(Num(expected), worksheet, 0, 0);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void IsoDate_InA1904Workbook_ConvertsToASerialOfThe1904System()
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\" t=\"d\"><v>2024-03-15T12:00:00</v></c><c r=\"B1\" t=\"d\"><v>1904-01-01</v></c></row>"), workbookAttributes: "date1904=\"1\"");

        AssertValue(Num(43904.5), worksheet, 0, 0);
        AssertValue(Num(0), worksheet, 0, 1);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    [DataRow("1899-12-31")]
    [DataRow("not a date")]
    [DataRow("2024-13-01")]
    [DataRow("2024-03-15T25:00:00")]
    [DataRow("15/03/2024")]
    [DataRow("")]
    public void IsoDate_ThatCannotBeConverted_ContradictsItsType(string text)
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\" t=\"d\"><v>" + text + "</v></c></row>"));

        AssertNotStored(worksheet, 0, 0);
        AssertCodes(harness, "PS1607");
    }

    // ------------------------------------------------------------------ rows-without-r

    [TestMethod]
    public void RowsAndCellsWithoutR_TakeThePositionAfterThePreviousOne()
    {
        byte[] sheet = Sheet(
            "<row><c><v>1</v></c><c><v>2</v></c></row>"
            + "<row r=\"5\"><c r=\"C5\"><v>3</v></c><c><v>4</v></c><c r=\"H5\"><v>5</v></c><c><v>6</v></c></row>"
            + "<row><c><v>7</v></c></row>"
            + "<row/>"
            + "<row><c r=\"B8\"><v>8</v></c></row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet);

        AssertValue(Num(1), worksheet, 0, 0);
        AssertValue(Num(2), worksheet, 0, 1);
        AssertValue(Num(3), worksheet, 4, 2);
        AssertValue(Num(4), worksheet, 4, 3);
        AssertValue(Num(5), worksheet, 4, 7);
        AssertValue(Num(6), worksheet, 4, 8);
        AssertValue(Num(7), worksheet, 5, 0);
        AssertValue(Num(8), worksheet, 7, 1);
        Assert.AreEqual(8, worksheet.Store.Count);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void Cell_WhoseAddressIsInAnotherRowThanItsRowElement_KeepsItsAddressAndTheNextCellWithoutROnlyTakesTheNextColumn()
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"2\"><c r=\"A9\"><v>1</v></c><c><v>2</v></c></row>"));

        AssertValue(Num(1), worksheet, 8, 0);
        AssertValue(Num(2), worksheet, 1, 1);
        Assert.AreEqual(2, worksheet.Store.Count);
    }

    [TestMethod]
    public void CellAddresses_AreCaseInsensitiveAndAtTheEdgesOfTheGrid()
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1048576\"><c r=\"xfd1048576\"><v>1</v></c></row><row r=\"1\"><c r=\"a1\"><v>2</v></c></row>"));

        AssertValue(Num(1), worksheet, 1_048_575, 16_383);
        AssertValue(Num(2), worksheet, 0, 0);
        CellRange used = worksheet.UsedRange!.Value;
        Assert.AreEqual((0, 0), (used.Start.Row, used.Start.Column));
        Assert.AreEqual((1_048_575, 16_383), (used.End.Row, used.End.Column));
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void RowsAndCellsAtInvalidPositions_AreLeftOutAndReportedWithPs1602()
    {
        byte[] sheet = Sheet(
            "<row r=\"0\"><c r=\"A1\"><v>1</v></c></row>"
            + "<row r=\"1048577\"><c r=\"A1\"><v>2</v></c></row>"
            + "<row r=\"x\"><c r=\"A1\"><v>3</v></c></row>"
            + "<row r=\"2\"><c r=\"A0\"><v>4</v></c><c r=\"XFE1\"><v>5</v></c><c r=\"1A\"><v>6</v></c><c r=\"A1048577\"><v>7</v></c><c r=\"$A$1\"><v>8</v></c><c r=\"B2\"><v>9</v></c></row>"
            + "<row r=\"3\"><c r=\"XFD3\"><v>10</v></c><c><v>11</v></c></row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet);

        Assert.AreEqual(2, worksheet.Store.Count);
        AssertValue(Num(9), worksheet, 1, 1);
        AssertValue(Num(10), worksheet, 2, 16_383);
        Assert.AreEqual(2, harness.Codes.Length, "One report for the row addresses and one for the cell addresses.");
        Assert.IsTrue(harness.Codes.All(static code => code == "PS1602"));
    }

    [TestMethod]
    public void RowWithoutR_AfterTheLastRow_IsLeftOut()
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1048576\"><c r=\"A1048576\"><v>1</v></c></row><row><c r=\"B1\"><v>2</v></c></row>"));

        Assert.AreEqual(1, worksheet.Store.Count);
        AssertCodes(harness, "PS1602");
    }

    [TestMethod]
    public void CellsReadInAnyOrder_LaterOneWinsAtTheSamePosition()
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"2\"><c r=\"B2\"><v>1</v></c></row><row r=\"1\"><c r=\"A1\"><v>2</v></c></row><row r=\"2\"><c r=\"B2\"><v>3</v></c></row>"));

        AssertValue(Num(3), worksheet, 1, 1);
        AssertValue(Num(2), worksheet, 0, 0);
        Assert.AreEqual(2, worksheet.Store.Count);
    }

    // ------------------------------------------------------------------ shared strings

    private const string RichStrings =
        "<si><t>plain</t></si>"
        + "<si><r><rPr><b/><sz val=\"11\"/></rPr><t xml:space=\"preserve\">Hello </t></r><r><t>World</t></r></si>"
        + "<si><t>kana</t><rPh sb=\"0\" eb=\"1\"><t>ka</t></rPh><phoneticPr fontId=\"1\"/></si>"
        + "<si><t xml:space=\"preserve\">  spaced  </t></si>"
        + "<si><t> trimmed? </t></si>"
        + "<si/>";

    [TestMethod]
    public void SharedStrings_KeepRichRunsAndExposeTheConcatenatedText()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c><c r=\"C1\" t=\"s\"><v>2</v></c><c r=\"D1\" t=\"s\"><v>3</v></c>"
            + "<c r=\"E1\" t=\"s\"><v>4</v></c><c r=\"F1\" t=\"s\"><v>5</v></c></row>");
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(Workbook(sheet, Sst(RichStrings))).Workbook!;
        Worksheet worksheet = workbook.Worksheets[0];

        AssertValue(Text("plain"), worksheet, 0, 0);
        AssertValue(Text("Hello World"), worksheet, 0, 1);
        AssertValue(Text("kana"), worksheet, 0, 2);
        AssertValue(Text("  spaced  "), worksheet, 0, 3);
        AssertValue(Text(" trimmed? "), worksheet, 0, 4);
        AssertValue(Text(string.Empty), worksheet, 0, 5);

        SharedStringTable table = workbook.Source!.SharedStrings;
        Assert.AreEqual(6, table.Count);
        Assert.IsFalse(table.Entries[0].IsRich);
        Assert.IsTrue(table.Entries[1].IsRich);
        SharedStringRun[] runs = [.. table.Entries[1].Runs!];
        Assert.HasCount(2, runs);
        Assert.AreEqual("Hello ", runs[0].Text);
        Assert.IsNotNull(runs[0].PropertiesXml);
        Assert.Contains("<b", runs[0].PropertiesXml!);
        Assert.Contains("sz", runs[0].PropertiesXml!);
        Assert.AreEqual("World", runs[1].Text);
        Assert.IsNull(runs[1].PropertiesXml);
        Assert.IsFalse(table.Entries[2].IsRich);
        Assert.HasCount(2, table.Entries[2].PhoneticXml!);
        Assert.Contains("rPh", table.Entries[2].PhoneticXml![0]);
        Assert.Contains("phoneticPr", table.Entries[2].PhoneticXml![1]);
        Assert.AreEqual(2, RecordAt(worksheet, 0, 1).SharedStringIndexPlusOne);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void SharedStrings_AreReadOnFirstUseOnly()
    {
        TestWorkbookPart broken = new("sharedStrings.xml", SstType, "sharedStrings", WorkbookTestPackages.Utf8("<sst xmlns=\"" + Ns + "\"><si><t>unfinished"));
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\" t=\"str\"><v>no sst needed</v></c></row>"), broken);

        AssertValue(Num(1), worksheet, 0, 0);
        AssertValue(Text("no sst needed"), worksheet, 0, 1);
        Assert.IsEmpty(harness.Codes, "A worksheet without shared-string cells never reads the part.");

        using var second = new Harness();
        Worksheet withString = Load(second, Sheet("<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c></row>"), broken);
        AssertNotStored(withString, 0, 0);
        Assert.AreEqual(2, second.Codes.Count(static code => code == "PS1607"), "The damaged part, and the cell that names an entry of it.");
    }

    [TestMethod]
    public void SharedStringCells_WithoutASharedStringsPart_ContradictTheirType()
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c></row>"));

        AssertNotStored(worksheet, 0, 0);
        AssertCodes(harness, "PS1607");
    }

    // ------------------------------------------------------------------ escapes

    [TestMethod]
    public void Escapes_AreDecodedInSharedStringsInlineStringsAndFormulaTextResults()
    {
        string items =
            "<si><t>_x0041_BC</t></si>"
            + "<si><t>_x005F_x0041_</t></si>"
            + "<si><t>_x000D__x000A_</t></si>"
            + "<si><t>_xD83D__xDE00_</t></si>"
            + "<si><t>_xZZZZ_ _x00 _x0041 x0041_</t></si>"
            + "<si><r><t>_x00e9_</t></r><r><t>_X0041_</t></r></si>";
        byte[] sheet = Sheet(
            "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c><c r=\"C1\" t=\"s\"><v>2</v></c><c r=\"D1\" t=\"s\"><v>3</v></c>"
            + "<c r=\"E1\" t=\"s\"><v>4</v></c><c r=\"F1\" t=\"s\"><v>5</v></c>"
            + "<c r=\"G1\" t=\"inlineStr\"><is><t>_x0042_</t></is></c>"
            + "<c r=\"H1\" t=\"inlineStr\"><is><r><t>a_x0043_</t></r><r><t>_x0044_b</t></r></is></c>"
            + "<c r=\"I1\" t=\"str\"><f>A1</f><v>_x0045_</v></c></row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, Sst(items));

        AssertValue(Text("ABC"), worksheet, 0, 0);
        AssertValue(Text("_x0041_"), worksheet, 0, 1);
        AssertValue(Text("\r\n"), worksheet, 0, 2);
        AssertValue(Text("\U0001F600"), worksheet, 0, 3);
        AssertValue(Text("_xZZZZ_ _x00 _x0041 x0041_"), worksheet, 0, 4);
        AssertValue(Text("\u00e9_X0041_"), worksheet, 0, 5);
        AssertValue(Text("B"), worksheet, 0, 6);
        AssertValue(Text("aCDb"), worksheet, 0, 7);
        AssertValue(Text("E"), worksheet, 0, 8);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    [DataRow("", "")]
    [DataRow("plain", "plain")]
    [DataRow("_x0041_", "A")]
    [DataRow("__x0041_", "_A")]
    [DataRow("_x0041__x0042_", "AB")]
    [DataRow("_x005F_x0041_", "_x0041_")]
    [DataRow("_x004_", "_x004_")]
    [DataRow("_x00410_", "_x00410_")]
    [DataRow("_x", "_x")]
    [DataRow("_x0041", "_x0041")]
    [DataRow("a_x0000_b", "a\0b")]
    public void DecodeEscapes_ReplacesOnlyCompleteEscapes(string text, string expected)
    {
        Assert.AreEqual(expected, SpreadsheetXml.DecodeEscapes(text));
    }

    [TestMethod]
    public void InlineString_WithoutAnIsElement_IsEmptyOrContradictsItsType()
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"/><c r=\"B1\" t=\"inlineStr\"><v> </v></c><c r=\"C1\" t=\"inlineStr\"><v>text</v></c></row>"));

        Assert.IsNull(worksheet.UsedRange);
        AssertCodes(harness, "PS1607");
    }

    // ------------------------------------------------------------------ contradicting types

    [TestMethod]
    public void ValuesThatContradictTheirType_LoadAsEmptyCellsAndAreReportedOncePerWorksheet()
    {
        string cells =
            "<c r=\"A1\" t=\"b\"><v>2</v></c>"
            + "<c r=\"B1\" t=\"s\"><v>99</v></c>"
            + "<c r=\"C1\" t=\"s\"><v>abc</v></c>"
            + "<c r=\"D1\" t=\"n\"><v>abc</v></c>"
            + "<c r=\"E1\" t=\"e\"><v></v></c>"
            + "<c r=\"F1\" t=\"d\"><v>not a date</v></c>"
            + "<c r=\"G1\" t=\"b\"><v>1</v></c>"
            + "<c r=\"H1\" t=\"zz\"><v>1</v></c>"
            + "<c r=\"I1\" t=\"b\"><f>1+1</f><v>true</v></c>"
            + "<c r=\"J1\" t=\"s\"><v>-1</v></c>";
        byte[] first = Sheet("<row r=\"1\">" + cells + "</row>");
        byte[] second = Sheet("<row r=\"1\"><c r=\"A1\" t=\"b\"><v>7</v></c></row>");
        byte[] third = Sheet("<row r=\"1\"><c r=\"A1\" t=\"b\"><v>1</v></c></row>");
        byte[] package = WorkbookTestPackages.Package(
            sheets: [new TestSheet("One"), new TestSheet("Two"), new TestSheet("Three")],
            worksheetParts: [first, second, third],
            extraParts: [Sst("<si><t>only</t></si>")]);
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(package).Workbook!;

        Worksheet one = workbook.Worksheets[0];
        AssertValue(CellValue.FromBoolean(true), one, 0, 6);
        foreach (int column in new[] { 0, 1, 2, 3, 4, 5, 7, 9 })
        {
            AssertNotStored(one, 0, column);
        }

        CellRecord formula = RecordAt(one, 0, 8);
        Assert.AreEqual("1+1", formula.Formula);
        Assert.AreEqual(CellValueKind.Empty, formula.Value.Kind);
        Assert.AreEqual(2, one.Store.Count);
        Assert.AreEqual(1, harness.Codes.Length, "One worksheet, one report.");

        AssertNotStored(workbook.Worksheets[1], 0, 0);
        AssertCodes(harness, "PS1607", "PS1607");

        AssertValue(CellValue.FromBoolean(true), workbook.Worksheets[2], 0, 0);
        AssertCodes(harness, "PS1607", "PS1607");
    }

    // ------------------------------------------------------------------ error literals

    [TestMethod]
    public void ErrorLiterals_OfTheTenCellErrors_LoadAsTheirValues()
    {
        string[] literals = ["#NULL!", "#DIV/0!", "#VALUE!", "#REF!", "#NAME?", "#NUM!", "#N/A", "#GETTING_DATA", "#SPILL!", "#CALC!"];
        var cells = new System.Text.StringBuilder("<row r=\"1\">");
        foreach (string literal in literals)
        {
            cells.Append("<c t=\"e\"><v>").Append(literal).Append("</v></c>");
        }

        cells.Append("</row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet(cells.ToString()));

        for (int i = 0; i < literals.Length; i++)
        {
            CellValue value = worksheet[0, i].Value;
            Assert.AreEqual(CellValueKind.Error, value.Kind);
            Assert.AreEqual((CellError)i, value.Error, literals[i]);
            Assert.IsNull(value.Text);
        }

        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    [DataRow("#FOO!")]
    [DataRow("#n/a")]
    [DataRow("#NULL")]
    [DataRow("#REF")]
    [DataRow("not an error")]
    public void ErrorLiteral_OutsideTheTen_LoadsAsValueAndKeepsTheLiteral(string literal)
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\" t=\"e\"><v>" + literal + "</v></c></row>"));

        CellValue value = worksheet[0, 0].Value;
        Assert.AreEqual(CellValueKind.Error, value.Kind);
        Assert.AreEqual(CellError.Value, value.Error);
        Assert.AreEqual(literal, value.Text);
        Assert.IsEmpty(harness.Codes);
    }

    // ------------------------------------------------------------------ formulas

    [TestMethod]
    public void NormalFormulas_KeepTheirTextCaFlagAndCachedValue()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\"><c r=\"A1\"><f>SUM(B1:B2)</f><v>3</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\"><f ca=\"1\">NOW()</f><v>45366.5</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\" t=\"str\"><f>\"a\"&amp;\"b\"</f><v>ab</v></c></row>"
            + "<row r=\"4\"><c r=\"A4\"><f>B1</f></c></row>"
            + "<row r=\"5\"><c r=\"A5\"><f aca=\"1\" bx=\"1\">X</f><v>1</v></c></row>"
            + "<row r=\"6\"><c r=\"A6\" t=\"b\"><f>TRUE</f><v>1</v></c><c r=\"B6\" t=\"e\"><f>1/0</f><v>#DIV/0!</v></c></row>"
            + "<row r=\"7\"><c r=\"A7\"><f ca=\"false\">1</f><v>1</v></c><c r=\"B7\"><f></f><v>2</v></c></row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet);

        Assert.AreEqual("SUM(B1:B2)", worksheet[0, 0].Formula);
        AssertValue(Num(3), worksheet, 0, 0);
        Assert.IsNull(RecordAt(worksheet, 0, 0).FormulaDetails);

        CellFormulaDetails always = RecordAt(worksheet, 1, 0).FormulaDetails!;
        Assert.IsTrue(always.CalculateAlways);
        Assert.AreEqual(CellFormulaKind.Normal, always.Kind);
        Assert.AreEqual("NOW()", worksheet[1, 0].Formula);

        Assert.AreEqual("\"a\"&\"b\"", worksheet[2, 0].Formula);
        AssertValue(Text("ab"), worksheet, 2, 0);

        Assert.AreEqual("B1", worksheet[3, 0].Formula);
        Assert.AreEqual(CellValueKind.Empty, RecordAt(worksheet, 3, 0).Value.Kind, "A formula without a cached value has no value stored.");

        CellFormulaDetails others = RecordAt(worksheet, 4, 0).FormulaDetails!;
        Assert.IsFalse(others.CalculateAlways);
        KeyValuePair<string, string>[] expectedOthers = [new("aca", "1"), new("bx", "1")];
        CollectionAssert.AreEqual(expectedOthers, others.OtherAttributes.ToArray());

        AssertValue(CellValue.FromBoolean(true), worksheet, 5, 0);
        AssertValue(CellValue.FromError(CellError.Div0), worksheet, 5, 1);
        Assert.AreEqual("1/0", worksheet[5, 1].Formula);

        Assert.IsNull(RecordAt(worksheet, 6, 0).FormulaDetails);
        Assert.IsNull(worksheet[6, 1].Formula, "A formula element without text holds no formula.");
        AssertValue(Num(2), worksheet, 6, 1);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void FormulasWithInvalidAttributes_FallBackToNormalFormulasWithPs1602()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\"><c r=\"A1\"><f t=\"bogus\">Y</f><v>1</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\"><f t=\"shared\">Z</f><v>2</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\"><f t=\"array\">Q</f><v>3</v></c></row>"
            + "<row r=\"4\"><c r=\"A4\"><f t=\"array\" ref=\"A4:ZZZ99999999\">R</f><v>4</v></c></row>"
            + "<row r=\"5\"><c r=\"A5\"><f ca=\"maybe\">S</f><v>5</v></c></row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet);

        string[] expected = ["Y", "Z", "Q", "R", "S"];
        for (int row = 0; row < expected.Length; row++)
        {
            Assert.AreEqual(expected[row], worksheet[row, 0].Formula);
            Assert.IsNull(RecordAt(worksheet, row, 0).FormulaDetails);
            AssertValue(Num(row + 1), worksheet, row, 0);
        }

        Assert.AreEqual(4, harness.Codes.Length, "One report per attribute: t, si, ref and ca.");
        Assert.IsTrue(harness.Codes.All(static code => code == "PS1602"));
    }

    [TestMethod]
    public void SharedFormulas_KeepTheGroupAndTheAnchorRangeAndLeaveTheMembersWithoutText()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\"><c r=\"A1\"><f t=\"shared\" ref=\"A1:A3\" si=\"0\">B1*2</f><v>2</v></c><c r=\"C1\"><f t=\"shared\" ref=\"C1:D1\" si=\"1\">A1+1</f><v>3</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\"><f t=\"shared\" si=\"0\"/><v>4</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\"><f t=\"shared\" si=\"0\"/><v>6</v></c></row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet);

        CellRecord anchor = RecordAt(worksheet, 0, 0);
        Assert.AreEqual("B1*2", anchor.Formula);
        Assert.AreEqual(CellFormulaKind.Shared, anchor.FormulaDetails!.Kind);
        Assert.AreEqual(0, anchor.FormulaDetails.SharedIndex);
        Assert.AreEqual(new GridRange(0, 0, 2, 0), anchor.FormulaDetails.Range);
        Assert.IsTrue(anchor.FormulaDetails.IsSharedAnchor);
        Assert.IsFalse(anchor.FormulaDetails.IsDynamicArray);

        CellRecord second = RecordAt(worksheet, 0, 2);
        Assert.AreEqual(1, second.FormulaDetails!.SharedIndex);
        Assert.AreEqual(new GridRange(0, 2, 0, 3), second.FormulaDetails.Range);

        for (int row = 1; row <= 2; row++)
        {
            CellRecord member = RecordAt(worksheet, row, 0);
            Assert.IsNull(member.Formula, "Expansion of the members is the task of T16.20.07.");
            Assert.AreEqual(CellFormulaKind.Shared, member.FormulaDetails!.Kind);
            Assert.AreEqual(0, member.FormulaDetails.SharedIndex);
            Assert.IsNull(member.FormulaDetails.Range);
            Assert.IsFalse(member.FormulaDetails.IsSharedAnchor);
            AssertValue(Num(2 * (row + 1)), worksheet, row, 0);
        }

        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void ArrayFormulas_KeepTheirRangeAndAreNotDynamicWithoutMetadata()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\"><c r=\"A1\"><f t=\"array\" ref=\"A1:A2\">SUM(B1:B2)</f><v>3</v></c><c r=\"C3\" cm=\"1\"><f t=\"array\" ref=\"C3\">1</f><v>1</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\"><v>3</v></c></row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet);

        CellRecord anchor = RecordAt(worksheet, 0, 0);
        Assert.AreEqual("SUM(B1:B2)", anchor.Formula);
        Assert.AreEqual(CellFormulaKind.Array, anchor.FormulaDetails!.Kind);
        Assert.AreEqual(new GridRange(0, 0, 1, 0), anchor.FormulaDetails.Range);
        Assert.IsFalse(anchor.FormulaDetails.IsDynamicArray);
        Assert.IsNull(anchor.FormulaDetails.MetadataIndex);
        AssertValue(Num(3), worksheet, 1, 0);
        Assert.IsNull(worksheet[1, 0].Formula);

        CellRecord single = RecordAt(worksheet, 2, 2);
        Assert.AreEqual(new GridRange(2, 2, 2, 2), single.FormulaDetails!.Range);
        Assert.AreEqual(1, single.FormulaDetails.MetadataIndex);
        Assert.IsFalse(single.FormulaDetails.IsDynamicArray, "Without a metadata part cm names nothing.");
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void ArrayRange_GivenWithItsCornersReversed_IsPutInOrder()
    {
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, Sheet("<row r=\"1\"><c r=\"A1\"><f t=\"array\" ref=\"B3:A1\">X</f><v>1</v></c></row>"));

        Assert.AreEqual(new GridRange(0, 0, 2, 1), RecordAt(worksheet, 0, 0).FormulaDetails!.Range);
    }

    private const string DynamicMetadata =
        "<metadataTypes count=\"2\"><metadataType name=\"XLDAPR\" minSupportedVersion=\"120000\" copy=\"1\" pasteAll=\"1\" pasteValues=\"1\" merge=\"1\" splitFirst=\"1\" rowColShift=\"1\" clearFormats=\"1\" clearComments=\"1\" assign=\"1\" coerce=\"1\" cellMeta=\"1\"/>"
        + "<metadataType name=\"XLRICHVALUE\" minSupportedVersion=\"120000\"/></metadataTypes>"
        + "<futureMetadata name=\"XLDAPR\" count=\"2\">"
        + "<bk><extLst><ext uri=\"{bdbb8cdc-fa1e-496e-a857-3c3f30c029c3}\"><xda:dynamicArrayProperties fDynamic=\"1\" fCollapsed=\"0\"/></ext></extLst></bk>"
        + "<bk><extLst><ext uri=\"{bdbb8cdc-fa1e-496e-a857-3c3f30c029c3}\"><xda:dynamicArrayProperties fDynamic=\"0\" fCollapsed=\"0\"/></ext></extLst></bk>"
        + "</futureMetadata>"
        + "<cellMetadata count=\"4\"><bk><rc t=\"1\" v=\"0\"/></bk><bk><rc t=\"2\" v=\"0\"/></bk><bk><rc t=\"1\" v=\"1\"/></bk><bk><rc t=\"1\" v=\"7\"/></bk></cellMetadata>";

    [TestMethod]
    public void DynamicArrayAnchors_AreRecognisedThroughCmAndTheMetadataPart()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\"><c r=\"A1\" cm=\"1\"><f t=\"array\" ref=\"A1:A3\">SEQUENCE(3)</f><v>1</v></c><c r=\"C1\" cm=\"2\"><f t=\"array\" ref=\"C1\">1</f><v>1</v></c>"
            + "<c r=\"D1\" cm=\"3\"><f t=\"array\" ref=\"D1\">1</f><v>1</v></c><c r=\"E1\" cm=\"4\"><f t=\"array\" ref=\"E1\">1</f><v>1</v></c>"
            + "<c r=\"F1\" cm=\"9\"><f t=\"array\" ref=\"F1\">1</f><v>1</v></c><c r=\"G1\" cm=\"1\"><f>1</f><v>1</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\"><v>2</v></c></row><row r=\"3\"><c r=\"A3\"><v>3</v></c></row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, Metadata(DynamicMetadata));

        CellFormulaDetails anchor = RecordAt(worksheet, 0, 0).FormulaDetails!;
        Assert.IsTrue(anchor.IsDynamicArray);
        Assert.AreEqual(CellFormulaKind.Array, anchor.Kind);
        Assert.AreEqual(1, anchor.MetadataIndex);
        Assert.AreEqual(new GridRange(0, 0, 2, 0), anchor.Range);
        Assert.AreEqual("SEQUENCE(3)", worksheet[0, 0].Formula);

        Assert.IsFalse(RecordAt(worksheet, 0, 2).FormulaDetails!.IsDynamicArray, "Another metadata type.");
        Assert.IsFalse(RecordAt(worksheet, 0, 3).FormulaDetails!.IsDynamicArray, "fDynamic is 0.");
        Assert.IsFalse(RecordAt(worksheet, 0, 4).FormulaDetails!.IsDynamicArray, "The future-metadata block does not exist.");
        Assert.IsFalse(RecordAt(worksheet, 0, 5).FormulaDetails!.IsDynamicArray, "The cell-metadata block does not exist.");
        Assert.AreEqual(9, RecordAt(worksheet, 0, 5).FormulaDetails!.MetadataIndex);
        Assert.IsNull(RecordAt(worksheet, 0, 6).FormulaDetails, "cm on a plain formula is not an anchor.");
        AssertValue(Num(2), worksheet, 1, 0);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void DynamicArrayMetadata_ThatIsDamaged_LeavesNoAnchorAndIsReportedOnce()
    {
        byte[] sheet = Sheet(
            "<row r=\"1\"><c r=\"A1\" cm=\"1\"><f t=\"array\" ref=\"A1\">1</f><v>1</v></c><c r=\"B1\" cm=\"1\"><f t=\"array\" ref=\"B1\">1</f><v>1</v></c></row>");
        TestWorkbookPart broken = new("metadata.xml", MetadataType, "sheetMetadata", WorkbookTestPackages.Utf8("<metadata xmlns=\"" + Ns + "\"><metadataTypes"));
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, broken);

        Assert.IsFalse(RecordAt(worksheet, 0, 0).FormulaDetails!.IsDynamicArray);
        Assert.IsFalse(RecordAt(worksheet, 0, 1).FormulaDetails!.IsDynamicArray);
        AssertCodes(harness, "PS1607");
    }

    [TestMethod]
    public void DataTableFormulas_AreKeptAsConstantsWithTheirAttributes()
    {
        byte[] sheet = Sheet(
            "<row r=\"2\"><c r=\"B2\"><f t=\"dataTable\" ref=\"B2:C3\" dt2D=\"1\" dtr=\"1\" r1=\"A1\" r2=\"A2\"/><v>5</v></c><c r=\"C2\"><v>6</v></c></row>"
            + "<row r=\"3\"><c r=\"B3\"><f t=\"dataTable\" ref=\"B3\" ca=\"1\">ignored</f><v>7</v></c></row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet);

        CellRecord table = RecordAt(worksheet, 1, 1);
        Assert.IsNull(table.Formula);
        Assert.IsNull(worksheet[1, 1].Formula);
        AssertValue(Num(5), worksheet, 1, 1);
        Assert.AreEqual(CellFormulaKind.DataTable, table.FormulaDetails!.Kind);
        Assert.AreEqual(new GridRange(1, 1, 2, 2), table.FormulaDetails.Range);
        KeyValuePair<string, string>[] expected = [new("dt2D", "1"), new("dtr", "1"), new("r1", "A1"), new("r2", "A2")];
        CollectionAssert.AreEqual(expected, table.FormulaDetails.OtherAttributes.ToArray());

        CellRecord withText = RecordAt(worksheet, 2, 1);
        Assert.IsNull(withText.Formula, "A data table is a constant whatever text its element holds.");
        Assert.IsTrue(withText.FormulaDetails!.CalculateAlways);
        AssertValue(Num(7), worksheet, 2, 1);
        Assert.IsEmpty(harness.Codes);
    }

    // ------------------------------------------------------------------ hidden rows, columns and styles

    [TestMethod]
    public void HiddenRowsAndColumns_DriveTheHiddenQueries()
    {
        byte[] sheet = Sheet(
            "<row r=\"2\" hidden=\"1\"><c r=\"A2\"><v>1</v></c></row>"
            + "<row r=\"3\" hidden=\"0\"><c r=\"A3\"><v>2</v></c></row>"
            + "<row r=\"4\" s=\"7\" customFormat=\"1\" hidden=\"true\"/>"
            + "<row r=\"5\" s=\"3\"><c r=\"A5\" s=\"9\"><v>3</v></c></row>"
            + "<row hidden=\"1\"><c r=\"B6\"><v>4</v></c></row>"
            + "<row r=\"8\" s=\"0\" customFormat=\"1\"/>",
            "<cols><col min=\"2\" max=\"3\" width=\"9\" customWidth=\"1\" hidden=\"1\" style=\"4\"/><col min=\"5\" max=\"5\" style=\"2\"/><col min=\"7\" max=\"7\" hidden=\"true\"/><col min=\"9\" max=\"9\" style=\"0\"/></cols>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet);

        bool[] expectedRows = [false, true, false, true, false, true, false, false];
        for (int row = 0; row < expectedRows.Length; row++)
        {
            Assert.AreEqual(expectedRows[row], worksheet.IsRowHidden(row), "row " + row);
        }

        bool[] expectedColumns = [false, true, true, false, false, false, true, false];
        for (int column = 0; column < expectedColumns.Length; column++)
        {
            Assert.AreEqual(expectedColumns[column], worksheet.IsColumnHidden(column), "column " + column);
        }

        Assert.IsTrue(worksheet[1, 0].IsHidden);
        Assert.IsFalse(worksheet[2, 0].IsHidden);
        Assert.IsTrue(worksheet[2, 1].IsHidden);
        Assert.IsTrue(worksheet[5, 1].IsHidden);

        ColumnStyleSpan[] expectedStyles = [new(1, 2, 4), new(4, 4, 2)];
        CollectionAssert.AreEqual(expectedStyles, worksheet.ColumnStyles.ToArray());
        var rowStyles = worksheet.RowStyles.ToDictionary(static pair => pair.Key, static pair => pair.Value);
        Assert.HasCount(2, rowStyles);
        Assert.AreEqual(7, rowStyles[3]);
        Assert.AreEqual(0, rowStyles[7]);
        Assert.AreEqual(9, RecordAt(worksheet, 4, 0).StyleIndex);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void ColumnsWithInvalidSpans_AreLeftOutWithPs1602()
    {
        byte[] sheet = Sheet(
            string.Empty,
            "<cols><col min=\"0\" max=\"2\" hidden=\"1\"/><col min=\"4\" max=\"3\" hidden=\"1\"/><col min=\"1\" max=\"16385\" hidden=\"1\"/><col min=\"x\" max=\"2\" hidden=\"1\"/><col min=\"16384\" max=\"16384\" hidden=\"1\"/></cols>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet);

        Assert.IsTrue(worksheet.IsColumnHidden(16_383));
        Assert.IsFalse(worksheet.IsColumnHidden(0));
        Assert.IsFalse(worksheet.IsColumnHidden(3));
        Assert.AreEqual(2, harness.Codes.Length, "One report per attribute: min and max.");
        Assert.IsTrue(harness.Codes.All(static code => code == "PS1602"));
    }

    [TestMethod]
    public void CellStyles_AreKeptAndStyledBlankCellsTakeRoom()
    {
        byte[] sheet = Sheet("<row r=\"1\"><c r=\"A1\" s=\"3\"><v>1</v></c><c r=\"B1\" s=\"5\"/><c r=\"C1\"/><c r=\"D1\" s=\"0\"/><c r=\"E1\" s=\"x\"><v>2</v></c></row>");
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet);

        Assert.AreEqual(3, RecordAt(worksheet, 0, 0).StyleIndex);
        CellRecord blank = RecordAt(worksheet, 0, 1);
        Assert.AreEqual(5, blank.StyleIndex);
        Assert.AreEqual(CellValueKind.Empty, blank.Value.Kind);
        AssertNotStored(worksheet, 0, 2);
        AssertNotStored(worksheet, 0, 3);
        Assert.AreEqual(0, RecordAt(worksheet, 0, 4).StyleIndex);
        Assert.AreEqual(3, worksheet.Store.Count);
        AssertCodes(harness, "PS1602");
    }

    // ------------------------------------------------------------------ MaxCells

    // One row per cell: A1, A2 and so on, each holding its number.
    private static string Rows(int count)
    {
        return string.Concat(Enumerable.Range(1, count).Select(static i => "<row r=\"" + i + "\"><c r=\"A" + i + "\"><v>" + i + "</v></c></row>"));
    }

    [TestMethod]
    public void MaxCells_ExceededByAWorksheet_ThrowsOnFirstAccessAndKeepsThrowing()
    {
        // The end-to-end counterpart of too-many-cells.xlsx of T16.19.03, which could only test the budget.
        byte[] sheet = Sheet(Rows(6));
        ChartWorkbookOptions options = ChartWorkbookOptions.Default with { MaxCells = 5 };
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(Workbook(sheet), options).Workbook!;
        Worksheet worksheet = workbook.Worksheets[0];
        Assert.IsTrue(worksheet.IsPending, "Opening the workbook enforces nothing: the cells are not parsed yet.");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => worksheet[0, 0].Value);

        Assert.AreEqual("ChartWorkbookOptions.MaxCells", exception.LimitId.Name);
        Assert.AreEqual(5L, exception.ConfiguredValue);
        Assert.AreEqual(6L, exception.ObservedValue);
        Assert.Contains("PS0511", harness.Codes);
        Assert.AreEqual(5, workbook.Source!.CellBudget!.Count, "The sixth cell is charged and refused, and not stored.");
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => worksheet.UsedRange);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => worksheet.IsRowHidden(0));
    }

    [TestMethod]
    public void MaxCells_CountsCellsOfAllWorksheetsOfTheWorkbook()
    {
        byte[] first = Sheet("<row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"><v>2</v></c><c r=\"C1\"><v>3</v></c></row>");
        byte[] second = Sheet("<row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"><v>2</v></c><c r=\"C1\"><v>3</v></c></row>");
        byte[] package = WorkbookTestPackages.Package(sheets: [new TestSheet("One"), new TestSheet("Two")], worksheetParts: [first, second]);
        ChartWorkbookOptions options = ChartWorkbookOptions.Default with { MaxCells = 5 };
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(package, options).Workbook!;

        Assert.AreEqual(3, workbook.Worksheets[0].Store.Count);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => workbook.Worksheets[1].Store.Count);
        Assert.AreEqual(3, workbook.Worksheets[0].Store.Count, "The worksheet that fitted stays usable.");
    }

    [TestMethod]
    public void MaxCells_ReachedExactly_IsAllowedAndBlankCellsAreNotCharged()
    {
        byte[] sheet = Sheet("<row r=\"1\"><c r=\"Z1\"/><c r=\"Z2\"/></row>" + Rows(5) + "<row r=\"9\"><c r=\"Z9\"/></row>");
        ChartWorkbookOptions options = ChartWorkbookOptions.Default with { MaxCells = 5 };
        using var harness = new Harness();
        Worksheet worksheet = Load(harness, sheet, options: options);

        Assert.AreEqual(5, worksheet.Store.Count);
        Assert.IsEmpty(harness.Codes);
    }

    // ------------------------------------------------------------------ unit tests of the position parsers

    [TestMethod]
    [DataRow("A1", 0, 0)]
    [DataRow("a1", 0, 0)]
    [DataRow("B2", 1, 1)]
    [DataRow("AB12", 11, 27)]
    [DataRow("Z1", 0, 25)]
    [DataRow("AA1", 0, 26)]
    [DataRow("XFD1048576", 1_048_575, 16_383)]
    public void TryParseCell_AcceptsA1AddressesInsideTheGrid(string text, int row, int column)
    {
        Assert.IsTrue(WorksheetReader.TryParseCell(text, out int actualRow, out int actualColumn));
        Assert.AreEqual(row, actualRow);
        Assert.AreEqual(column, actualColumn);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("A")]
    [DataRow("1")]
    [DataRow("A0")]
    [DataRow("XFE1")]
    [DataRow("A1048577")]
    [DataRow("A1B")]
    [DataRow("$A$1")]
    [DataRow("A-1")]
    [DataRow("A 1")]
    [DataRow("1A")]
    [DataRow("AAAAAAAAAAAA1")]
    [DataRow("A99999999999999999999")]
    public void TryParseCell_RejectsEverythingElse(string text)
    {
        Assert.IsFalse(WorksheetReader.TryParseCell(text, out _, out _));
    }

    [TestMethod]
    [DataRow("A1", 0, 0, 0, 0)]
    [DataRow("A1:B2", 0, 0, 1, 1)]
    [DataRow("B2:A1", 0, 0, 1, 1)]
    [DataRow("C3:A5", 2, 0, 4, 2)]
    public void TryParseRange_PutsTheCornersInOrder(string text, int firstRow, int firstColumn, int lastRow, int lastColumn)
    {
        Assert.IsTrue(WorksheetReader.TryParseRange(text, out GridRange range));
        Assert.AreEqual(new GridRange(firstRow, firstColumn, lastRow, lastColumn), range);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("A1:")]
    [DataRow(":B2")]
    [DataRow("A1:B2:C3")]
    [DataRow("Sheet1!A1")]
    [DataRow("A:A")]
    public void TryParseRange_RejectsWhatIsNotACellOrTwoCells(string text)
    {
        Assert.IsFalse(WorksheetReader.TryParseRange(text, out _));
    }
}
