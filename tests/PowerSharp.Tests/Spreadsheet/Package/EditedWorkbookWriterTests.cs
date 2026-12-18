// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The expected entry lists are one-off literals of single tests.
#pragma warning disable CA1861

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Package;

/// <summary>
/// Tests of the writer of loaded workbooks (T16.19.08, spec 16 FR-CHM-280, FR-CHM-281, FR-CHM-283, SR-CHM-123 to SR-CHM-129): the original bytes
/// of an untouched workbook, a one-cell edit that leaves every other part as it was, the splitting of a changed shared-formula group, the growth and
/// shrinking of a table with PS1622, the removal of the calculation chain, the preservation of x14 extensions and unknown attributes, Strict output,
/// shared strings, styles, dynamic-array metadata and the workbook part. The workbooks are built byte by byte (<see cref="WorkbookTestPackages"/>);
/// every expected text is written out by hand from the standard and the spec, and the output is taken apart with the framework's ZIP reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-280")]
[Requirement("FR-CHM-281")]
[Requirement("FR-CHM-283")]
[Requirement("SR-CHM-123")]
[Requirement("SR-CHM-124")]
[Requirement("SR-CHM-125")]
[Requirement("SR-CHM-127")]
[Requirement("SR-CHM-128")]
[Requirement("SR-CHM-129")]
public sealed class EditedWorkbookWriterTests
{
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string StrictMain = "http://purl.oclc.org/ooxml/spreadsheetml/main";
    private const string Rels = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string RelsPackage = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string SharedStringsType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml";
    private const string StylesType = "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";
    private const string TableType = "application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml";
    private const string ThemeType = "application/vnd.openxmlformats-officedocument.theme+xml";
    private const string CalcChainType = "application/vnd.openxmlformats-officedocument.spreadsheetml.calcChain+xml";

    private static readonly XNamespace s_main = Main;

    private sealed class Harness : IDisposable
    {
        public Harness()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public CollectingDiagnosticsSink SaveSink { get; } = new();

        public ChartWorkbook Read(byte[] bytes)
        {
            WorkbookReadResult result = WorkbookPackageReader.Read(new MemoryStream(bytes), ChartWorkbookOptions.Default, Scope);
            Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
            return result.Workbook!;
        }

        // A save takes the whole progress of its operation, so each write has an operation of its own.
        public byte[] Write(ChartWorkbook workbook)
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(SaveSink));
            return WorkbookPackageWriter.Write(workbook, scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static string Utf8(byte[] bytes)
    {
        return Encoding.UTF8.GetString(bytes);
    }

    private static List<(string Name, byte[] Data)> Entries(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        var entries = new List<(string, byte[])>();
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            entries.Add((entry.FullName, copy.ToArray()));
        }

        return entries;
    }

    private static byte[] Entry(byte[] package, string name)
    {
        return Entries(package).Single(entry => entry.Name == name).Data;
    }

    private static string Sheet(string sheetData, string before = "", string after = "", string rootAttributes = "")
    {
        return "<worksheet xmlns=\"" + Main + "\" xmlns:r=\"" + Rels + "\"" + rootAttributes + ">" + before + "<sheetData>" + sheetData + "</sheetData>" + after + "</worksheet>";
    }

    private static TestWorkbookPart SharedStrings(string items, int count, int unique)
    {
        return new TestWorkbookPart(
            "sharedStrings.xml",
            SharedStringsType,
            "sharedStrings",
            WorkbookTestPackages.Utf8("<sst xmlns=\"" + Main + "\" count=\"" + count + "\" uniqueCount=\"" + unique + "\">" + items + "</sst>"));
    }

    private static TestWorkbookPart Styles()
    {
        return new TestWorkbookPart(
            "styles.xml",
            StylesType,
            "styles",
            WorkbookTestPackages.Utf8(
                "<styleSheet xmlns=\"" + Main + "\"><numFmts count=\"1\"><numFmt numFmtId=\"170\" formatCode=\"0.000\"/></numFmts>"
                + "<fonts count=\"2\"><font><sz val=\"11\"/></font><font><b/><sz val=\"11\"/></font></fonts>"
                + "<fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills><borders count=\"1\"><border/></borders>"
                + "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>"
                + "<cellXfs count=\"2\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>"
                + "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"><alignment horizontal=\"center\"/></xf></cellXfs>"
                + "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>"));
    }

    private static TestWorkbookPart Theme()
    {
        return new TestWorkbookPart(
            "theme/theme1.xml",
            ThemeType,
            "theme",
            WorkbookTestPackages.Utf8("<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" name=\"Office Theme\"><a:themeElements/></a:theme>"));
    }

