// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The expected entry lists are one-off literals of single tests.
#pragma warning disable CA1861

using System.Globalization;
using System.IO.Compression;
using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Package;

/// <summary>
/// Tests of the writer of new workbooks (T16.19.07, spec 16 FR-CHM-279, FR-CHM-282, SR-CHM-121, SR-CHM-122 and SR-CHM-126): golden XML for each part
/// of the template of section 5.13.11, the order of the package entries and the relationship IDs, the style indexes and number-format IDs, shared
/// strings, number text, determinism across repeated writes and host cultures, and the read-back through the workbook readers. Every expected text
/// is written out by hand from the standard and the spec, not produced by the code under test; the package is taken apart with the framework's
/// ZIP reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-279")]
[Requirement("FR-CHM-282")]
[Requirement("SR-CHM-121")]
[Requirement("SR-CHM-122")]
[Requirement("SR-CHM-126")]
public sealed class NewWorkbookWriterTests
{
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Rels = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string RelsPackage = "http://schemas.openxmlformats.org/package/2006/relationships";

    private sealed class Harness : IDisposable
    {
        private readonly CancellationToken _cancellation;

        public Harness(CancellationToken cancellation = default)
        {
            _cancellation = cancellation;
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        // A save takes the whole progress of its operation, so each write has an operation of its own.
        public byte[] Write(ChartWorkbook workbook, PackageWriteOptions? options = null)
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: _cancellation);
            return WorkbookPackageWriter.WriteNew(workbook, scope, options);
        }

        public ChartWorkbook ReadBack(byte[] bytes)
        {
            WorkbookReadResult result = WorkbookPackageReader.Read(new MemoryStream(bytes), ChartWorkbookOptions.Default, Scope);
            Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
            return result.Workbook!;
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    /// <summary>The data of the default chart workbook of PowerPoint: a header row, three categories and two series, with a format on each series.</summary>
    private static ChartWorkbook TemplateWorkbook(DateSystem system = DateSystem.Excel1900)
    {
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default, system);
        Worksheet sheet = book.Worksheets[0];
        string[] headers = ["Category", "Series 1", "Series 2"];
        for (int column = 0; column < headers.Length; column++)
        {
            sheet[0, column].SetValue(headers[column]);
        }

        string[] categories = ["Cat 1", "Cat 2", "Cat 3"];
        double[][] values = [[4.3, 2.4], [2.5, 4.4], [3.5, 1.8]];
        for (int row = 0; row < 3; row++)
        {
            sheet[row + 1, 0].SetValue(categories[row]);
            sheet[row + 1, 1].SetValue(values[row][0]);
            sheet[row + 1, 1].SetNumberFormat("0.0");
            sheet[row + 1, 2].SetValue(values[row][1]);
            sheet[row + 1, 2].SetNumberFormat("0.00");
        }

        _ = NewWorkbookTemplate.AddDataTable(sheet, 0, 0, 3, 2);
        return book;
    }

    private static List<(string Name, byte[] Data, DateTime Time)> Entries(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        var entries = new List<(string, byte[], DateTime)>();
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            entries.Add((entry.FullName, copy.ToArray(), entry.LastWriteTime.DateTime));
        }

