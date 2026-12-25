// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of the workbook that an imported chart keeps (T31.27.06, FR-IMP-454 to FR-IMP-456, SR-IMP-112).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EmbeddedWorkbookTests
{
    private const string Prefix = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Secret = "<sheetData><row r=\"1\"><c r=\"A1\"><v>4711</v></c></row><row r=\"2\"><c r=\"A2\" t=\"str\"><v>" + Hidden + "</v></c></row></sheetData>";

    // The value of a cell that no chart refers to.
    private const string Hidden = "Zanzibar-4711";

    // B4 is a formula; row 6 and column F are not used by the chart.
    private const string Rows = "<sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>Name</v></c><c r=\"B1\" t=\"str\"><v>Amount</v></c></row><row r=\"2\"><c r=\"A2\" t=\"str\"><v>c1</v></c><c r=\"B2\" s=\"1\"><v>10</v></c></row>"
        + "<row r=\"3\" hidden=\"1\"><c r=\"A3\" t=\"str\"><v>c2</v></c><c r=\"B3\"><v>20</v></c></row><row r=\"4\"><c r=\"A4\" t=\"str\"><v>c3</v></c><c r=\"B4\"><f>B2+Private!A1</f><v>4721</v></c></row>"
        + "<row r=\"6\"><c r=\"B6\"><v>99</v></c><c r=\"F6\"><v>98</v></c></row></sheetData>";

    private static byte[] Source(string sheet = "Data")
    {
        byte[] package = DrawingPackages.Package(
            [new TestSheet("Data"), new TestSheet("Private")], [Rows, Secret], [[new TestChart("Chart 1", DrawingPackages.TwoCells(3, 1, 9, 16), DrawingPackages.BarChart(sheet))], []],
            SheetPackages.Styles("<numFmts><numFmt numFmtId=\"164\" formatCode=\"0.0&quot; t&quot;\"/></numFmts><cellXfs><xf/><xf numFmtId=\"164\"/></cellXfs>"));
        return package;
    }

    private static (byte[] Deck, byte[]? Workbook, Chart Chart) Import(byte[] source, WorkbookChartImportOptions options)
    {
        using Workbook workbook = SheetPackages.Open(source);
        using var host = new ImportHost();
        _ = ChartImportTests.Import(host, workbook, options);
        byte[] deck = host.Save();
        return (deck, ImportHost.Names(deck, "ppt/embeddings/").Length == 0 ? null : ChartWorkbooks.Embedded(deck), ChartDeck.FrameOf(Presentation.Load(new MemoryStream(deck))).Chart);
    }

    [TestMethod]
    [Requirement("FR-IMP-454")]
    [Requirement("SR-IMP-112")]
    public void Full_EmbedsTheWholeWorkbook_WithItsFormulas()
    {
        (byte[] deck, byte[]? file, Chart chart) = Import(Source(), new WorkbookChartImportOptions());
        string[] expected = ["ppt/embeddings/Microsoft_Excel_Worksheet.xlsx"];
        CollectionAssert.AreEqual(expected, ImportHost.Names(deck, "ppt/embeddings/"));
        XElement data = ImportHost.Part(deck, ChartWorkbooks.ChartPart(deck)).Descendants().Single(static element => element.Name.LocalName == "externalData");
        Assert.AreEqual("0", (string?)data.Elements().Single().Attribute("val"));

        using Workbook workbook = SheetPackages.Open(file!);
        string[] expected2 = ["Data", "Private"];
        CollectionAssert.AreEqual(expected2, workbook.Worksheets.Select(static sheet => sheet.Name).ToArray());
        Assert.AreEqual("B2+Private!A1", workbook.GetCell("Data!B4").Formula);

        // The formulas resolve in the workbook of the chart.
        ChartWorkbook own = chart.Data.GetWorkbook();
        own.Worksheets[1][0, 0].SetValue(5);
        _ = chart.Data.Refresh();
        Assert.AreEqual(15, own.Worksheets[0][3, 1].Value.Number);
        Assert.AreEqual(15, chart.Series[0].Values.GetValue(1, 0).Number);
    }

    [TestMethod]
    [Requirement("FR-IMP-454")]
    public void Full_LeavesOutMacrosAndLinks()
    {
        const string Links = "<externalReferences><externalReference r:id=\"rIdL\"/></externalReferences><definedNames><definedName name=\"Mine\" localSheetId=\"1\">Private!$A$1</definedName>";
        byte[] source = DrawingPackages.Package(
            [new TestSheet("Data"), new TestSheet("Private")], [Rows, Secret], [[new TestChart("Chart 1", DrawingPackages.TwoCells(3, 1, 9, 16), DrawingPackages.BarChart())], []],
            new TestWorkbookPart("vbaProject.bin", "application/vnd.ms-office.vbaProject", "vbaProject", [1, 2, 3]),
            new TestWorkbookPart("externalLinks/externalLink1.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.externalLink+xml", "externalLink", WorkbookTestPackages.Utf8("<externalLink xmlns=\"" + SheetPackages.Main + "\"/>")));
        string id = ImportHost.Part(source, "xl/_rels/workbook.xml.rels").Elements().Single(static link => ((string)link.Attribute("Type")!).EndsWith("/externalLink", StringComparison.Ordinal)).Attribute("Id")!.Value;
        source = ChartWorkbooks.Edit(source, "xl/workbook.xml", text => text.Replace(
            "</sheets>", "</sheets>" + Links.Replace("r:id=\"rIdL\"", "xmlns:r=\"" + Prefix[..^1] + "\" r:id=\"" + id + "\"", StringComparison.Ordinal) + "</definedNames>", StringComparison.Ordinal));
        byte[] file = Import(source, new WorkbookChartImportOptions()).Workbook!;

        Assert.IsFalse(ImportHost.Names(file, "xl/").Any(static name => name.Contains("vba", StringComparison.OrdinalIgnoreCase) || name.Contains("external", StringComparison.OrdinalIgnoreCase)));
        XElement book = ImportHost.Part(file, "xl/workbook.xml");
        Assert.IsFalse(book.Elements().Any(static element => element.Name.LocalName == "externalReferences"));
        XElement types = ImportHost.Part(file, "[Content_Types].xml");
        Assert.AreEqual(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml",
            (string?)types.Elements().Single(static type => (string?)type.Attribute("PartName") == "/xl/workbook.xml").Attribute("ContentType"));
        using Workbook workbook = SheetPackages.Open(file);
        Assert.AreEqual((1, "Mine"), (workbook.DefinedNames.Single().LocalSheetIndex, workbook.DefinedNames.Single().Name));
    }

    [TestMethod]
    [Requirement("FR-IMP-455")]
    public void ReferencedRangesOnly_EmbedsNothingElse()
    {
        (_, byte[]? file, Chart chart) = Import(Source(), new WorkbookChartImportOptions { EmbedWorkbook = EmbeddedWorkbookPolicy.ReferencedRangesOnly });
        using Workbook workbook = SheetPackages.Open(file!);
        Assert.AreEqual("Data", workbook.Worksheets.Single().Name);
        Assert.AreEqual("A1:B4", workbook.Worksheets[0].UsedRangeStart + ":" + workbook.Worksheets[0].UsedRangeEnd);
        Assert.AreEqual(4721, workbook.GetCell("B4").Value.Number);
        Assert.IsNull(workbook.GetCell("B4").Formula);
        Assert.AreEqual("10.0 t", workbook.GetCell("B2").FormattedText);
        Assert.IsTrue(workbook.Worksheets[0].Rows[2].Hidden);

        // A refresh shows what the chart showed, so the hidden row stays out of it.
        string[] before = [.. Enumerable.Range(0, chart.Series[0].PointCount).Select(index => chart.Series[0].Values.GetValue(index, 0).ToString())];
        Assert.HasCount(2, before);
        _ = chart.Data.GetWorkbook();
        _ = chart.Data.Refresh();
        CollectionAssert.AreEqual(before, Enumerable.Range(0, chart.Series[0].PointCount).Select(index => chart.Series[0].Values.GetValue(index, 0).ToString()).ToArray());
    }

    [TestMethod]
    [Requirement("FR-IMP-455")]
    public void ReferencedRangesOnly_KeepsTheNamesThatTheChartUses()
    {
        byte[] source = ChartWorkbooks.Edit(Source(), "xl/charts/chart1.xml", static text => text.Replace("Data!$B$2:$B$4", "Amounts", StringComparison.Ordinal));
        source = ChartWorkbooks.Edit(source, "xl/workbook.xml", static text => text.Replace(
            "</sheets>",
            "</sheets><definedNames><definedName name=\"Amounts\">Column</definedName><definedName name=\"Column\">Data!$B$2:$B$4</definedName><definedName name=\"Unused\">Private!$A$1</definedName></definedNames>",
            StringComparison.Ordinal));
        (_, byte[]? file, Chart chart) = Import(source, new WorkbookChartImportOptions { EmbedWorkbook = EmbeddedWorkbookPolicy.ReferencedRangesOnly });

        using Workbook workbook = SheetPackages.Open(file!);
        DefinedName name = workbook.DefinedNames.Single();
        Assert.AreEqual(("Amounts", "Data!$B$2:$B$4"), (name.Name, name.Formula));
        Assert.AreEqual("Amounts", chart.Series[0].Values.Formula);
        Assert.AreEqual(3, chart.Data.Refresh().ReferenceCount);
    }

    [TestMethod]
    [Requirement("FR-IMP-456")]
    public void None_KeepsTheValuesOnly()
    {
        (byte[] deck, byte[]? file, Chart chart) = Import(Source(), new WorkbookChartImportOptions { EmbedWorkbook = EmbeddedWorkbookPolicy.None });
        Assert.IsNull(file);
        Assert.AreEqual(ChartDataSourceKind.None, chart.Data.SourceKind);
        Assert.IsFalse(ImportHost.Part(deck, ChartWorkbooks.ChartPart(deck)).Descendants().Any(static element => element.Name.LocalName == "externalData"));
        Assert.AreEqual(10, chart.Series[0].Values.GetValue(0, 0).Number);
        Assert.AreEqual("Data!$B$2:$B$4", chart.Series[0].Values.Formula);
    }

    // Tells whether an entry of a package, or of a package in it, has a text.
    private static bool Has(byte[] package, string text)
    {
        return ImportHost.Names(package, string.Empty).Select(name => ImportHost.Bytes(package, name))
            .Any(content => content.AsSpan().StartsWith("PK\u0003\u0004"u8) ? Has(content, text) : content.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(text)) >= 0);
    }

    private static Workbook Open(byte[] source, bool isEncrypted)
    {
        if (!isEncrypted)
        {
            return SheetPackages.Open(source);
        }

        using var password = SecretValue.FromChars(WorkbookOpenTests.Password);
        return SheetPackages.Open(WorkbookOpenTests.Encrypt(source, EncryptionKind.Agile), new WorkbookOpenOptions { Password = password });
    }

    [TestMethod]
    [Requirement("FR-IMP-454")]
    [DataRow(false, null, true)]
    [DataRow(true, null, false)]
    [DataRow(true, EmbeddedWorkbookPolicy.Full, true)]
    [DataRow(false, EmbeddedWorkbookPolicy.ReferencedRangesOnly, false)]
    public void AnEncryptedWorkbook_IsPassedOnAsAWhole_OnlyWhenThatIsAskedFor(bool isEncrypted, EmbeddedWorkbookPolicy? policy, bool isWhole)
    {
        using Workbook workbook = Open(Source(), isEncrypted);
        using var host = new ImportHost();
        ChartFrame frame = ChartImportTests.Import(host, workbook, new WorkbookChartImportOptions { EmbedWorkbook = policy, RecordProvenance = true }).Chart;

        Assert.AreEqual(isWhole, Has(host.Save(), Hidden));
        Assert.AreEqual(isWhole ? 2 : 1, frame.Chart.Data.GetWorkbook().Worksheets.Count);

        // Without a policy a refresh does not change that.
        _ = WorkbookImporter.Refresh(frame, workbook);
        Assert.AreEqual(isWhole && !isEncrypted, Has(host.Save(), Hidden));
    }

    [TestMethod]
    [Requirement("FR-IMP-461")]
    public void ARefresh_NeverGivesMoreThanTheChartHad_UnlessThatIsAskedFor()
    {
        using Workbook plain = Open(Source(), false);
        using Workbook encrypted = Open(Source(), true);
        using var host = new ImportHost();
        ChartFrame less = ChartImportTests.Import(host, plain, new WorkbookChartImportOptions { EmbedWorkbook = EmbeddedWorkbookPolicy.ReferencedRangesOnly, RecordProvenance = true }).Chart;

        // Somebody adds a formula to the small workbook, as a whole one has them.
        less.Chart.Data.GetWorkbook().Worksheets[0][8, 0].SetFormula("1+1");
        _ = WorkbookImporter.Refresh(less, plain);
        Assert.IsFalse(Has(host.Save(), Hidden));

        // The whole workbook of a file that has a password now does not come with a refresh.
        ChartFrame whole = ChartImportTests.Import(host, plain, new WorkbookChartImportOptions { RecordProvenance = true }).Chart;
        Assert.IsTrue(Has(host.Save(), Hidden));
        _ = WorkbookImporter.Refresh(whole, encrypted);
        Assert.IsFalse(Has(host.Save(), Hidden));
        _ = WorkbookImporter.Refresh(whole, plain);
        Assert.IsFalse(Has(host.Save(), Hidden));
        _ = WorkbookImporter.Refresh(whole, encrypted, new WorkbookRefreshOptions { EmbedWorkbook = EmbeddedWorkbookPolicy.Full });
        Assert.IsTrue(Has(host.Save(), Hidden));
    }

    [TestMethod]
    [Requirement("FR-IMP-454")]
    public void TheSourceIsNotChanged_AndTwoImportsAreTheSame()
    {
        byte[] source = Source();
        byte[] first = Import(source, new WorkbookChartImportOptions()).Workbook!;
        CollectionAssert.AreEqual(first, Import(source, new WorkbookChartImportOptions()).Workbook);
        CollectionAssert.AreEqual(Source(), source);
    }
}