    // Two worksheets, shared strings, styles and a theme: the workbook of the one-cell edit.
    private static byte[] TwoSheetWorkbook(TestWorkbookPart? extra = null)
    {
        string first = Sheet(
            "<row r=\"1\" spans=\"1:2\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\"><v>1</v></c></row>"
            + "<row r=\"2\" spans=\"1:2\" ht=\"20\" customHeight=\"1\"><c r=\"A2\" s=\"1\"><v>2</v></c><c r=\"B2\"><v>3</v></c></row>",
            before: "<dimension ref=\"A1:B2\"/>",
            after: "<pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/>");
        string second = Sheet("<row r=\"1\"><c r=\"A1\" t=\"s\"><v>1</v></c></row>");
        List<TestWorkbookPart> parts = [SharedStrings("<si><t>Name</t></si><si><r><rPr><b/></rPr><t>Bold</t></r></si>", 2, 2), Styles(), Theme()];
        if (extra is not null)
        {
            parts.Add(extra);
        }

        return WorkbookTestPackages.Package(
            sheets: [new TestSheet("Data"), new TestSheet("Other")],
            worksheetParts: [WorkbookTestPackages.Utf8(first), WorkbookTestPackages.Utf8(second)],
            extraParts: parts);
    }

    // ------------------------------------------------------------------ unmodified workbooks (FR-CHM-281)

    [TestMethod]
    public void Write_NeverLoadedWorkbook_IsTheOriginalBytes()
    {
        using var harness = new Harness();
        byte[] original = TwoSheetWorkbook();
        ChartWorkbook workbook = harness.Read(original);

        Assert.IsFalse(WorkbookPackageWriter.IsModified(workbook));
        CollectionAssert.AreEqual(original, harness.Write(workbook));
    }

    [TestMethod]
    public void Write_LoadedWithoutChange_IsTheOriginalBytes()
    {
        using var harness = new Harness();
        byte[] original = TwoSheetWorkbook();
        ChartWorkbook workbook = harness.Read(original);

        // Reading every cell, and setting a value that the cell already holds, changes nothing.
        Assert.AreEqual(3d, workbook.Worksheets[0][1, 1].Value.Number);
        Assert.AreEqual("Bold", workbook.Worksheets[1][0, 0].Value.Text);
        workbook.Worksheets[0][0, 1].SetValue(1d);

        Assert.IsFalse(WorkbookPackageWriter.IsModified(workbook));
        CollectionAssert.AreEqual(original, harness.Write(workbook));
    }

    [TestMethod]
    public void Write_UnmodifiedOleEmbedding_IsTheCompoundFile()
    {
        using var harness = new Harness();
        byte[] original = WorkbookTestPackages.CompoundFileWith(("Package", TwoSheetWorkbook()));
        ChartWorkbook workbook = harness.Read(original);
        _ = workbook.Worksheets[0][0, 0].Value;

        CollectionAssert.AreEqual(original, harness.Write(workbook));
    }

    [TestMethod]
    public void Write_EditedOleEmbedding_IsTheEditedPackage()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(WorkbookTestPackages.CompoundFileWith(("Package", TwoSheetWorkbook())));
        workbook.Worksheets[0][1, 1].SetValue(42d);

        byte[] written = harness.Write(workbook);

