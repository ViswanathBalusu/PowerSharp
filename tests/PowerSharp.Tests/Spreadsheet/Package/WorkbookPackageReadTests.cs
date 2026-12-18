// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Package;

/// <summary>
/// Tests of the package open, classification and workbook part read (T16.19.03, spec 16 FR-CHM-270, FR-CHM-271 and SR-CHM-120): the format from the
/// content type of the workbook part or from the streams of a compound file, Strict packages, the mapping of sheets, states, the date system and
/// defined names, the sheets that are not worksheets, PS1623, PS1607 and PS1608, the limits, the lazy read and the lifetime of what the reader opens.
/// Packages are built byte by byte (<see cref="WorkbookTestPackages"/>); every expected value is a literal worked out from the standard, not read from
/// the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-270")]
[Requirement("FR-CHM-271")]
[Requirement("SR-CHM-120")]
public sealed class WorkbookPackageReadTests
{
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

    /// <summary>A blob source over bytes that counts the streams it opens and the bytes that readers take from them.</summary>
    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public int Opened { get; private set; }

        public long BytesRead { get; set; }

        public bool StreamDisposed { get; set; }

        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            Opened++;
            return new TrackingStream(bytes, this);
        }
    }

    private sealed class TrackingStream(byte[] bytes, MemorySource owner) : MemoryStream(bytes, writable: false)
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

        protected override void Dispose(bool disposing)
        {
            owner.StreamDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public override bool CanSeek => false;
    }

    private static string[] Names(ChartWorkbook workbook)
    {
        return [.. workbook.Worksheets.Select(static sheet => sheet.Name)];
    }

    private static void AssertCodes(Harness harness, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, harness.Codes);
    }

    private static void AssertNames(ChartWorkbook workbook, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Names(workbook));
    }

    private static WorkbookPackageSource SourceOf(WorkbookReadResult result)
    {
        Assert.IsNotNull(result.Workbook);
        Assert.IsNotNull(result.Workbook.Source);
        return result.Workbook.Source;
    }

    // ------------------------------------------------------------------ format and container

    [TestMethod]
    public void Read_DefaultWorkbook_LoadsOneWorksheetWithoutDiagnostics()
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.Package());

        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        Assert.AreEqual(WorkbookFormat.Xlsx, result.Format);
        Assert.IsNotNull(result.Workbook);
        AssertNames(result.Workbook, "Sheet1");
        Assert.AreEqual(0, result.Workbook.Worksheets[0].Index);
        Assert.AreEqual(DateSystem.Excel1900, result.Workbook.DateSystem);
        Assert.IsEmpty(result.Workbook.DefinedNames);
        Assert.IsEmpty(harness.Codes);
        WorkbookPackageSource source = SourceOf(result);
        Assert.IsFalse(source.IsStrict);
        Assert.IsFalse(source.IsWrapped);
        Assert.AreEqual("/xl/workbook.xml", source.WorkbookPart!.Name.Value);
        Assert.HasCount(1, source.Sheets);
        Assert.AreEqual("/xl/worksheets/sheet1.xml", source.Sheets[0].Part!.Value.Value);
        Assert.AreEqual("1", source.Sheets[0].SheetId);
        Assert.AreEqual("rId1", source.Sheets[0].RelationshipId);
    }

    [TestMethod]
    [DataRow(WorkbookTestPackages.XlsxMain, WorkbookFormat.Xlsx)]
    [DataRow(WorkbookTestPackages.XltxMain, WorkbookFormat.Xltx)]
    [DataRow(WorkbookTestPackages.XlsmMain, WorkbookFormat.Xlsm)]
    [DataRow(WorkbookTestPackages.XltmMain, WorkbookFormat.Xltm)]
    public void Read_ContentTypeOfTheWorkbookPart_GivesTheFormat(string contentType, WorkbookFormat expected)
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.Package(contentType));

        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        Assert.AreEqual(expected, result.Format);
        Assert.AreEqual(expected, SourceOf(result).Format);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void Read_MacroEnabledWorkbook_LoadsAndLeavesTheVbaProjectAlone()
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.Package(WorkbookTestPackages.XlsmMain, withVba: true));

        Assert.AreEqual(WorkbookFormat.Xlsm, result.Format);
        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        AssertNames(result.Workbook!, "Sheet1");
        Assert.IsNotNull(SourceOf(result).Package!.GetPart(PowerSharp.Packaging.Opc.PartName.Parse("/xl/vbaProject.bin")));
    }

    [TestMethod]
    public void Read_BinaryWorkbook_IsRecognizedAndNotRead()
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.BinaryWorkbook());

        Assert.AreEqual(WorkbookFormat.Xlsb, result.Format);
        Assert.AreEqual(WorkbookReadStatus.NotEditable, result.Status);
        Assert.IsNull(result.Workbook);
        AssertCodes(harness, "PS1608");
    }

    [TestMethod]
    [DataRow("Workbook")]
    [DataRow("Book")]
    public void Read_CompoundFileWithABiffStream_IsLegacyBiff(string streamName)
    {
        using var harness = new Harness();
        byte[] file = WorkbookTestPackages.CompoundFileWith((streamName, [0x09, 0x08, 0x08, 0x00]), ("SummaryInformation", [1]));

        WorkbookReadResult result = harness.Read(file);

        Assert.AreEqual(WorkbookFormat.LegacyBiff, result.Format);
        Assert.AreEqual(WorkbookReadStatus.NotEditable, result.Status);
        Assert.IsNull(result.Workbook);
        AssertCodes(harness, "PS1608");
    }

    [TestMethod]
    public void Read_PackageStreamOfACompoundFile_IsReadAsTheOoxmlWorkbook()
    {
        using var harness = new Harness();
        byte[] inner = WorkbookTestPackages.Package(sheets: [new TestSheet("Data"), new TestSheet("Notes")]);
        byte[] file = WorkbookTestPackages.CompoundFileWith(("Package", inner), ("\u0001Ole", [1, 2, 3]));

        WorkbookReadResult result = harness.Read(file);

        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        Assert.AreEqual(WorkbookFormat.Xlsx, result.Format);
        AssertNames(result.Workbook!, "Data", "Notes");
        Assert.IsTrue(SourceOf(result).IsWrapped);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void Read_CompoundFileWithPackageAndWorkbookStreams_PrefersThePackage()
    {
        using var harness = new Harness();
        byte[] file = WorkbookTestPackages.CompoundFileWith(
            ("Workbook", [0x09, 0x08]),
            ("Package", WorkbookTestPackages.Package(WorkbookTestPackages.XlsmMain)));

        WorkbookReadResult result = harness.Read(file);

        Assert.AreEqual(WorkbookFormat.Xlsm, result.Format);
        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
    }

    [TestMethod]
    public void Read_EncryptedCompoundFile_IsNotEditableAndUnknown()
    {
        using var harness = new Harness();
        byte[] file = WorkbookTestPackages.CompoundFileWith(("EncryptionInfo", [4, 0, 4, 0]), ("EncryptedPackage", [1, 2, 3, 4, 5, 6, 7, 8]));

        WorkbookReadResult result = harness.Read(file);

        Assert.AreEqual(WorkbookFormat.Unknown, result.Format);
        Assert.AreEqual(WorkbookReadStatus.NotEditable, result.Status);
        AssertCodes(harness, "PS1608");
    }

    [TestMethod]
    public void Read_CompoundFileWithoutWorkbookStreams_IsUnreadable()
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.CompoundFileWith(("WordDocument", [1, 2, 3])));

        Assert.AreEqual(WorkbookFormat.Unknown, result.Format);
        Assert.AreEqual(WorkbookReadStatus.Unreadable, result.Status);
        AssertCodes(harness, "PS1607");
    }

    [TestMethod]
    public void Read_PackageStreamThatIsNotAPackage_IsUnreadable()
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.CompoundFileWith(("Package", [1, 2, 3, 4])));

        Assert.AreEqual(WorkbookReadStatus.Unreadable, result.Status);
        Assert.Contains("PS1607", harness.Codes);
    }

    [TestMethod]
    public void Read_DamagedCompoundFile_IsUnreadable()
    {
        using var harness = new Harness();
        byte[] file = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0, 0, 0, 0, 0];

        WorkbookReadResult result = harness.Read(file);

        Assert.AreEqual(WorkbookReadStatus.Unreadable, result.Status);
        Assert.Contains("PS1607", harness.Codes);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(5)]
    [DataRow(200)]
    public void Read_BytesThatAreNoPackage_AreUnreadable(int length)
    {
        using var harness = new Harness();
        byte[] bytes = [.. Enumerable.Range(0, length).Select(static i => (byte)(i * 7 + 3))];

        WorkbookReadResult result = harness.Read(bytes);

        Assert.AreEqual(WorkbookFormat.Unknown, result.Format);
        Assert.AreEqual(WorkbookReadStatus.Unreadable, result.Status);
        Assert.IsNull(result.Workbook);
        Assert.Contains("PS1607", harness.Codes);
    }

    [TestMethod]
    public void Read_PackageWithoutOfficeDocumentRelationship_IsUnreadable()
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.PackageWithoutMainDocument());

        Assert.AreEqual(WorkbookReadStatus.Unreadable, result.Status);
        AssertCodes(harness, "PS1607");
    }

    [TestMethod]
    public void Read_MainPartThatIsNotAWorkbookContentType_IsUnreadable()
    {
        using var harness = new Harness();
        byte[] bytes = WorkbookTestPackages.Package("application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml");

        WorkbookReadResult result = harness.Read(bytes);

        Assert.AreEqual(WorkbookFormat.Unknown, result.Format);
        Assert.AreEqual(WorkbookReadStatus.Unreadable, result.Status);
        AssertCodes(harness, "PS1607");
    }

    [TestMethod]
    [DataRow("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheets><sheet name=\"A\"")]
    [DataRow("<presentation xmlns=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>")]
    [DataRow("<workbook xmlns=\"urn:other\"/>")]
    [DataRow("not xml at all")]
    public void Read_WorkbookPartThatIsDamagedOrForeign_IsUnreadableWithTheFormatOfItsContentType(string xml)
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.PackageWithWorkbookXml(xml));

        Assert.AreEqual(WorkbookFormat.Xlsx, result.Format);
        Assert.AreEqual(WorkbookReadStatus.Unreadable, result.Status);
        Assert.IsNull(result.Workbook);
        AssertCodes(harness, "PS1607");
    }

    [TestMethod]
    public void Read_EmptyWorkbookElement_LoadsAnEmptyWorkbook()
    {
        using var harness = new Harness();
        byte[] bytes = WorkbookTestPackages.PackageWithWorkbookXml("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"/>");

        WorkbookReadResult result = harness.Read(bytes);

        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        Assert.IsEmpty(result.Workbook!.Worksheets);
        Assert.IsEmpty(harness.Codes);
    }

    // ------------------------------------------------------------------ Strict

    [TestMethod]
    public void Read_StrictWorkbook_IsReadThroughTheNamespaceMapping()
    {
        using var harness = new Harness();
        byte[] bytes = WorkbookTestPackages.Package(
            strict: true,
            sheets: [new TestSheet("Alpha"), new TestSheet("Beta", State: "hidden")],
            workbookAttributes: "date1904=\"true\"",
            definedNames: "<definedName name=\"Rate\" localSheetId=\"1\" hidden=\"true\">Beta!$A$1</definedName>",
            calcPr: "iterate=\"true\"");

        WorkbookReadResult result = harness.Read(bytes);

        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        Assert.AreEqual(WorkbookFormat.Xlsx, result.Format);
        Assert.IsTrue(SourceOf(result).IsStrict);
        AssertNames(result.Workbook!, "Alpha", "Beta");
        Assert.AreEqual(DateSystem.Excel1904, result.Workbook!.DateSystem);
        Assert.AreEqual(new DefinedName("Rate", "Beta!$A$1", 1, true), result.Workbook.DefinedNames.Single());
        Assert.AreEqual("/xl/worksheets/sheet2.xml", SourceOf(result).Sheets[1].Part!.Value.Value);
        Assert.AreEqual(WorkbookSheetState.Hidden, SourceOf(result).Sheets[1].State);
        AssertCodes(harness, "PS1623");
    }

    // ------------------------------------------------------------------ sheets

    [TestMethod]
    public void Read_Sheets_MapInOrderWithNamesAndStatesHiddenSheetsIncluded()
    {
        using var harness = new Harness();
        byte[] bytes = WorkbookTestPackages.Package(sheets:
        [
            new TestSheet("Visible"),
            new TestSheet("Hidden one", State: "hidden"),
            new TestSheet("Secret", State: "veryHidden"),
            new TestSheet("Explicit", State: "visible"),
        ]);

        WorkbookReadResult result = harness.Read(bytes);

        AssertNames(result.Workbook!, "Visible", "Hidden one", "Secret", "Explicit");
        WorkbookSheetState[] states = [.. SourceOf(result).Sheets.Select(static sheet => sheet.State)];
        WorkbookSheetState[] expectedStates = [WorkbookSheetState.Visible, WorkbookSheetState.Hidden, WorkbookSheetState.VeryHidden, WorkbookSheetState.Visible];
        CollectionAssert.AreEqual(expectedStates, states);
        int[] expectedIndices = [0, 1, 2, 3];
        CollectionAssert.AreEqual(expectedIndices, SourceOf(result).Sheets.Select(static sheet => sheet.WorksheetIndex).ToArray());
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void Read_ChartDialogAndMacroSheets_AreKeptOutsideWorksheets()
    {
        using var harness = new Harness();
        byte[] bytes = WorkbookTestPackages.Package(sheets:
        [
            new TestSheet("First"),
            new TestSheet("Chart1", "chartsheet"),
            new TestSheet("Second"),
            new TestSheet("Dialog1", "dialogsheet"),
            new TestSheet("Macro1", "xlMacrosheet"),
            new TestSheet("Third", State: "hidden"),
        ]);

        WorkbookReadResult result = harness.Read(bytes);

        AssertNames(result.Workbook!, "First", "Second", "Third");
        WorkbookPackageSource source = SourceOf(result);
        Assert.HasCount(6, source.Sheets);
        WorkbookSheetKind[] expectedKinds =
        [
            WorkbookSheetKind.Worksheet, WorkbookSheetKind.ChartSheet, WorkbookSheetKind.Worksheet,
            WorkbookSheetKind.DialogSheet, WorkbookSheetKind.MacroSheet, WorkbookSheetKind.Worksheet,
        ];
        CollectionAssert.AreEqual(expectedKinds, source.Sheets.Select(static sheet => sheet.Kind).ToArray());
        int[] expectedIndices = [0, -1, 1, -1, -1, 2];
        CollectionAssert.AreEqual(expectedIndices, source.Sheets.Select(static sheet => sheet.WorksheetIndex).ToArray());
        Assert.AreEqual("/xl/chartsheets/sheet2.xml", source.Sheets[1].Part!.Value.Value);
        Assert.AreEqual("Chart1", source.Sheets[1].Name);
        Assert.AreEqual("/xl/worksheets/sheet3.xml", source.FindWorksheet(1)!.Part!.Value.Value);
        Assert.AreEqual("Second", source.FindWorksheet(1)!.Name);
        Assert.IsNull(source.FindWorksheet(3));
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void Read_SheetWithoutARelationship_IsNotAWorksheetAndIsReported()
    {
        using var harness = new Harness();
        byte[] bytes = WorkbookTestPackages.Package(sheets: [new TestSheet("Good"), new TestSheet("Orphan", WithRelationship: false), new TestSheet("Also good")]);

        WorkbookReadResult result = harness.Read(bytes);

        AssertNames(result.Workbook!, "Good", "Also good");
        AssertCodes(harness, "PS1607");
        Assert.AreEqual(WorkbookSheetKind.Unknown, SourceOf(result).Sheets[1].Kind);
        Assert.AreEqual(-1, SourceOf(result).Sheets[1].WorksheetIndex);
        Assert.AreEqual(1, SourceOf(result).Sheets[2].WorksheetIndex);
    }

    [TestMethod]
    public void Read_SheetWithoutAName_IsReportedAndNotAWorksheet()
    {
        using var harness = new Harness();
        string xml = "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">"
            + "<sheets><sheet sheetId=\"1\" r:id=\"rId9\"/></sheets></workbook>";

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.PackageWithWorkbookXml(xml));

        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        Assert.IsEmpty(result.Workbook!.Worksheets);
        Assert.IsTrue(harness.Codes.Contains("PS1602"));
        Assert.HasCount(1, SourceOf(result).Sheets);
    }

    [TestMethod]
    public void Read_UnknownSheetState_IsVisibleWithPs1602()
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.Package(sheets: [new TestSheet("A", State: "ajar")]));

        Assert.AreEqual(WorkbookSheetState.Visible, SourceOf(result).Sheets[0].State);
        AssertCodes(harness, "PS1602");
    }

    [TestMethod]
    public void Read_WorksheetPartsAreNotOpened_AndNoWorksheetBytesAreRead()
    {
        // A megabyte of worksheet that is not even XML: loading must not look at it (spec 16 FR-CHM-270, NFR-CHM-002).
        byte[] worksheet = new byte[1_000_000];
        Array.Fill(worksheet, (byte)'x');
        byte[] package = WorkbookTestPackages.Package(sheets: [new TestSheet("A"), new TestSheet("B")], worksheetBytes: worksheet);
        var source = new MemorySource(package);
        using var harness = new Harness();

        WorkbookReadResult result = WorkbookPackageReader.Read(source, ChartWorkbookOptions.Default, harness.Scope);

        AssertNames(result.Workbook!, "A", "B");
        Assert.AreEqual(1, source.Opened);
        Assert.IsLessThan(500_000, source.BytesRead, "Reading the workbook part must not read worksheet content.");
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void Read_ForeignAndExtensionContentOfTheWorkbookPart_IsSkipped()
    {
        using var harness = new Harness();
        string extra = "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice Requires=\"x15\">"
            + "<x15ac:absPath xmlns:x15ac=\"http://schemas.microsoft.com/office/spreadsheetml/2010/11/ac\" url=\"C:\\\"/></mc:Choice></mc:AlternateContent>"
            + "<bookViews><workbookView xWindow=\"0\" yWindow=\"0\"/></bookViews>";

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.Package(extra: extra, workbookAttributes: "defaultThemeVersion=\"166925\""));

        AssertNames(result.Workbook!, "Sheet1");
        Assert.IsEmpty(harness.Codes);
    }

    // ------------------------------------------------------------------ date system and calculation

    [TestMethod]
    [DataRow(null, DateSystem.Excel1900)]
    [DataRow("date1904=\"1\"", DateSystem.Excel1904)]
    [DataRow("date1904=\"true\"", DateSystem.Excel1904)]
    [DataRow("date1904=\"0\"", DateSystem.Excel1900)]
    [DataRow("date1904=\"false\"", DateSystem.Excel1900)]
    [DataRow("codeName=\"ThisWorkbook\"", DateSystem.Excel1900)]
    public void Read_Date1904_MapsToTheDateSystem(string? attributes, DateSystem expected)
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.Package(workbookAttributes: attributes));

        Assert.AreEqual(expected, result.Workbook!.DateSystem);
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void Read_Date1904ThatIsNotABoolean_IsTheDefaultWithPs1602()
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.Package(workbookAttributes: "date1904=\"yes\""));

        Assert.AreEqual(DateSystem.Excel1900, result.Workbook!.DateSystem);
        AssertCodes(harness, "PS1602");
    }

    [TestMethod]
    [DataRow("iterate=\"1\"", 1)]
    [DataRow("iterate=\"true\" iterateCount=\"50\"", 1)]
    [DataRow("iterate=\"0\"", 0)]
    [DataRow("calcId=\"191029\"", 0)]
    public void Read_IterativeCalculation_IsReportedOnceWithPs1623(string calcPr, int expectedReports)
    {
        using var harness = new Harness();

        WorkbookReadResult result = harness.Read(WorkbookTestPackages.Package(calcPr: calcPr));

        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        Assert.AreEqual(expectedReports, harness.Codes.Count(static code => code == "PS1623"));
        Assert.AreEqual(expectedReports, harness.Codes.Length);
    }

    [TestMethod]
    public void Read_IterativeCalculation_IsReportedOncePerWorkbookEvenWhenReadAgain()
    {
        using var harness = new Harness();
        byte[] bytes = WorkbookTestPackages.Package(calcPr: "iterate=\"1\"");

        harness.Read(bytes);
        harness.Read(bytes);

        Assert.AreEqual(1, harness.Codes.Count(static code => code == "PS1623"));
    }

    // ------------------------------------------------------------------ defined names

    [TestMethod]
    public void Read_DefinedNames_KeepNameFormulaHiddenFlagAndTheScopeAsAWorksheetIndex()
    {
        using var harness = new Harness();
        byte[] bytes = WorkbookTestPackages.Package(
            sheets:
            [
                new TestSheet("Data"),
                new TestSheet("Chart1", "chartsheet"),
                new TestSheet("Report"),
            ],
            definedNames:
                "<definedName name=\"Global\">Data!$A$1:$B$2</definedName>"
                + "<definedName name=\"_xlnm.Print_Area\" localSheetId=\"0\">Data!$A$1:$D$20</definedName>"
                + "<definedName name=\"Local\" localSheetId=\"2\" hidden=\"1\">Report!$C$3</definedName>"
                + "<definedName name=\"OnChartSheet\" localSheetId=\"1\">Chart1!$A$1</definedName>"
                + "<definedName name=\"Constant\">1.5</definedName>"
                + "<definedName name=\"Quote\">\"a&amp;b\"&amp;Data!$A$1</definedName>"
                + "<definedName name=\"Empty\"/>");

        WorkbookReadResult result = harness.Read(bytes);

        DefinedName[] expected =
        [
            new("Global", "Data!$A$1:$B$2", null, false),
            new("_xlnm.Print_Area", "Data!$A$1:$D$20", 0, false),
            new("Local", "Report!$C$3", 1, true),
            new("Constant", "1.5", null, false),
            new("Quote", "\"a&b\"&Data!$A$1", null, false),
            new("Empty", string.Empty, null, false),
        ];
        CollectionAssert.AreEqual(expected, result.Workbook!.DefinedNames.ToArray());
        Assert.IsEmpty(harness.Codes);
    }

    [TestMethod]
    public void Read_DefinedNameWithAnInvalidScopeOrNoName_IsDroppedWithPs1602()
    {
        using var harness = new Harness();
        byte[] bytes = WorkbookTestPackages.Package(
            definedNames:
                "<definedName name=\"Kept\">Sheet1!$A$1</definedName>"
                + "<definedName name=\"OutOfRange\" localSheetId=\"7\">Sheet1!$A$1</definedName>"
                + "<definedName name=\"NotANumber\" localSheetId=\"first\">Sheet1!$A$1</definedName>"
                + "<definedName name=\"Negative\" localSheetId=\"-1\">Sheet1!$A$1</definedName>"
                + "<definedName>Sheet1!$A$1</definedName>"
                + "<definedName name=\"AlsoKept\" hidden=\"0\">Sheet1!$B$1</definedName>");

        WorkbookReadResult result = harness.Read(bytes);

        string[] names = [.. result.Workbook!.DefinedNames.Select(static name => name.Name)];
        string[] expectedNames = ["Kept", "AlsoKept"];
        CollectionAssert.AreEqual(expectedNames, names);
        Assert.IsTrue(harness.Codes.All(static code => code == "PS1602"));
        Assert.IsTrue(harness.Codes.Length >= 2);
    }

    [TestMethod]
    public void Read_DefinedNameWithMacroAttributes_StillLoads()
    {
        using var harness = new Harness();
        byte[] bytes = WorkbookTestPackages.Package(
            definedNames: "<definedName name=\"Macro\" function=\"1\" vbProcedure=\"0\" xlm=\"1\" comment=\"c\">Sheet1!$A$1</definedName>");

        WorkbookReadResult result = harness.Read(bytes);

        Assert.AreEqual(new DefinedName("Macro", "Sheet1!$A$1", null, false), result.Workbook!.DefinedNames.Single());
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    public void CellBudget_AllowsUpToTheLimitAndThenThrowsWithPs0511()
    {
        using var harness = new Harness();
        ChartWorkbookOptions options = ChartWorkbookOptions.Default with { MaxCells = 10 };
        WorkbookReadResult result = harness.Read(WorkbookTestPackages.Package(), options);
        WorkbookCellBudget budget = SourceOf(result).CellBudget!;
        Assert.AreEqual(10, budget.Limit);
        Assert.AreEqual(0, budget.Count);

        budget.Charge(4);
        budget.Charge(6, "/xl/worksheets/sheet1.xml");
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Charge(1, "/xl/worksheets/sheet1.xml"));

        Assert.AreEqual("ChartWorkbookOptions.MaxCells", exception.LimitId.Name);
        Assert.AreEqual(10L, exception.ConfiguredValue);
        Assert.AreEqual(11L, exception.ObservedValue);
        Assert.AreEqual(10, budget.Count);
        Assert.Contains("PS0511", harness.Codes);
    }

    [TestMethod]
    public void CellBudget_RejectsANegativeCharge()
    {
        using var harness = new Harness();
        var budget = new WorkbookCellBudget(ChartWorkbookOptions.Default, harness.Scope);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => budget.Charge(-1));
        Assert.AreEqual(1_000_000, budget.Limit);
    }

    [TestMethod]
    public void Read_WorkbookPartLargerThanTheXmlLimit_ThrowsResourceLimitExceeded()
    {
        TestSheet[] sheets = Enumerable.Range(1, 120).Select(static i => new TestSheet("Sheet" + i.ToString(CultureInfo.InvariantCulture))).ToArray();
        byte[] bytes = WorkbookTestPackages.Package(sheets: sheets);
        using var harness = new Harness(ResourceLimits.Server with { MaxXmlPartBytes = 4_000 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => harness.Read(bytes));

        Assert.AreEqual("MaxXmlPartBytes", exception.LimitId.Name);
        Assert.AreEqual(4_000L, exception.ConfiguredValue);
        Assert.Contains("PS0511", harness.Codes);
    }

    [TestMethod]
    public void Read_PackageLargerThanTheEntryLimit_ThrowsResourceLimitExceeded()
    {
        byte[] bytes = WorkbookTestPackages.Package();
        using var harness = new Harness(ResourceLimits.Server with { MaxPackageEntries = 2 });

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => harness.Read(bytes));
    }

    // ------------------------------------------------------------------ input handling and lifetime

    [TestMethod]
    public void Read_StandaloneStream_OpensTheSameWayAndLeavesTheStreamOpen()
    {
        byte[] bytes = WorkbookTestPackages.Package(sheets: [new TestSheet("One"), new TestSheet("Two")], workbookAttributes: "date1904=\"1\"");
        using var stream = new MemoryStream(bytes);
        stream.Position = 17;
        var harness = new Harness();

        WorkbookReadResult result = WorkbookPackageReader.Read(stream, ChartWorkbookOptions.Default, harness.Scope);

        AssertNames(result.Workbook!, "One", "Two");
        Assert.AreEqual(DateSystem.Excel1904, result.Workbook!.DateSystem);
        harness.Dispose();
        Assert.IsTrue(stream.CanRead, "A stream that the caller passed in stays open.");
    }

    [TestMethod]
    public void Read_StreamThatCannotSeek_IsRejected()
    {
        using var harness = new Harness();
        using var stream = new ForwardOnlyStream(WorkbookTestPackages.Package());

        Assert.ThrowsExactly<ArgumentException>(() => WorkbookPackageReader.Read(stream, ChartWorkbookOptions.Default, harness.Scope));
    }

    [TestMethod]
    public void Read_NullArguments_AreRejected()
    {
        using var harness = new Harness();
        var source = new MemorySource(WorkbookTestPackages.Package());

        Assert.ThrowsExactly<ArgumentNullException>(() => WorkbookPackageReader.Read((IBlobSource)null!, ChartWorkbookOptions.Default, harness.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => WorkbookPackageReader.Read(source, null!, harness.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => WorkbookPackageReader.Read(source, ChartWorkbookOptions.Default, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => WorkbookPackageReader.Read((Stream)null!, ChartWorkbookOptions.Default, harness.Scope));
    }

    [TestMethod]
    public void Read_BlobStreamStaysOpenWhileTheScopeIsOpenAndIsReleasedWithIt()
    {
        var source = new MemorySource(WorkbookTestPackages.Package());
        var harness = new Harness();

        WorkbookReadResult result = WorkbookPackageReader.Read(source, ChartWorkbookOptions.Default, harness.Scope);

        Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
        Assert.IsFalse(source.StreamDisposed);
        harness.Dispose();
        Assert.IsTrue(source.StreamDisposed);
    }

    [TestMethod]
    public void Read_WorkbookThatCannotBeRead_ReleasesTheStreamAtOnce()
    {
        var source = new MemorySource([1, 2, 3, 4, 5, 6, 7, 8, 9]);
        using var harness = new Harness();

        WorkbookReadResult result = WorkbookPackageReader.Read(source, ChartWorkbookOptions.Default, harness.Scope);

        Assert.AreEqual(WorkbookReadStatus.Unreadable, result.Status);
        Assert.IsTrue(source.StreamDisposed);
    }

    [TestMethod]
    public void Read_LimitFailure_ReleasesTheStream()
    {
        var source = new MemorySource(WorkbookTestPackages.Package());
        using var harness = new Harness(ResourceLimits.Server with { MaxPackageEntries = 2 });

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => WorkbookPackageReader.Read(source, ChartWorkbookOptions.Default, harness.Scope));

        Assert.IsTrue(source.StreamDisposed);
    }

    [TestMethod]
    public void Read_AfterTheScopeEnded_ThrowsObjectDisposed()
    {
        var harness = new Harness();
        harness.Dispose();

        Assert.Throws<ObjectDisposedException>(() => harness.Read(WorkbookTestPackages.Package()));
    }

    [TestMethod]
    public void Read_CancelledOperation_ThrowsOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        using var harness = new Harness(cancellation: cancellation.Token);
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => harness.Read(WorkbookTestPackages.Package()));
    }

    [TestMethod]
    public void Read_SameBytesTwice_GiveTheSameWorkbook()
    {
        byte[] bytes = WorkbookTestPackages.Package(
            sheets: [new TestSheet("B"), new TestSheet("A", State: "hidden")],
            workbookAttributes: "date1904=\"1\"",
            definedNames: "<definedName name=\"N\" localSheetId=\"1\">A!$A$1</definedName>");
        using var first = new Harness();
        using var second = new Harness();

        ChartWorkbook one = first.Read(bytes).Workbook!;
        ChartWorkbook two = second.Read(bytes).Workbook!;

        CollectionAssert.AreEqual(Names(one), Names(two));
        CollectionAssert.AreEqual(one.DefinedNames.ToArray(), two.DefinedNames.ToArray());
        Assert.AreEqual(one.DateSystem, two.DateSystem);
    }

    // ------------------------------------------------------------------ detector

    [TestMethod]
    [DataRow(WorkbookTestPackages.XlsxMain, WorkbookFormat.Xlsx)]
    [DataRow("APPLICATION/VND.OPENXMLFORMATS-OFFICEDOCUMENT.SPREADSHEETML.SHEET.MAIN+XML", WorkbookFormat.Xlsx)]
    [DataRow(WorkbookTestPackages.XlsxMain + "; charset=utf-8", WorkbookFormat.Xlsx)]
    [DataRow(WorkbookTestPackages.XltxMain, WorkbookFormat.Xltx)]
    [DataRow(WorkbookTestPackages.XlsmMain, WorkbookFormat.Xlsm)]
    [DataRow(WorkbookTestPackages.XltmMain, WorkbookFormat.Xltm)]
    [DataRow(WorkbookTestPackages.XlsbMain, WorkbookFormat.Xlsb)]
    [DataRow("application/vnd.ms-excel.sheet.binary.macroenabled.main", WorkbookFormat.Xlsb)]
    [DataRow("application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml", WorkbookFormat.Unknown)]
    [DataRow("application/xml", WorkbookFormat.Unknown)]
    [DataRow("", WorkbookFormat.Unknown)]
    [DataRow(null, WorkbookFormat.Unknown)]
    public void Classify_ContentType_GivesTheFormat(string? contentType, WorkbookFormat expected)
    {
        Assert.AreEqual(expected, WorkbookFormatDetector.Classify(contentType));
    }

    [TestMethod]
    public void IsCompoundFile_ComparesTheEightByteSignature()
    {
        byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0x00];

        Assert.AreEqual(8, WorkbookFormatDetector.SignatureLength);
        Assert.IsTrue(WorkbookFormatDetector.IsCompoundFile(signature));
        Assert.IsFalse(WorkbookFormatDetector.IsCompoundFile(signature.AsSpan(0, 7)));
        Assert.IsFalse(WorkbookFormatDetector.IsCompoundFile([0x50, 0x4B, 0x03, 0x04, 0, 0, 0, 0]));
        Assert.IsFalse(WorkbookFormatDetector.IsCompoundFile([]));
    }
}