        return entries;
    }

    private static string[] EntryNames(byte[] package)
    {
        return [.. Entries(package).Select(static entry => entry.Name)];
    }

    private static string PartText(byte[] package, string name)
    {
        foreach ((string entryName, byte[] data, _) in Entries(package))
        {
            if (entryName == name)
            {
                return new UTF8Encoding(false).GetString(data);
            }
        }

        Assert.Fail("The package has no entry " + name + "; it has " + string.Join(", ", EntryNames(package)));
        return string.Empty;
    }

    private static void AssertPart(byte[] package, string name, string expectedBody)
    {
        Assert.AreEqual(Declaration + expectedBody, PartText(package, name), name);
    }

    private static string CultureDependentText(Func<string> action, string culture)
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo(culture);
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // ------------------------------------------------------------------ the parts of the template (section 5.13.11)

    [TestMethod]
    public void Write_Template_EntriesFollowTheOrderOfSrChm121WithFixedTimestamps()
    {
        using var harness = new Harness();

        byte[] package = harness.Write(TemplateWorkbook());

        List<(string Name, byte[] Data, DateTime Time)> entries = Entries(package);
        CollectionAssert.AreEqual(
            new[]
            {
                "[Content_Types].xml",
                "_rels/.rels",
                "xl/workbook.xml",
                "xl/_rels/workbook.xml.rels",
                "xl/worksheets/sheet1.xml",
                "xl/worksheets/_rels/sheet1.xml.rels",
                "xl/tables/table1.xml",
                "xl/styles.xml",
                "xl/sharedStrings.xml",
            },
            entries.Select(static entry => entry.Name).ToArray());
        foreach ((string name, _, DateTime time) in entries)
        {
            Assert.AreEqual(new DateTime(1980, 1, 1, 0, 0, 0), time, name);
        }
    }

    [TestMethod]
    public void Write_Template_ContentTypesHaveDefaultsForRelsAndXmlAndOneOverridePerPart()
    {
        using var harness = new Harness();

        byte[] package = harness.Write(TemplateWorkbook());

        AssertPart(
            package,
            "[Content_Types].xml",
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
            + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\" />"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\" />"
            + "<Override PartName=\"/xl/sharedStrings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml\" />"
            + "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\" />"
            + "<Override PartName=\"/xl/tables/table1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml\" />"
            + "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\" />"
            + "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\" />"
            + "</Types>");
    }

    [TestMethod]
    public void Write_Template_PackageRelationshipsHoldTheOfficeDocumentAsRId1()
    {
        using var harness = new Harness();

        byte[] package = harness.Write(TemplateWorkbook());

        AssertPart(
            package,
            "_rels/.rels",
            "<Relationships xmlns=\"" + RelsPackage + "\">"
            + "<Relationship Id=\"rId1\" Type=\"" + Rels + "/officeDocument\" Target=\"xl/workbook.xml\" />"
            + "</Relationships>");
    }

    [TestMethod]
    public void Write_Template_WorkbookPartHasOneSheetAndNoCalcPrOrDefinedNames()
    {
        using var harness = new Harness();

        byte[] package = harness.Write(TemplateWorkbook());

        AssertPart(
            package,
            "xl/workbook.xml",
            "<workbook xmlns=\"" + Main + "\" xmlns:r=\"" + Rels + "\">"
            + "<workbookPr />"
            + "<bookViews><workbookView /></bookViews>"
            + "<sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\" /></sheets>"
            + "</workbook>");
        AssertPart(
            package,
            "xl/_rels/workbook.xml.rels",
            "<Relationships xmlns=\"" + RelsPackage + "\">"
            + "<Relationship Id=\"rId1\" Type=\"" + Rels + "/worksheet\" Target=\"worksheets/sheet1.xml\" />"
            + "<Relationship Id=\"rId2\" Type=\"" + Rels + "/styles\" Target=\"styles.xml\" />"
            + "<Relationship Id=\"rId3\" Type=\"" + Rels + "/sharedStrings\" Target=\"sharedStrings.xml\" />"
            + "</Relationships>");
    }

    [TestMethod]
    public void Write_Template_WorksheetPartHasDimensionViewFormatDataAndTableParts()
    {
        using var harness = new Harness();

        byte[] package = harness.Write(TemplateWorkbook());

        AssertPart(
            package,
            "xl/worksheets/sheet1.xml",
            "<worksheet xmlns=\"" + Main + "\" xmlns:r=\"" + Rels + "\">"
            + "<dimension ref=\"A1:C4\" />"
            + "<sheetViews><sheetView workbookViewId=\"0\" /></sheetViews>"
            + "<sheetFormatPr defaultRowHeight=\"15\" />"
            + "<sheetData>"
            + "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c><c r=\"C1\" t=\"s\"><v>2</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\" t=\"s\"><v>3</v></c><c r=\"B2\" s=\"1\"><v>4.3</v></c><c r=\"C2\" s=\"2\"><v>2.4</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\" t=\"s\"><v>4</v></c><c r=\"B3\" s=\"1\"><v>2.5</v></c><c r=\"C3\" s=\"2\"><v>4.4</v></c></row>"
            + "<row r=\"4\"><c r=\"A4\" t=\"s\"><v>5</v></c><c r=\"B4\" s=\"1\"><v>3.5</v></c><c r=\"C4\" s=\"2\"><v>1.8</v></c></row>"
            + "</sheetData>"
            + "<tableParts count=\"1\"><tablePart r:id=\"rId1\" /></tableParts>"
            + "</worksheet>");
        AssertPart(
            package,
            "xl/worksheets/_rels/sheet1.xml.rels",
            "<Relationships xmlns=\"" + RelsPackage + "\">"
            + "<Relationship Id=\"rId1\" Type=\"" + Rels + "/table\" Target=\"../tables/table1.xml\" />"
            + "</Relationships>");
    }

    [TestMethod]
    public void Write_Template_TablePartCoversTheDataRangeWithAnAutoFilterAndNoStyleInfo()
    {
        using var harness = new Harness();

        byte[] package = harness.Write(TemplateWorkbook());

        AssertPart(
            package,
            "xl/tables/table1.xml",
            "<table xmlns=\"" + Main + "\" id=\"1\" name=\"Table1\" displayName=\"Table1\" ref=\"A1:C4\" headerRowCount=\"1\">"
            + "<autoFilter ref=\"A1:C4\" />"
            + "<tableColumns count=\"3\"><tableColumn id=\"1\" name=\"Category\" /><tableColumn id=\"2\" name=\"Series 1\" /><tableColumn id=\"3\" name=\"Series 2\" /></tableColumns>"
            + "</table>");
    }

    [TestMethod]
    public void Write_Template_StylesPartHoldsTheMinimalSheetAndOneXfPerFormatInFirstUseOrder()
    {
        using var harness = new Harness();

        byte[] package = harness.Write(TemplateWorkbook());

        // "0.0" is met first (B2) and is custom, so it is ID 164 and xf 1; "0.00" (C2) is built-in ID 2 and xf 2.
        AssertPart(
            package,
            "xl/styles.xml",
            "<styleSheet xmlns=\"" + Main + "\">"
            + "<numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"0.0\" /></numFmts>"
            + "<fonts count=\"1\"><font><sz val=\"11\" /><name val=\"Calibri\" /><family val=\"2\" /></font></fonts>"
            + "<fills count=\"2\"><fill><patternFill patternType=\"none\" /></fill><fill><patternFill patternType=\"gray125\" /></fill></fills>"
            + "<borders count=\"1\"><border><left /><right /><top /><bottom /><diagonal /></border></borders>"
            + "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" /></cellStyleXfs>"
            + "<cellXfs count=\"3\">"
            + "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" />"
            + "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" />"
            + "<xf numFmtId=\"2\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" />"
            + "</cellXfs>"
            + "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\" /></cellStyles>"
            + "</styleSheet>");
    }

    [TestMethod]
    public void Write_Template_SharedStringsAreInOrderOfFirstUse()
    {
        using var harness = new Harness();

        byte[] package = harness.Write(TemplateWorkbook());

        AssertPart(
            package,
            "xl/sharedStrings.xml",
            "<sst xmlns=\"" + Main + "\" count=\"6\" uniqueCount=\"6\">"
            + "<si><t>Category</t></si><si><t>Series 1</t></si><si><t>Series 2</t></si><si><t>Cat 1</t></si><si><t>Cat 2</t></si><si><t>Cat 3</t></si>"
            + "</sst>");
    }

    [TestMethod]
    public void Write_Template_HasNoThemeDocumentPropertiesCalcChainOrMetadata()
    {
        using var harness = new Harness();

        string[] names = EntryNames(harness.Write(TemplateWorkbook()));

        Assert.IsFalse(names.Any(static name => name.Contains("theme", StringComparison.Ordinal) || name.Contains("docProps", StringComparison.Ordinal)
            || name.Contains("calcChain", StringComparison.Ordinal) || name.Contains("metadata", StringComparison.Ordinal)));
    }

    // ------------------------------------------------------------------ workbook part, several worksheets, names

    [TestMethod]
    public void Write_1904System_WritesDate1904AndNothingElseInWorkbookPr()
    {
        using var harness = new Harness();

        byte[] package = harness.Write(TemplateWorkbook(DateSystem.Excel1904));

        StringAssert.Contains(PartText(package, "xl/workbook.xml"), "<workbookPr date1904=\"1\" />");
        Assert.AreEqual(DateSystem.Excel1904, harness.ReadBack(package).DateSystem);
    }

    [TestMethod]
    public void Write_1900System_OmitsDate1904()
    {
        using var harness = new Harness();

        string workbook = PartText(harness.Write(TemplateWorkbook()), "xl/workbook.xml");

        Assert.IsFalse(workbook.Contains("date1904", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Write_TwoWorksheetsWithTables_NumbersPartsRelationshipsAndTableIdsOverTheWorkbook()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        Worksheet first = book.Worksheets[0];
        Worksheet second = book.AddWorksheet("Data 2");
        first[0, 0].SetValue("A");
        first[1, 0].SetValue(1);
        second[0, 0].SetValue("B");
        second[1, 0].SetValue(2);
        second[0, 2].SetValue("C");
        second[1, 2].SetValue(3);
        _ = NewWorkbookTemplate.AddDataTable(first, 0, 0, 1, 0);
        _ = NewWorkbookTemplate.AddDataTable(second, 0, 0, 1, 0);
        _ = NewWorkbookTemplate.AddDataTable(second, 0, 2, 1, 2);

        byte[] package = harness.Write(book);

        CollectionAssert.AreEqual(
            new[]
            {
                "[Content_Types].xml",
                "_rels/.rels",
                "xl/workbook.xml",
                "xl/_rels/workbook.xml.rels",
                "xl/worksheets/sheet1.xml",
                "xl/worksheets/_rels/sheet1.xml.rels",
                "xl/worksheets/sheet2.xml",
                "xl/worksheets/_rels/sheet2.xml.rels",
                "xl/tables/table1.xml",
                "xl/tables/table2.xml",
                "xl/tables/table3.xml",
                "xl/styles.xml",
                "xl/sharedStrings.xml",
            },
            EntryNames(package));
        StringAssert.Contains(PartText(package, "xl/workbook.xml"), "<sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\" /><sheet name=\"Data 2\" sheetId=\"2\" r:id=\"rId2\" /></sheets>");
        AssertPart(
            package,
            "xl/_rels/workbook.xml.rels",
            "<Relationships xmlns=\"" + RelsPackage + "\">"
            + "<Relationship Id=\"rId1\" Type=\"" + Rels + "/worksheet\" Target=\"worksheets/sheet1.xml\" />"
            + "<Relationship Id=\"rId2\" Type=\"" + Rels + "/worksheet\" Target=\"worksheets/sheet2.xml\" />"
            + "<Relationship Id=\"rId3\" Type=\"" + Rels + "/styles\" Target=\"styles.xml\" />"
            + "<Relationship Id=\"rId4\" Type=\"" + Rels + "/sharedStrings\" Target=\"sharedStrings.xml\" />"
            + "</Relationships>");
        AssertPart(
            package,
            "xl/worksheets/_rels/sheet2.xml.rels",
            "<Relationships xmlns=\"" + RelsPackage + "\">"
            + "<Relationship Id=\"rId1\" Type=\"" + Rels + "/table\" Target=\"../tables/table2.xml\" />"
            + "<Relationship Id=\"rId2\" Type=\"" + Rels + "/table\" Target=\"../tables/table3.xml\" />"
            + "</Relationships>");
        StringAssert.Contains(PartText(package, "xl/worksheets/sheet2.xml"), "<tableParts count=\"2\"><tablePart r:id=\"rId1\" /><tablePart r:id=\"rId2\" /></tableParts>");
        StringAssert.Contains(PartText(package, "xl/tables/table3.xml"), "id=\"3\" name=\"Table3\" displayName=\"Table3\" ref=\"C1:C2\"");
    }

    [TestMethod]
    public void Write_DefinedNames_KeepCreationOrderWithScopeAndHiddenFlags()
    {
        using var harness = new Harness();
        ChartWorkbook book = TemplateWorkbook();
        _ = book.AddWorksheet("Other");
        _ = book.AddDefinedName("Zeta", "Sheet1!$B$2:$B$4");
        _ = book.AddDefinedName("Alpha", "Other!$A$1", localSheetIndex: 1);
        _ = book.AddDefinedName("_xlnm._FilterDatabase", "Sheet1!$A$1:$C$4", localSheetIndex: 0);
        book.AppendDefinedName(new DefinedName("Secret", "1+1", null, Hidden: true));

        byte[] package = harness.Write(book);

        StringAssert.Contains(
            PartText(package, "xl/workbook.xml"),
            "</sheets><definedNames>"
            + "<definedName name=\"Zeta\">Sheet1!$B$2:$B$4</definedName>"
            + "<definedName name=\"Alpha\" localSheetId=\"1\">Other!$A$1</definedName>"
            + "<definedName name=\"_xlnm._FilterDatabase\" localSheetId=\"0\">Sheet1!$A$1:$C$4</definedName>"
            + "<definedName name=\"Secret\" hidden=\"1\">1+1</definedName>"
            + "</definedNames></workbook>");
    }

    // ------------------------------------------------------------------ styles (SR-CHM-126)

    [TestMethod]
    public void Write_NumberFormats_BuiltInIdsForCultureIndependentCodesAndCustomIdsFrom164InFirstUseOrder()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        Worksheet sheet = book.Worksheets[0];

        // Row-major first use: yyyy-mm-dd (custom 164), 0 (ID 1), #,##0.00 (ID 4), [Red]0 (custom 165), @ (ID 49), 0% (ID 9), then repeats.
        string[] codes = ["yyyy-mm-dd", "0", "#,##0.00", "[Red]0", "@", "0%", "0", "yyyy-mm-dd"];
        for (int i = 0; i < codes.Length; i++)
        {
            sheet[0, i].SetValue(i);
            sheet[0, i].SetNumberFormat(codes[i]);
        }

        byte[] package = harness.Write(book);

        string styles = PartText(package, "xl/styles.xml");
        StringAssert.Contains(styles, "<numFmts count=\"2\"><numFmt numFmtId=\"164\" formatCode=\"yyyy-mm-dd\" /><numFmt numFmtId=\"165\" formatCode=\"[Red]0\" /></numFmts>");
        StringAssert.Contains(
            styles,
            "<cellXfs count=\"7\">"
            + "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" />"
            + "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" />"
            + "<xf numFmtId=\"1\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" />"
            + "<xf numFmtId=\"4\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" />"
            + "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" />"
            + "<xf numFmtId=\"49\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" />"
            + "<xf numFmtId=\"9\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" />"
            + "</cellXfs>");

        // The cells name the xf of their code; a repeated code uses the same one.
        string worksheet = PartText(package, "xl/worksheets/sheet1.xml");
        StringAssert.Contains(
            worksheet,
            "<row r=\"1\">"
            + "<c r=\"A1\" s=\"1\"><v>0</v></c><c r=\"B1\" s=\"2\"><v>1</v></c><c r=\"C1\" s=\"3\"><v>2</v></c><c r=\"D1\" s=\"4\"><v>3</v></c>"
            + "<c r=\"E1\" s=\"5\"><v>4</v></c><c r=\"F1\" s=\"6\"><v>5</v></c><c r=\"G1\" s=\"2\"><v>6</v></c><c r=\"H1\" s=\"1\"><v>7</v></c></row>");
    }

    [TestMethod]
    [DataRow("0", 1)]
    [DataRow("0.00", 2)]
    [DataRow("#,##0", 3)]
    [DataRow("#,##0.00", 4)]
    [DataRow("0%", 9)]
    [DataRow("0.00%", 10)]
    [DataRow("0.00E+00", 11)]
    [DataRow("# ?/?", 12)]
    [DataRow("# ??/??", 13)]
    [DataRow("mm:ss", 45)]
    [DataRow("[h]:mm:ss", 46)]
    [DataRow("##0.0E+0", 48)]
    [DataRow("@", 49)]
    public void Write_CultureIndependentCode_UsesItsBuiltInIdWithoutANumFmt(string code, int id)
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        book.Worksheets[0][0, 0].SetValue(1);
        book.Worksheets[0][0, 0].SetNumberFormat(code);

        string styles = PartText(harness.Write(book), "xl/styles.xml");

        Assert.IsFalse(styles.Contains("<numFmts", StringComparison.Ordinal));
        StringAssert.Contains(styles, "<xf numFmtId=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" />");
    }

    [TestMethod]
    [DataRow("d-mmm-yy")]
    [DataRow("h:mm")]
    [DataRow("#,##0_);(#,##0)")]
    [DataRow("mm:ss.0")]
    public void Write_CodeOutsideTheCultureIndependentSet_IsACustomFormat(string code)
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        book.Worksheets[0][0, 0].SetValue(1);
        book.Worksheets[0][0, 0].SetNumberFormat(code);

        string styles = PartText(harness.Write(book), "xl/styles.xml");

        StringAssert.Contains(styles, "<numFmt numFmtId=\"164\" formatCode=\"" + code + "\" />");
    }

    [TestMethod]
    public void Write_DateEnteredOnAGeneralCell_WritesTheCultureCodeAsACustomFormat()
    {
        // FR-CHM-276 gives the cell the built-in format 14 with the code of the workbook culture, m/d/yyyy for the invariant one. SR-CHM-126 gives
        // only culture-independent codes their built-in ID, so the file carries the code as custom format 164 and does not depend on the culture.
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        book.Worksheets[0][0, 0].SetValue(new DateTime(2024, 3, 5));

        byte[] package = harness.Write(book);

        StringAssert.Contains(PartText(package, "xl/styles.xml"), "<numFmt numFmtId=\"164\" formatCode=\"m/d/yyyy\" />");
        StringAssert.Contains(PartText(package, "xl/worksheets/sheet1.xml"), "<c r=\"A1\" s=\"1\"><v>45356</v></c>");
    }

    [TestMethod]
    public void Write_GeneralFormatAndFormatOnlyCells_UseXfZeroAndWriteTheStyleOnlyWhenItIsNotZero()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        Worksheet sheet = book.Worksheets[0];
        sheet[0, 0].SetValue(1);
        sheet[0, 0].SetNumberFormat("General");
        sheet[1, 1].SetNumberFormat("0.00");

        byte[] package = harness.Write(book);

        StringAssert.Contains(PartText(package, "xl/worksheets/sheet1.xml"), "<sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c></row><row r=\"2\"><c r=\"B2\" s=\"1\" /></row></sheetData>");
        StringAssert.Contains(PartText(package, "xl/worksheets/sheet1.xml"), "<dimension ref=\"A1:B2\" />");
    }

    // ------------------------------------------------------------------ cells and values (SR-CHM-123 to SR-CHM-125)

    [TestMethod]
    public void Write_Numbers_AreTheShortestInvariantTextAndNegativeZeroIsZero()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        Worksheet sheet = book.Worksheets[0];
        (double Value, string Text)[] cases =
        [
            (0.1, "0.1"),
            (1d / 3d, "0.3333333333333333"),
            (123456789012d, "123456789012"),
            (-2.5, "-2.5"),
            (0.0000001, "0.0000001"),
            (1.5e-8, "1.5E-8"),
            (1e21, "1E21"),
            (double.MaxValue, "1.7976931348623157E308"),
            (double.Epsilon, "5E-324"),
            (0d, "0"),
        ];
        for (int i = 0; i < cases.Length; i++)
        {
            sheet[i, 0].SetValue(cases[i].Value);
        }

        // Negative zero: the editing API stores zero, so it is written into the model directly.
        sheet.Store.SetValue(cases.Length, 0, CellValue.FromNumber(-0d));

        string xml = PartText(harness.Write(book), "xl/worksheets/sheet1.xml");

        for (int i = 0; i < cases.Length; i++)
        {
            StringAssert.Contains(xml, "<c r=\"A" + (i + 1).ToString(CultureInfo.InvariantCulture) + "\"><v>" + cases[i].Text + "</v></c>");
        }

        StringAssert.Contains(xml, "<c r=\"A11\"><v>0</v></c>");
    }

    [TestMethod]
    public void Write_Numbers_AreIdenticalUnderTwoHostCultures()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        book.Worksheets[0][0, 0].SetValue(1234567.891);
        book.Worksheets[0][1, 0].SetValue(-0.000123);

        string german = CultureDependentText(() => PartText(harness.Write(book), "xl/worksheets/sheet1.xml"), "de-DE");
        string turkish = CultureDependentText(() => PartText(harness.Write(book), "xl/worksheets/sheet1.xml"), "tr-TR");

        Assert.AreEqual(german, turkish);
        StringAssert.Contains(german, "<row r=\"1\"><c r=\"A1\"><v>1234567.891</v></c></row><row r=\"2\"><c r=\"A2\"><v>-0.000123</v></c></row>");
    }

    [TestMethod]
    public void Write_Booleans_ErrorsAndText_UseTheirTypesAndSharedStringsAreNumberedByFirstUse()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        Worksheet sheet = book.Worksheets[0];

        // Set out of order on purpose: the numbering follows rows, then columns, not the order of the calls.
        sheet[1, 0].SetValue("second");
        sheet[0, 2].SetValue("third");
        sheet[0, 1].SetValue(true);
        sheet[0, 0].SetValue("first");
        sheet[1, 1].SetValue("second");
        sheet[2, 0].SetValue(false);
        sheet.Store.SetValue(2, 1, CellValue.FromError(CellError.Div0));
        sheet.Store.SetValue(2, 2, new CellValue(CellValueKind.Error, 0d, "#CUSTOM!", false, CellError.Value));
        sheet.Store.SetValue(3, 0, CellValue.FromError(CellError.NA));

        byte[] package = harness.Write(book);

        StringAssert.Contains(
            PartText(package, "xl/worksheets/sheet1.xml"),
            "<sheetData>"
            + "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"b\"><v>1</v></c><c r=\"C1\" t=\"s\"><v>1</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\" t=\"s\"><v>2</v></c><c r=\"B2\" t=\"s\"><v>2</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\" t=\"b\"><v>0</v></c><c r=\"B3\" t=\"e\"><v>#DIV/0!</v></c><c r=\"C3\" t=\"e\"><v>#CUSTOM!</v></c></row>"
            + "<row r=\"4\"><c r=\"A4\" t=\"e\"><v>#N/A</v></c></row>"
            + "</sheetData>");
        AssertPart(
            package,
            "xl/sharedStrings.xml",
            "<sst xmlns=\"" + Main + "\" count=\"4\" uniqueCount=\"3\"><si><t>first</t></si><si><t>third</t></si><si><t>second</t></si></sst>");
    }

    [TestMethod]
    public void Write_SharedStrings_PreserveSpaceAndEscapeWhatXmlOrTheEscapeSyntaxWouldLose()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        Worksheet sheet = book.Worksheets[0];
        string[] texts = [" lead", "trail ", "line1\nline2", "tab\there", "ctl\u0001x", "_x0041_", "a_x", "R&D <b> \"q\"", string.Empty, "emoji \U0001F600"];
        for (int i = 0; i < texts.Length; i++)
        {
            sheet[i, 0].SetValue(texts[i]);
        }

        byte[] package = harness.Write(book);

        AssertPart(
            package,
            "xl/sharedStrings.xml",
            "<sst xmlns=\"" + Main + "\" count=\"10\" uniqueCount=\"10\">"
            + "<si><t xml:space=\"preserve\"> lead</t></si>"
            + "<si><t xml:space=\"preserve\">trail </t></si>"
            + "<si><t xml:space=\"preserve\">line1\nline2</t></si>"
            + "<si><t>tab\there</t></si>"
            + "<si><t>ctl_x0001_x</t></si>"
            + "<si><t>_x005F_x0041_</t></si>"
            + "<si><t>a_x</t></si>"
            + "<si><t>R&amp;D &lt;b&gt; \"q\"</t></si>"
            + "<si><t></t></si>"
            + "<si><t>emoji \U0001F600</t></si>"
            + "</sst>");

        // The readers get the same texts back.
        ChartWorkbook back = harness.ReadBack(package);
        for (int i = 0; i < texts.Length; i++)
        {
            Assert.AreEqual(texts[i], back.Worksheets[0][i, 0].Value.Text, "row " + i.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Write_FormulaCells_WriteTextThenTheCachedValueByItsType()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        Worksheet sheet = book.Worksheets[0];
        CellStore store = sheet.Store;
        store.Put(0, 0, new CellRecord { Formula = "SUM(B1:B3)", Value = CellValue.FromNumber(6) });
        store.Put(1, 0, new CellRecord { Formula = "\"a\"&\"b\"", Value = CellValue.FromText("ab") });
        store.Put(2, 0, new CellRecord { Formula = "\"\"", Value = CellValue.FromText(string.Empty) });
        store.Put(3, 0, new CellRecord { Formula = "1>0", Value = CellValue.FromBoolean(true) });
        store.Put(4, 0, new CellRecord { Formula = "1/0", Value = CellValue.FromError(CellError.Div0) });
        store.Put(5, 0, new CellRecord { Formula = "NOW()" });
        store.Put(6, 0, new CellRecord { Formula = "B1+1", Value = CellValue.FromNumber(2), FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Normal, CalculateAlways = true } });
        store.Put(7, 0, new CellRecord { Formula = "\"x\"&CHAR(1)", Value = CellValue.FromText("x\u0001") });

        byte[] package = harness.Write(book);

        StringAssert.Contains(
            PartText(package, "xl/worksheets/sheet1.xml"),
            "<sheetData>"
            + "<row r=\"1\"><c r=\"A1\"><f>SUM(B1:B3)</f><v>6</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\" t=\"str\"><f>\"a\"&amp;\"b\"</f><v>ab</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\" t=\"str\"><f>\"\"</f><v></v></c></row>"
            + "<row r=\"4\"><c r=\"A4\" t=\"b\"><f>1&gt;0</f><v>1</v></c></row>"
            + "<row r=\"5\"><c r=\"A5\" t=\"e\"><f>1/0</f><v>#DIV/0!</v></c></row>"
            + "<row r=\"6\"><c r=\"A6\"><f>NOW()</f></c></row>"
            + "<row r=\"7\"><c r=\"A7\"><f ca=\"1\">B1+1</f><v>2</v></c></row>"
            + "<row r=\"8\"><c r=\"A8\" t=\"str\"><f>\"x\"&amp;CHAR(1)</f><v>x_x0001_</v></c></row>"
            + "</sheetData>");

        // A formula result is not a shared string.
        StringAssert.Contains(PartText(package, "xl/sharedStrings.xml"), "count=\"0\" uniqueCount=\"0\"");

        ChartWorkbook back = harness.ReadBack(package);
        Assert.AreEqual("SUM(B1:B3)", back.Worksheets[0][0, 0].Formula);
        Assert.AreEqual(6d, back.Worksheets[0][0, 0].Value.Number);
        Assert.AreEqual(string.Empty, back.Worksheets[0][2, 0].Value.Text);
        Assert.AreEqual(CellValueKind.Text, back.Worksheets[0][2, 0].Value.Kind);
        Assert.AreEqual("x\u0001", back.Worksheets[0][7, 0].Value.Text);
        Assert.IsTrue(back.Worksheets[0].Store.TryGet(5, 0, out CellRecord uncached) && uncached.Value.IsEmpty, "No cached value is read back.");
    }

    [TestMethod]
    public void Write_EmptyWorksheet_HasDimensionA1AndNoRowsOrTableParts()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);

        byte[] package = harness.Write(book);

        AssertPart(
            package,
            "xl/worksheets/sheet1.xml",
            "<worksheet xmlns=\"" + Main + "\"><dimension ref=\"A1\" /><sheetViews><sheetView workbookViewId=\"0\" /></sheetViews>"
            + "<sheetFormatPr defaultRowHeight=\"15\" /><sheetData /></worksheet>");
        CollectionAssert.AreEqual(
            new[]
            {
                "[Content_Types].xml",
                "_rels/.rels",
                "xl/workbook.xml",
                "xl/_rels/workbook.xml.rels",
                "xl/worksheets/sheet1.xml",
                "xl/styles.xml",
                "xl/sharedStrings.xml",
            },
            EntryNames(package));
        AssertPart(package, "xl/sharedStrings.xml", "<sst xmlns=\"" + Main + "\" count=\"0\" uniqueCount=\"0\" />");
    }

    [TestMethod]
    public void Write_SingleCell_DimensionIsThatAddress()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        book.Worksheets[0][2, 2].SetValue(5);

        string xml = PartText(harness.Write(book), "xl/worksheets/sheet1.xml");

        StringAssert.Contains(xml, "<dimension ref=\"C3\" />");
        StringAssert.Contains(xml, "<row r=\"3\"><c r=\"C3\"><v>5</v></c></row>");
    }

    [TestMethod]
    public void Write_CellsAtTheEdgeOfTheGrid_AreAddressedAndSparse()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        book.Worksheets[0][0, 0].SetValue(1);
        book.Worksheets[0][1_048_575, 16_383].SetValue(2);

        string xml = PartText(harness.Write(book), "xl/worksheets/sheet1.xml");

        StringAssert.Contains(xml, "<dimension ref=\"A1:XFD1048576\" />");
        StringAssert.Contains(xml, "<row r=\"1048576\"><c r=\"XFD1048576\"><v>2</v></c></row>");
    }

    // ------------------------------------------------------------------ determinism (FR-CHM-282)

    [TestMethod]
    public void Write_SameModelTwice_GivesIdenticalBytes()
    {
        using var harness = new Harness();
        ChartWorkbook book = TemplateWorkbook();

        byte[] first = harness.Write(book);
        byte[] second = harness.Write(book);

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Write_TwoEqualModelsBuiltInDifferentOrder_GiveIdenticalBytes()
    {
        using var harness = new Harness();
        ChartWorkbook forward = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        ChartWorkbook backward = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        (int Row, int Column, string Text)[] cells = [(0, 0, "a"), (0, 1, "b"), (1, 0, "c"), (2, 3, "d"), (2, 1, "a")];
        foreach ((int row, int column, string text) in cells)
        {
            forward.Worksheets[0][row, column].SetValue(text);
            forward.Worksheets[0][row, column].SetNumberFormat(column == 1 ? "0.0" : "0.00");
        }

        foreach ((int row, int column, string text) in cells.Reverse())
        {
            backward.Worksheets[0][row, column].SetValue(text);
            backward.Worksheets[0][row, column].SetNumberFormat(column == 1 ? "0.0" : "0.00");
        }

        CollectionAssert.AreEqual(harness.Write(forward), harness.Write(backward));
    }

    [TestMethod]
    public void Write_UnderTwoHostCultures_GivesTheSameBytesAsTheInvariantCulture()
    {
        using var harness = new Harness();
        ChartWorkbook book = TemplateWorkbook();
        book.Worksheets[0][4, 0].SetValue(1234567.5);
        book.Worksheets[0][4, 0].SetNumberFormat("#,##0.0");
        book.Worksheets[0][5, 0].SetValue(new DateTime(2024, 12, 31, 13, 30, 0));

        byte[] invariant = harness.Write(book);
        byte[] german = Convert.FromBase64String(CultureDependentText(() => Convert.ToBase64String(harness.Write(book)), "de-DE"));
        byte[] turkish = Convert.FromBase64String(CultureDependentText(() => Convert.ToBase64String(harness.Write(book)), "tr-TR"));

        CollectionAssert.AreEqual(invariant, german);
        CollectionAssert.AreEqual(invariant, turkish);
    }

    [TestMethod]
    public void Write_WithOptions_UsesTheTimestampAndCompressionOfThePackageWriter()
    {
        using var harness = new Harness();
        ChartWorkbook book = TemplateWorkbook();
        var options = new PackageWriteOptions { EntryTimestamp = new DateTime(2001, 2, 3, 4, 5, 6), CompressionLevel = 0 };

        byte[] stored = harness.Write(book, options);
        byte[] defaults = harness.Write(book);

        foreach ((string name, _, DateTime time) in Entries(stored))
        {
            Assert.AreEqual(new DateTime(2001, 2, 3, 4, 5, 6), time, name);
        }

        Assert.AreNotEqual(stored.Length, defaults.Length);
        CollectionAssert.AreEqual(harness.Write(book, options), stored);
    }

    // ------------------------------------------------------------------ read back through the readers of T16.19.03 to T16.19.05

    [TestMethod]
    public void Write_Template_ReadsBackThroughTheWorkbookReaders()
    {
        using var harness = new Harness();
        ChartWorkbook book = TemplateWorkbook();
        _ = book.AddDefinedName("Series1", "Sheet1!$B$2:$B$4");

        ChartWorkbook back = harness.ReadBack(harness.Write(book));

        Assert.AreEqual(1, back.Worksheets.Count);
        Worksheet sheet = back.Worksheets[0];
        Assert.AreEqual("Sheet1", sheet.Name);
        Assert.AreEqual("Category", sheet[0, 0].Value.Text);
        Assert.AreEqual("Cat 3", sheet[3, 0].Value.Text);
        Assert.AreEqual(4.3, sheet[1, 1].Value.Number);
        Assert.AreEqual(1.8, sheet[3, 2].Value.Number);
        Assert.AreEqual("0.0", sheet[1, 1].NumberFormatCode);
        Assert.IsNull(sheet[1, 1].BuiltInNumberFormatId);
        Assert.AreEqual("0.00", sheet[2, 2].NumberFormatCode);
        Assert.AreEqual(2, sheet[2, 2].BuiltInNumberFormatId);
        Assert.AreEqual("General", sheet[0, 0].NumberFormatCode);
        Assert.AreEqual(1, sheet.Tables.Count);
        SpreadsheetTable table = sheet.Tables[0];
        Assert.AreEqual("Table1", table.Name);
        Assert.AreEqual("Table1", table.DisplayName);
        Assert.AreEqual((0, 0, 3, 2), (table.Range.Start.Row, table.Range.Start.Column, table.Range.End.Row, table.Range.End.Column));
        Assert.AreEqual(1, table.HeaderRowCount);
        Assert.AreEqual(0, table.TotalsRowCount);
        CollectionAssert.AreEqual(new[] { "Category", "Series 1", "Series 2" }, table.Columns.ToArray());
        Assert.AreEqual(1, back.DefinedNames.Count);
        Assert.AreEqual("Series1", back.DefinedNames[0].Name);
        Assert.AreEqual("Sheet1!$B$2:$B$4", back.DefinedNames[0].Formula);
        Assert.AreEqual(DateSystem.Excel1900, back.DateSystem);
        Assert.AreEqual(WorkbookFormat.Xlsx, back.Source!.Format);
        Assert.AreEqual(0, harness.Sink.Diagnostics.Count, string.Join(", ", harness.Sink.Diagnostics.Select(static d => d.Code.Value)));
    }

    [TestMethod]
    public void Write_WorkbookReadFromAPackage_IsRefusedBecauseTheEditPathOwnsIt()
    {
        using var harness = new Harness();
        ChartWorkbook book = TemplateWorkbook();
        ChartWorkbook back = harness.ReadBack(harness.Write(book));

        // A read workbook keeps parts that the model does not hold (T16.19.08 writes it).
        Assert.ThrowsExactly<ArgumentException>(() => harness.Write(back));
    }

    // ------------------------------------------------------------------ the template model

    [TestMethod]
    public void Create_Template_HasOneWorksheetNamedSheet1WithoutSourceOrTables()
    {
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default, DateSystem.Excel1904);

        Assert.AreEqual(1, book.Worksheets.Count);
        Assert.AreEqual("Sheet1", book.Worksheets[0].Name);
        Assert.AreEqual(0, book.Worksheets[0].Tables.Count);
        Assert.IsNull(book.Source);
        Assert.AreEqual(DateSystem.Excel1904, book.DateSystem);
    }

    [TestMethod]
    public void AddDataTable_EmptyAndRepeatedHeaders_GetExcelColumnNamesAndTheHeaderCellsFollow()
    {
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        Worksheet sheet = book.Worksheets[0];
        sheet[0, 1].SetValue("Name");
        sheet[0, 2].SetValue("name");
        sheet[0, 3].SetValue("Name");
        sheet[0, 4].SetValue("Name2");
        sheet[0, 5].SetValue(2020);
        sheet[0, 6].SetValue(true);
        sheet[1, 0].SetValue(1);

        SpreadsheetTable table = NewWorkbookTemplate.AddDataTable(sheet, 0, 0, 1, 6);

        // A1 is empty: Column1. B1 is Name. C1 repeats it without regard to case: name2. D1 repeats it too, and 2 is taken by C1: Name3. E1 is
        // Name2, which C1 has taken: Name22. A number and a Boolean become text.
        CollectionAssert.AreEqual(new[] { "Column1", "Name", "name2", "Name3", "Name22", "2020", "TRUE" }, table.Columns.ToArray());
        Assert.AreEqual("Column1", sheet[0, 0].Value.Text);
        Assert.AreEqual("name2", sheet[0, 2].Value.Text);
        Assert.AreEqual("Name3", sheet[0, 3].Value.Text);
        Assert.AreEqual("Name22", sheet[0, 4].Value.Text);
        Assert.AreEqual("2020", sheet[0, 5].Value.Text);
        Assert.AreEqual(CellValueKind.Text, sheet[0, 6].Value.Kind);
    }

    [TestMethod]
    public void AddDataTable_SecondTable_TakesTheNextFreeNameAndTheRangeIsQualifiedByTheSheet()
    {
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        Worksheet sheet = book.Worksheets[0];
        sheet[0, 0].SetValue("a");
        sheet[1, 0].SetValue(1);
        sheet[0, 3].SetValue("b");
        sheet[1, 3].SetValue(2);

        SpreadsheetTable first = NewWorkbookTemplate.AddDataTable(sheet, 0, 0, 1, 0);
        SpreadsheetTable second = NewWorkbookTemplate.AddDataTable(sheet, 0, 3, 1, 3);

        Assert.AreEqual("Table1", first.Name);
        Assert.AreEqual("Table2", second.Name);
        Assert.AreEqual("Sheet1", second.Range.Start.Sheet);
        Assert.AreEqual(2, sheet.Tables.Count);
    }

    [TestMethod]
    public void AddDataTable_InvalidRanges_Throw()
    {
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default);
        Worksheet sheet = book.Worksheets[0];
        _ = NewWorkbookTemplate.AddDataTable(sheet, 0, 0, 2, 1);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NewWorkbookTemplate.AddDataTable(sheet, 5, 0, 5, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NewWorkbookTemplate.AddDataTable(sheet, 5, 3, 6, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NewWorkbookTemplate.AddDataTable(sheet, -1, 0, 1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NewWorkbookTemplate.AddDataTable(sheet, 0, 0, 1, 16_384));
        Assert.ThrowsExactly<ArgumentException>(() => NewWorkbookTemplate.AddDataTable(sheet, 2, 1, 4, 2));
        Assert.ThrowsExactly<ArgumentNullException>(() => NewWorkbookTemplate.AddDataTable(null!, 0, 0, 1, 0));
        Assert.AreEqual(1, sheet.Tables.Count);
    }

    // ------------------------------------------------------------------ arguments and cancellation

    [TestMethod]
    public void Write_InvalidArguments_Throw()
    {
        using var harness = new Harness();
        ChartWorkbook book = TemplateWorkbook();

        Assert.ThrowsExactly<ArgumentNullException>(() => WorkbookPackageWriter.WriteNew(null!, harness.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => WorkbookPackageWriter.WriteNew(book, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => WorkbookPackageWriter.WriteNew(book, null!, harness.Scope));
        Assert.ThrowsExactly<ArgumentException>(() => WorkbookPackageWriter.WriteNew(book, harness.Scope, new PackageWriteOptions { CompressionLevel = 12 }));
        using var readOnly = new MemoryStream([], writable: false);
        Assert.ThrowsExactly<ArgumentException>(() => WorkbookPackageWriter.WriteNew(book, readOnly, harness.Scope));
    }

    [TestMethod]
    public void Write_ToStream_AppendsTheSameBytesAsTheArrayOverload()
    {
        using var harness = new Harness();
        ChartWorkbook book = TemplateWorkbook();
        using var stream = new MemoryStream();

        WorkbookPackageWriter.WriteNew(book, stream, harness.Scope);

        CollectionAssert.AreEqual(harness.Write(book), stream.ToArray());
    }

    [TestMethod]
    public void Write_CancelledOperation_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        using var harness = new Harness(cancellation.Token);
        ChartWorkbook book = TemplateWorkbook();
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => harness.Write(book));
    }

    [TestMethod]
    public void Write_Package_OpensAsAnOpcPackageWithTheOfficeDocumentRelationship()
    {
        using var harness = new Harness();
        byte[] bytes = harness.Write(TemplateWorkbook());

        using var package = OpcPackage.Open(new MemoryStream(bytes), PackageReadOptions.Default, harness.Scope);

        Relationship officeDocument = package.Relationships.Single();
        Assert.AreEqual("rId1", officeDocument.Id);
        Assert.AreEqual(Rels + "/officeDocument", officeDocument.Type);
        Assert.AreEqual(5, package.Parts.Count(static part => part.Name.Value.StartsWith("/xl/", StringComparison.Ordinal)));
    }
}