        // The compound file is not written around the package (a gap of the spec, see the task report).
        Assert.AreEqual((byte)'P', written[0]);
        Assert.AreEqual((byte)'K', written[1]);
        Assert.AreEqual(42d, harness.Read(written).Worksheets[0][1, 1].Value.Number);
    }

    [TestMethod]
    public void IsModified_AfterAnEdit_IsTrue()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(TwoSheetWorkbook());
        workbook.Worksheets[0][1, 1].SetValue(42d);

        Assert.IsTrue(WorkbookPackageWriter.IsModified(workbook));
    }

    // ------------------------------------------------------------------ a one-cell edit (FR-CHM-280, SR-CHM-123)

    [TestMethod]
    public void Write_OneCellEdit_RewritesOnlyThatWorksheet()
    {
        using var harness = new Harness();
        byte[] original = TwoSheetWorkbook();
        ChartWorkbook workbook = harness.Read(original);
        workbook.Worksheets[0][1, 1].SetValue(42d);

        byte[] written = harness.Write(workbook);

        List<(string Name, byte[] Data)> before = Entries(original);
        List<(string Name, byte[] Data)> after = Entries(written);
        CollectionAssert.AreEqual(
            new[]
            {
                "[Content_Types].xml", "_rels/.rels", "xl/workbook.xml", "xl/_rels/workbook.xml.rels", "xl/worksheets/sheet1.xml", "xl/worksheets/sheet2.xml",
                "xl/sharedStrings.xml", "xl/styles.xml", "xl/theme/theme1.xml",
            },
            after.Select(entry => entry.Name).ToArray());
        foreach ((string name, byte[] data) in before)
        {
            if (name is "xl/worksheets/sheet1.xml" or "[Content_Types].xml" || name.EndsWith(".rels", StringComparison.Ordinal))
            {
                continue;
            }

            CollectionAssert.AreEqual(data, after.Single(entry => entry.Name == name).Data, name);
        }

        Assert.AreEqual(
            Declaration
            + "<worksheet xmlns=\"" + Main + "\" xmlns:r=\"" + Rels + "\"><dimension ref=\"A1:B2\" /><sheetData>"
            + "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\"><v>1</v></c></row>"
            + "<row r=\"2\" ht=\"20\" customHeight=\"1\"><c r=\"A2\" s=\"1\"><v>2</v></c><c r=\"B2\"><v>42</v></c></row>"
            + "</sheetData><pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\" /></worksheet>",
            Utf8(Entry(written, "xl/worksheets/sheet1.xml")));

        // The relationships keep their IDs and targets.
        var relationships = XElement.Parse(Utf8(Entry(written, "xl/_rels/workbook.xml.rels")));
        CollectionAssert.AreEqual(
            new[] { "rId1 worksheets/sheet1.xml", "rId2 worksheets/sheet2.xml", "rIdX0 sharedStrings.xml", "rIdX1 styles.xml", "rIdX2 theme/theme1.xml" },
            relationships.Elements(XName.Get("Relationship", RelsPackage)).Select(r => (string)r.Attribute("Id")! + " " + (string)r.Attribute("Target")!).ToArray());

        ChartWorkbook back = harness.Read(written);
        Assert.AreEqual(42d, back.Worksheets[0][1, 1].Value.Number);
        Assert.AreEqual("Name", back.Worksheets[0][0, 0].Value.Text);
    }

    [TestMethod]
    public void Write_RemovedAndAddedCells_AreMergedInOrder()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(TwoSheetWorkbook());
        Worksheet sheet = workbook.Worksheets[0];
        sheet[0, 1].SetValue((string?)null);
        sheet[1, 3].SetValue(true);
        sheet[0, 2].SetValue(7d);
        sheet[4, 0].SetValue(-0.5);

        string xml = Utf8(Entry(harness.Write(workbook), "xl/worksheets/sheet1.xml"));

        StringAssert.Contains(
            xml,
            "<dimension ref=\"A1:D5\" /><sheetData>"
            + "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"C1\"><v>7</v></c></row>"
            + "<row r=\"2\" ht=\"20\" customHeight=\"1\"><c r=\"A2\" s=\"1\"><v>2</v></c><c r=\"B2\"><v>3</v></c><c r=\"D2\" t=\"b\"><v>1</v></c></row>"
            + "<row r=\"5\"><c r=\"A5\"><v>-0.5</v></c></row></sheetData>");
    }

    // ------------------------------------------------------------------ shared strings (SR-CHM-125)

    [TestMethod]
    public void Write_NewText_IsAppendedToTheSharedStrings()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(TwoSheetWorkbook());
        workbook.Worksheets[0][1, 1].SetValue(" padded ");
        workbook.Worksheets[0][0, 1].SetValue("Name");

        byte[] written = harness.Write(workbook);

        // The rich entry stays as it was; " padded " is new; "Name" reuses entry 0. Four cells name a string.
        Assert.AreEqual(
            Declaration + "<sst xmlns=\"" + Main + "\" count=\"4\" uniqueCount=\"3\"><si><t>Name</t></si><si><r><rPr><b /></rPr><t>Bold</t></r></si>"
            + "<si><t xml:space=\"preserve\"> padded </t></si></sst>",
            Utf8(Entry(written, "xl/sharedStrings.xml")));
        StringAssert.Contains(Utf8(Entry(written, "xl/worksheets/sheet1.xml")), "<c r=\"B1\" t=\"s\"><v>0</v></c>");
        StringAssert.Contains(Utf8(Entry(written, "xl/worksheets/sheet1.xml")), "<c r=\"B2\" t=\"s\"><v>2</v></c>");
    }

    [TestMethod]
    public void Write_InlineString_IsWrittenAsASharedString()
    {
        using var harness = new Harness();
        string sheet = Sheet(
            "<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Inline</t></is></c><c r=\"B1\" t=\"d\"><v>1900-01-02T00:00:00</v></c><c r=\"C1\"><v>1</v></c></row>");
        byte[] original = WorkbookTestPackages.Package(worksheetParts: [WorkbookTestPackages.Utf8(sheet)]);
        ChartWorkbook workbook = harness.Read(original);
        workbook.Worksheets[0][0, 2].SetValue(5d);

        byte[] written = harness.Write(workbook);

        StringAssert.Contains(
            Utf8(Entry(written, "xl/worksheets/sheet1.xml")),
            "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\"><v>2</v></c><c r=\"C1\"><v>5</v></c></row>");
        Assert.AreEqual(
            Declaration + "<sst xmlns=\"" + Main + "\" count=\"1\" uniqueCount=\"1\"><si><t>Inline</t></si></sst>",
            Utf8(Entry(written, "xl/sharedStrings.xml")));
        var relationships = XElement.Parse(Utf8(Entry(written, "xl/_rels/workbook.xml.rels")));
        Assert.IsTrue(relationships.Elements().Any(r => (string?)r.Attribute("Type") == Rels + "/sharedStrings" && (string?)r.Attribute("Target") == "sharedStrings.xml"));
        StringAssert.Contains(Utf8(Entry(written, "[Content_Types].xml")), "<Override PartName=\"/xl/sharedStrings.xml\" ContentType=\"" + SharedStringsType + "\" />");
    }

    // ------------------------------------------------------------------ styles (SR-CHM-126)

    [TestMethod]
    public void Write_NewNumberFormat_AppendsAnEntryThatCopiesThePreviousOne()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(TwoSheetWorkbook());
        Worksheet sheet = workbook.Worksheets[0];
        sheet[1, 0].SetNumberFormat("0.0%");
        sheet[1, 1].SetNumberFormat("0.000");
        sheet[0, 1].SetNumberFormat("0.00");

        byte[] written = harness.Write(workbook);

        var styles = XElement.Parse(Utf8(Entry(written, "xl/styles.xml")));
        CollectionAssert.AreEqual(
            new[] { "170 0.000", "171 0.0%" },
            styles.Element(s_main + "numFmts")!.Elements().Select(f => (string)f.Attribute("numFmtId")! + " " + (string)f.Attribute("formatCode")!).ToArray());
        Assert.AreEqual("2", (string?)styles.Element(s_main + "numFmts")!.Attribute("count"));
        XElement cellXfs = styles.Element(s_main + "cellXfs")!;
        Assert.AreEqual("5", (string?)cellXfs.Attribute("count"));
        XElement[] xfs = [.. cellXfs.Elements()];

        // In order of first use: B1 (0.00, built-in ID 2, from xf 0), A2 (0.0%, new custom ID 171, from xf 1), B2 (0.000, the existing ID 170).
        Assert.AreEqual(
            "<xf numFmtId=\"2\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\" xmlns=\"" + Main + "\" />",
            xfs[2].ToString(System.Xml.Linq.SaveOptions.DisableFormatting));

        // A2 had s="1" (bold, centred): the copy keeps the font, the alignment and the other attributes.
        Assert.AreEqual(
            "<xf numFmtId=\"171\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyNumberFormat=\"1\" xmlns=\"" + Main + "\"><alignment horizontal=\"center\" /></xf>",
            xfs[3].ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        Assert.AreEqual("170", (string?)xfs[4].Attribute("numFmtId"));
        string sheetXml = Utf8(Entry(written, "xl/worksheets/sheet1.xml"));
        StringAssert.Contains(sheetXml, "<c r=\"A2\" s=\"3\"><v>2</v></c><c r=\"B2\" s=\"4\"><v>3</v></c>");
        StringAssert.Contains(sheetXml, "<c r=\"B1\" s=\"2\"><v>1</v></c>");

        ChartWorkbook back = harness.Read(written);
        Assert.AreEqual("0.0%", back.Worksheets[0][1, 0].NumberFormatCode);
        Assert.AreEqual("0.000", back.Worksheets[0][1, 1].NumberFormatCode);
    }

    // ------------------------------------------------------------------ shared formulas (SR-CHM-124)

    private static byte[] SharedFormulaWorkbook()
    {
        string sheet = Sheet(
            "<row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"><f t=\"shared\" ref=\"B1:B3\" si=\"0\">A1*2</f><v>2</v></c><c r=\"C1\"><f t=\"shared\" ref=\"C1:C2\" si=\"1\">$A$1+A1</f><v>2</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\"><v>2</v></c><c r=\"B2\"><f t=\"shared\" si=\"0\"/><v>4</v></c><c r=\"C2\"><f t=\"shared\" si=\"1\"/><v>3</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\"><v>3</v></c><c r=\"B3\"><f t=\"shared\" si=\"0\"/><v>6</v></c></row>");
        return WorkbookTestPackages.Package(worksheetParts: [WorkbookTestPackages.Utf8(sheet)]);
    }

    [TestMethod]
    public void Write_ChangedSharedGroup_IsWrittenAsNormalFormulas()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(SharedFormulaWorkbook());
        workbook.Worksheets[0][1, 1].SetValue(10d);

        string xml = Utf8(Entry(harness.Write(workbook), "xl/worksheets/sheet1.xml"));

        // Group 0 has a changed cell: B1 and B3 get the anchor's text moved to them; group 1 is unchanged and stays shared.
        StringAssert.Contains(
            xml,
            "<sheetData>"
            + "<row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\"><f>A1*2</f><v>2</v></c><c r=\"C1\"><f t=\"shared\" ref=\"C1:C2\" si=\"1\">$A$1+A1</f><v>2</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\"><v>2</v></c><c r=\"B2\"><v>10</v></c><c r=\"C2\"><f t=\"shared\" si=\"1\" /><v>3</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\"><v>3</v></c><c r=\"B3\"><f>A3*2</f><v>6</v></c></row>"
            + "</sheetData>");
    }

    [TestMethod]
    public void Write_FormatChangeOnASharedMember_SplitsTheGroup()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(SharedFormulaWorkbook());
        workbook.Worksheets[0][2, 2].SetValue(1d);
        workbook.Worksheets[0][1, 2].SetNumberFormat("0.00");

        string xml = Utf8(Entry(harness.Write(workbook), "xl/worksheets/sheet1.xml"));

        StringAssert.Contains(xml, "<c r=\"C1\"><f>$A$1+A1</f><v>2</v></c>");
        StringAssert.Contains(xml, "<c r=\"C2\" s=\"1\"><f>$A$1+A2</f><v>3</v></c>");
        StringAssert.Contains(xml, "<c r=\"B2\"><f t=\"shared\" si=\"0\" /><v>4</v></c>");
    }

    [TestMethod]
    [DataRow("SUM(A1:B2)+$C$3", 1, 1, "SUM(B2:C3)+$C$3")]
    [DataRow("Sheet2!D4+'My sheet'!A$1", 2, 0, "Sheet2!D6+'My sheet'!A$1")]
    [DataRow("LOG10(A1)&\"A1\"&Table1[[#This Row],[A1]]", 0, 1, "LOG10(B1)&\"A1\"&Table1[[#This Row],[A1]]")]
    [DataRow("SUM(A:B)+SUM(2:3)+$A:A", 1, 1, "SUM(B:C)+SUM(3:4)+$A:B")]
    [DataRow("A1+1E10+_xlfn.XLOOKUP(A1,B1:B2,C1:C2)", 1, 0, "A2+1E10+_xlfn.XLOOKUP(A2,B2:B3,C2:C3)")]
    [DataRow("A1+B2", -1, 0, "#REF!+B1")]
    [DataRow("XFD1+A1048576", 0, 1, "#REF!+B1048576")]
    public void Shift_MovesRelativeReferences(string formula, int rows, int columns, string expected)
    {
        Assert.AreEqual(expected, FormulaReferenceShifter.Shift(formula, rows, columns));
    }

    // ------------------------------------------------------------------ tables (FR-CHM-283, SR-CHM-127)

    private static byte[] TableWorkbook()
    {
        string sheet = Sheet(
            "<row r=\"1\"><c r=\"A1\" t=\"str\"><v>Name</v></c><c r=\"B1\" t=\"str\"><v>Value</v></c></row>"
            + "<row r=\"2\"><c r=\"A2\" t=\"str\"><v>a</v></c><c r=\"B2\"><v>1</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\" t=\"str\"><v>b</v></c><c r=\"B3\"><v>2</v></c></row>",
            after: "<tableParts count=\"1\"><tablePart r:id=\"rId1\"/></tableParts>");
        string table = "<table xmlns=\"" + Main + "\" id=\"3\" name=\"Sales\" displayName=\"Sales\" ref=\"A1:B3\" totalsRowShown=\"0\">"
            + "<autoFilter ref=\"A1:B3\"/><tableColumns count=\"2\"><tableColumn id=\"1\" name=\"Name\"/><tableColumn id=\"2\" name=\"Value\" dataDxfId=\"0\"/></tableColumns>"
            + "<tableStyleInfo name=\"TableStyleMedium2\" showRowStripes=\"1\"/></table>";
        string sheetRelationships = "<Relationships xmlns=\"" + RelsPackage + "\"><Relationship Id=\"rId1\" Type=\"" + Rels + "/table\" Target=\"../tables/table1.xml\"/></Relationships>";
        return WorkbookTestPackages.Package(
            worksheetParts: [WorkbookTestPackages.Utf8(sheet)],
            extraEntries:
            [
                new TestPackageEntry("xl/worksheets/_rels/sheet1.xml.rels", null, WorkbookTestPackages.Utf8(sheetRelationships)),
                new TestPackageEntry("xl/tables/table1.xml", TableType, WorkbookTestPackages.Utf8(table)),
            ]);
    }

    [TestMethod]
    public void Write_GrownTable_RewritesRangeFilterAndColumnsAndReportsPS1622()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(TableWorkbook());
        Worksheet sheet = workbook.Worksheets[0];
        sheet[3, 0].SetValue("c");
        sheet[3, 1].SetValue(3d);
        SpreadsheetTable resized = TableWriter.Resize(sheet, sheet.Tables[0], 3, 2);

        byte[] written = harness.Write(workbook);

        CollectionAssert.AreEqual(new[] { "Name", "Value", "Column3" }, resized.Columns.ToArray());
        Assert.AreEqual(
            Declaration + "<table xmlns=\"" + Main + "\" id=\"3\" name=\"Sales\" displayName=\"Sales\" ref=\"A1:C4\" totalsRowShown=\"0\">"
            + "<autoFilter ref=\"A1:C4\" /><tableColumns count=\"3\"><tableColumn id=\"1\" name=\"Name\" /><tableColumn id=\"2\" name=\"Value\" dataDxfId=\"0\" />"
            + "<tableColumn id=\"3\" name=\"Column3\" /></tableColumns><tableStyleInfo name=\"TableStyleMedium2\" showRowStripes=\"1\" /></table>",
            Utf8(Entry(written, "xl/tables/table1.xml")));

        // The header cell of the new column holds its name, the first string of the new shared-strings part.
        StringAssert.Contains(Utf8(Entry(written, "xl/worksheets/sheet1.xml")), "<c r=\"C1\" t=\"s\"><v>0</v></c>");
        Diagnostic reported = harness.SaveSink.Diagnostics.Single(d => d.Code.ToString() == "PS1622");
        Assert.AreEqual("/xl/tables/table1.xml", reported.Location?.PartName);
    }

    [TestMethod]
    public void Write_ShrunkTable_KeepsOneDataRowAndDropsColumns()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(TableWorkbook());
        Worksheet sheet = workbook.Worksheets[0];
        _ = TableWriter.Resize(sheet, sheet.Tables[0], 0, 0);

        byte[] written = harness.Write(workbook);

        Assert.AreEqual(
            Declaration + "<table xmlns=\"" + Main + "\" id=\"3\" name=\"Sales\" displayName=\"Sales\" ref=\"A1:A2\" totalsRowShown=\"0\">"
            + "<autoFilter ref=\"A1:A2\" /><tableColumns count=\"1\"><tableColumn id=\"1\" name=\"Name\" /></tableColumns>"
            + "<tableStyleInfo name=\"TableStyleMedium2\" showRowStripes=\"1\" /></table>",
            Utf8(Entry(written, "xl/tables/table1.xml")));
        Assert.HasCount(1, harness.SaveSink.Diagnostics.Where(d => d.Code.ToString() == "PS1622").ToList());
        Assert.AreEqual(new CellRange(new CellReference(0, 0, false, false, "Sheet1"), new CellReference(1, 0, false, false, "Sheet1")), harness.Read(written).Worksheets[0].Tables[0].Range);
    }

    [TestMethod]
    public void Write_TableAddedToALoadedSheet_GetsTheNextIdAndPart()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(TableWorkbook());
        Worksheet sheet = workbook.Worksheets[0];
        sheet[5, 0].SetValue("x");
        sheet[6, 0].SetValue(1d);
        _ = NewWorkbookTemplate.AddDataTable(sheet, 5, 0, 6, 0);

        byte[] written = harness.Write(workbook);

        var table = XElement.Parse(Utf8(Entry(written, "xl/tables/table2.xml")));
        Assert.AreEqual("4", (string?)table.Attribute("id"));
        Assert.AreEqual("A6:A7", (string?)table.Attribute("ref"));
        StringAssert.Contains(Utf8(Entry(written, "xl/worksheets/sheet1.xml")), "<tableParts count=\"2\"><tablePart r:id=\"rId1\" /><tablePart r:id=\"rId2\" /></tableParts>");
        Assert.IsEmpty(harness.SaveSink.Diagnostics.Where(d => d.Code.ToString() == "PS1622").ToList());
        Assert.HasCount(2, harness.Read(written).Worksheets[0].Tables);
    }

    // ------------------------------------------------------------------ calculation chain (SR-CHM-129)

    [TestMethod]
    public void Write_Edit_DropsTheCalculationChain()
    {
        using var harness = new Harness();
        var calcChain = new TestWorkbookPart("calcChain.xml", CalcChainType, "calcChain", WorkbookTestPackages.Utf8("<calcChain xmlns=\"" + Main + "\"><c r=\"B1\" i=\"1\"/></calcChain>"));
        ChartWorkbook workbook = harness.Read(TwoSheetWorkbook(calcChain));
        workbook.Worksheets[0][1, 1].SetValue(42d);

        byte[] written = harness.Write(workbook);

        Assert.IsFalse(Entries(written).Any(entry => entry.Name.Contains("calcChain", StringComparison.Ordinal)));
        Assert.DoesNotContain("calcChain", Utf8(Entry(written, "xl/_rels/workbook.xml.rels")));
        Assert.DoesNotContain("calcChain", Utf8(Entry(written, "[Content_Types].xml")));
    }

    // ------------------------------------------------------------------ preservation (SR-CHM-129)

    [TestMethod]
    public void Write_Edit_KeepsExtensionsAndUnknownContentAtTheirAnchors()
    {
        using var harness = new Harness();
        const string Extension = "<extLst><ext uri=\"{78C0D931-6437-407d-A8EE-F0AAD7539E65}\" xmlns:x14=\"http://schemas.microsoft.com/office/spreadsheetml/2009/9/main\">"
            + "<x14:conditionalFormattings><x14:conditionalFormatting xmlns:xm=\"http://schemas.microsoft.com/office/excel/2006/main\"><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting>"
            + "</x14:conditionalFormattings></ext></extLst>";
        string sheet = Sheet(
            "<row r=\"1\" x14ac:dyDescent=\"0.25\"><c r=\"A1\" ph=\"1\"><v>1</v></c><c r=\"B1\"><v>2</v></c></row>",
            before: "<sheetPr codeName=\"Sheet1\"/><dimension ref=\"A1:B1\"/><sheetViews><sheetView tabSelected=\"1\" workbookViewId=\"0\"/></sheetViews>",
            after: "<mergeCells count=\"1\"><mergeCell ref=\"C1:D1\"/></mergeCells>" + Extension,
            rootAttributes: " xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" mc:Ignorable=\"x14ac\" xmlns:x14ac=\"http://schemas.microsoft.com/office/spreadsheetml/2009/9/ac\"");
        ChartWorkbook workbook = harness.Read(WorkbookTestPackages.Package(worksheetParts: [WorkbookTestPackages.Utf8(sheet)]));
        workbook.Worksheets[0][0, 1].SetValue(3d);

        string xml = Utf8(Entry(harness.Write(workbook), "xl/worksheets/sheet1.xml"));

        Assert.AreEqual(
            Declaration
            + "<worksheet xmlns=\"" + Main + "\" xmlns:r=\"" + Rels + "\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" mc:Ignorable=\"x14ac\" "
            + "xmlns:x14ac=\"http://schemas.microsoft.com/office/spreadsheetml/2009/9/ac\"><sheetPr codeName=\"Sheet1\" /><dimension ref=\"A1:B1\" />"
            + "<sheetViews><sheetView tabSelected=\"1\" workbookViewId=\"0\" /></sheetViews><sheetData>"
            + "<row r=\"1\" x14ac:dyDescent=\"0.25\"><c r=\"A1\" ph=\"1\"><v>1</v></c><c r=\"B1\"><v>3</v></c></row></sheetData>"
            + "<mergeCells count=\"1\"><mergeCell ref=\"C1:D1\" /></mergeCells>" + Extension.Replace("\"/>", "\" />", StringComparison.Ordinal) + "</worksheet>",
            xml);
    }

    // ------------------------------------------------------------------ Strict (SR-CHM-120)

    [TestMethod]
    public void Write_StrictWorkbook_IsWrittenBackInStrictForm()
    {
        using var harness = new Harness();
        string sheet = "<worksheet xmlns=\"" + StrictMain + "\"><sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c></row></sheetData></worksheet>";
        byte[] original = WorkbookTestPackages.Package(strict: true, worksheetParts: [WorkbookTestPackages.Utf8(sheet)]);
        ChartWorkbook workbook = harness.Read(original);
        workbook.Worksheets[0][0, 1].SetValue("Strict");
        workbook.Worksheets[0][0, 2].SetNumberFormat("0.0");

        byte[] written = harness.Write(workbook);

        Assert.AreEqual(
            Declaration + "<worksheet xmlns=\"" + StrictMain + "\"><sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c><c r=\"B1\" t=\"s\"><v>0</v></c><c r=\"C1\" s=\"1\" /></row></sheetData></worksheet>",
            Utf8(Entry(written, "xl/worksheets/sheet1.xml")));
        string strings = Utf8(Entry(written, "xl/sharedStrings.xml"));
        StringAssert.StartsWith(strings, Declaration + "<sst xmlns=\"" + StrictMain + "\"");
        string styles = Utf8(Entry(written, "xl/styles.xml"));
        StringAssert.StartsWith(styles, Declaration + "<styleSheet xmlns=\"" + StrictMain + "\"");
        string relationships = Utf8(Entry(written, "xl/_rels/workbook.xml.rels"));
        StringAssert.Contains(relationships, "http://purl.oclc.org/ooxml/officeDocument/relationships/sharedStrings");
        StringAssert.Contains(relationships, "http://purl.oclc.org/ooxml/officeDocument/relationships/styles");
        Assert.DoesNotContain("schemas.openxmlformats.org/officeDocument/2006/relationships/", relationships);

        ChartWorkbook back = harness.Read(written);
        Assert.AreEqual("Strict", back.Worksheets[0][0, 1].Value.Text);
        Assert.AreEqual("0.0", back.Worksheets[0][0, 2].NumberFormatCode);
    }

    // ------------------------------------------------------------------ dynamic arrays (SR-CHM-128)

    [TestMethod]
    public void Write_DynamicArrayAnchor_GetsTheMetadataPartAndCm()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(TwoSheetWorkbook());
        Worksheet sheet = workbook.Worksheets[0];
        _ = sheet[0, 0].Value;
        var record = new CellRecord
        {
            Value = CellValue.FromNumber(1),
            Formula = "_xlfn.SEQUENCE(2)",
            FormulaDetails = new CellFormulaDetails { Kind = CellFormulaKind.Array, Range = new GridRange(0, 2, 1, 2), IsDynamicArray = true },
        };
        sheet.Store.Put(0, 2, in record);
        workbook.NotifyCellChanged(sheet, 0, 2, WorkbookCellChange.Formula);

        byte[] written = harness.Write(workbook);

        StringAssert.Contains(Utf8(Entry(written, "xl/worksheets/sheet1.xml")), "<c r=\"C1\" cm=\"1\"><f t=\"array\" ref=\"C1:C2\">_xlfn.SEQUENCE(2)</f><v>1</v></c>");
        Assert.AreEqual(
            Declaration + "<metadata xmlns=\"" + Main + "\" xmlns:xda=\"http://schemas.microsoft.com/office/spreadsheetml/2017/dynamicarray\">"
            + "<metadataTypes count=\"1\"><metadataType name=\"XLDAPR\" minSupportedVersion=\"120000\" copy=\"1\" pasteAll=\"1\" pasteValues=\"1\" merge=\"1\" "
            + "splitFirst=\"1\" rowColShift=\"1\" clearFormats=\"1\" clearComments=\"1\" assign=\"1\" coerce=\"1\" cellMeta=\"1\" /></metadataTypes>"
            + "<futureMetadata name=\"XLDAPR\" count=\"1\"><bk><extLst><ext uri=\"{bdbb8cdc-fa1e-496e-a857-3c3f30c029c3}\">"
            + "<xda:dynamicArrayProperties fDynamic=\"1\" fCollapsed=\"0\" /></ext></extLst></bk></futureMetadata>"
            + "<cellMetadata count=\"1\"><bk><rc t=\"1\" v=\"0\" /></bk></cellMetadata></metadata>",
            Utf8(Entry(written, "xl/metadata.xml")));
        StringAssert.Contains(Utf8(Entry(written, "xl/_rels/workbook.xml.rels")), Rels + "/sheetMetadata");

        ChartWorkbook back = harness.Read(written);
        Assert.IsTrue(back.Worksheets[0].Store.TryGet(0, 2, out CellRecord read));
        Assert.IsTrue(read.FormulaDetails!.IsDynamicArray);
    }

    // ------------------------------------------------------------------ workbook part (FR-CHM-280)

    [TestMethod]
    public void Write_RenamedSheetAndNewName_RewriteOnlyTheWorkbookPart()
    {
        using var harness = new Harness();
        byte[] original = WorkbookTestPackages.Package(
            sheets: [new TestSheet("Data"), new TestSheet("Other")],
            definedNames: "<definedName name=\"Old\" comment=\"kept\">Data!$A$1</definedName><definedName name=\"Gone\">1</definedName>");
        ChartWorkbook workbook = harness.Read(original);
        workbook.RenameWorksheet(workbook.Worksheets[1], "Renamed");
        workbook.RemoveDefinedName(workbook.DefinedNames.Single(name => name.Name == "Gone"));
        _ = workbook.AddDefinedName("Rate", "Renamed!$B$2", 1);

        byte[] written = harness.Write(workbook);

        Assert.AreEqual(
            Declaration + "<workbook xmlns=\"" + Main + "\" xmlns:r=\"" + Rels + "\"><fileVersion appName=\"xl\" lastEdited=\"7\" /><sheets>"
            + "<sheet name=\"Data\" sheetId=\"1\" r:id=\"rId1\" /><sheet name=\"Renamed\" sheetId=\"2\" r:id=\"rId2\" /></sheets>"
            + "<definedNames><definedName name=\"Old\" comment=\"kept\">Data!$A$1</definedName><definedName name=\"Rate\" localSheetId=\"1\">Renamed!$B$2</definedName></definedNames></workbook>",
            Utf8(Entry(written, "xl/workbook.xml")));
        CollectionAssert.AreEqual(Entry(original, "xl/worksheets/sheet1.xml"), Entry(written, "xl/worksheets/sheet1.xml"));
    }

    [TestMethod]
    public void Write_AddedWorksheet_GetsANewPartAndSheetEntry()
    {
        using var harness = new Harness();
        ChartWorkbook workbook = harness.Read(TwoSheetWorkbook());
        Worksheet added = workbook.AddWorksheet("Added");
        added[0, 0].SetValue("Name");
        workbook.DateSystem = DateSystem.Excel1904;

        byte[] written = harness.Write(workbook);

        string workbookXml = Utf8(Entry(written, "xl/workbook.xml"));
        StringAssert.Contains(workbookXml, "<workbookPr date1904=\"1\" />");
        StringAssert.Contains(workbookXml, "<sheet name=\"Added\" sheetId=\"3\" r:id=\"rId3\" />");
        StringAssert.Contains(Utf8(Entry(written, "xl/worksheets/sheet3.xml")), "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c></row>");
        StringAssert.Contains(Utf8(Entry(written, "xl/sharedStrings.xml")), "count=\"3\" uniqueCount=\"2\"");

        ChartWorkbook back = harness.Read(written);
        Assert.AreEqual("Added", back.Worksheets[2].Name);
        Assert.AreEqual("Name", back.Worksheets[2][0, 0].Value.Text);
        Assert.AreEqual(DateSystem.Excel1904, back.DateSystem);
    }

    [TestMethod]
    public void Write_EditedWorkbook_IsDeterministic()
    {
        using var harness = new Harness();
        ChartWorkbook first = harness.Read(TwoSheetWorkbook());
        first.Worksheets[0][1, 1].SetValue("x");
        ChartWorkbook second = harness.Read(TwoSheetWorkbook());
        second.Worksheets[0][1, 1].SetValue("x");

        CollectionAssert.AreEqual(harness.Write(first), harness.Write(second));
    }
}
