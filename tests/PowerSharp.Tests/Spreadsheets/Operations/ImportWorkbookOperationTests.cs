// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Importing;
using PowerSharp.AgentInterface.Operations.Workbooks;
using PowerSharp.Charts;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheets.Operations;

/// <summary>Tests of <c>importWorkbookTable</c> and <c>importWorkbookChart</c> (T31.28.03, FR-IMP-473, FR-IMP-476, FR-IMP-477).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-470")]
[Requirement("FR-IMP-473")]
public sealed class ImportWorkbookOperationTests
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static byte[] Book { get; } = DrawingPackages.OneChart(DrawingPackages.BarChart());

    private static ImportSourceJson Source(byte[]? file = null, string type = Xlsx)
    {
        return new ImportSourceJson { DataUri = "data:" + type + ";base64," + Convert.ToBase64String(file ?? Book) };
    }

    private static JsonElement Name(string json)
    {
        return JsonElement.Parse(json);
    }

    private static string SlideOf(ImportHost host)
    {
        return ElementRef.Of(host.Presentation.Slides[0]).ToString();
    }

    private static ImportWorkbookTableOperation Table(ImportHost host, string range = "Data!A1:B3", ImportSourceJson? source = null)
    {
        return new ImportWorkbookTableOperation { Source = source ?? Source(), Range = range, Slide = SlideOf(host) };
    }

    private static ImportWorkbookChartOperation Chart(ImportHost host, string chart = "\"Chart 1\"", string sheet = "Data", ImportSourceJson? source = null)
    {
        return new ImportWorkbookChartOperation { Source = source ?? Source(), Sheet = sheet, Chart = Name(chart), Slide = SlideOf(host) };
    }

    // The slide without the identities of shapes, rows and columns, which every presentation draws for itself.
    private static string Slide(byte[] deck)
    {
        XElement slide = ImportHost.Part(deck, "ppt/slides/slide1.xml");
        slide.Descendants().Where(static element => element.Name.LocalName is "creationId" or "rowId" or "colId").Remove();
        return slide.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    private static OpError Refuse(ImportHost host, DeckOperation operation)
    {
        long version = host.Presentation.Version;
        ApplyResult result = host.Presentation.Apply([operation]);
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual(version, host.Presentation.Version);
        return result.Errors.Single();
    }

    [TestMethod]
    public void TheTable_IsThatOfTheTypedApi()
    {
        using var typed = new ImportHost();
        using (Workbook workbook = SheetPackages.Open(Book))
        {
            _ = typed.Table(workbook, "Data!A1:B3", new WorkbookTableImportOptions { RecordProvenance = true });
        }

        using var host = new ImportHost();
        ApplyResult result = host.Presentation.Apply([Table(host)]);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        Assert.AreEqual(Slide(typed.Save()), Slide(host.Save()));
        Table table = host.Shapes.OfType<Table>().Single();
        Assert.AreEqual(ElementRef.Of(table), result.Operations[0].Created.Single());
        Assert.AreEqual("range:Data!A1:B3", result.Operations[0].Data!.Value.GetProperty("units")[0].GetProperty("unit").GetString());
    }

    [TestMethod]
    [DataRow("\"chart 1\"")]
    [DataRow("0")]
    public void TheChart_IsThatOfTheTypedApi(string chart)
    {
        using var typed = new ImportHost();
        using (Workbook workbook = SheetPackages.Open(Book))
        {
            _ = ChartImportTests.Import(typed, workbook, new WorkbookChartImportOptions { RecordProvenance = true, EmbedWorkbook = EmbeddedWorkbookPolicy.ReferencedRangesOnly });
        }

        using var host = new ImportHost();
        ApplyResult result = host.Presentation.Apply([Chart(host, chart) with { EmbedWorkbook = EmbeddedWorkbookPolicy.ReferencedRangesOnly }]);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        byte[] expected = typed.Save();
        byte[] saved = host.Save();
        Assert.AreEqual(Slide(expected), Slide(saved));
        foreach (string part in new[] { ChartWorkbooks.ChartPart(expected), ImportHost.Names(expected, "ppt/embeddings/").Single() })
        {
            CollectionAssert.AreEqual(ImportHost.Bytes(expected, part), ImportHost.Bytes(saved, part), part);
        }

        Assert.AreEqual(ElementRef.Of(host.Shapes.OfType<ChartFrame>().Single()), result.Operations[0].Created.Single());
    }

    [TestMethod]
    [Requirement("FR-IMP-477")]
    public void ADryRun_ReportsAndChangesNothing()
    {
        using var host = new ImportHost();
        long version = host.Presentation.Version;
        ApplyResult result = host.Presentation.Apply([Table(host), Chart(host)], new ApplyOptions { DryRun = true });
        Assert.IsEmpty(result.Errors);
        Assert.IsTrue(result.Operations.All(static operation => operation.Data!.Value.GetProperty("source").GetString() == "workbook"));
        Assert.AreEqual(version, host.Presentation.Version);
        Assert.AreEqual(0, host.Shapes.Count);
    }

    [TestMethod]
    [DataRow("Other!A1:B2", "PSA3106", "Data")]
    [DataRow("Data!A1:B2,Data!D1", "PSA3107", null)]
    [DataRow("nothing", "PSA3107", null)]
    [DataRow("Data!A1:A10001", "PSA3108", null)]
    public void ARangeThatCannotBeImported_IsRefused(string range, string code, string? expected)
    {
        using var host = new ImportHost();
        OpError error = Refuse(host, Table(host, range));
        Assert.AreEqual((code, "/ops/0/range"), (error.Code, error.JsonPointer));
        if (expected is not null)
        {
            CollectionAssert.AreEqual(new[] { expected }, error.Expected!.ToArray());
        }
    }

    [TestMethod]
    [DataRow("Other", "0", "PSA3106", "/ops/0/sheet", "Data")]
    [DataRow("Data", "\"Nope\"", "PSA3109", "/ops/0/chart", "Chart 1")]
    [DataRow("Data", "1", "PSA3109", "/ops/0/chart", "Chart 1")]
    public void AMissingChart_IsRefused_WithTheNames(string sheet, string chart, string code, string place, string expected)
    {
        using var host = new ImportHost();
        OpError error = Refuse(host, Chart(host, chart, sheet));
        Assert.AreEqual((code, place), (error.Code, error.JsonPointer));
        CollectionAssert.AreEqual(new[] { expected }, error.Expected!.ToArray());
    }

    [TestMethod]
    public void AnUnsupportedChart_IsRefused()
    {
        using var host = new ImportHost();
        byte[] file = DrawingPackages.OneChart("<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart><c:plotArea><c:futureChart/></c:plotArea></c:chart></c:chartSpace>");
        Assert.AreEqual("PSA3102", Refuse(host, Chart(host, source: Source(file))).Code);
    }

    [TestMethod]
    [Requirement("FR-IMP-476")]
    public void SourcesThatCannotBeRead_AreRefused()
    {
        using var host = new ImportHost();
        Assert.AreEqual("PSA3102", Refuse(host, Table(host, source: Source([1, 2, 3, 4]))).Code);
        Assert.AreEqual("PSA3101", Refuse(host, Table(host, source: new ImportSourceJson { Path = "book.xlsx" })).Code);
        Assert.AreEqual("PSA3101", Refuse(host, Table(host, source: new ImportSourceJson { Blob = "0123456789abcdef" })).Code);
        // The number of members is a bound of the schema (spec 38 section 13, 7).
        Assert.AreEqual("PSA3806", Refuse(host, Table(host, source: new ImportSourceJson())).Code);
        Assert.AreEqual("PSA3103", Refuse(host, Table(host, source: Source(WorkbookOpenTests.Encrypt(Book, EncryptionKind.Agile)))).Code);
    }

    [TestMethod]
    [Requirement("FR-IMP-476")]
    public void ABlobOfTheHost_AndCsv_AreSources()
    {
        using var host = new ImportHost();
        string blob = host.Presentation.Blobs.Add(Book).ToString();
        ApplyResult result = host.Presentation.Apply(
        [
            Table(host, source: new ImportSourceJson { Blob = "blob:" + blob[..12] }),
            Table(host, "A1:B1", Source("x,y\n"u8.ToArray(), "text/csv")),
        ]);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        Assert.AreEqual("csv", result.Operations[1].Data!.Value.GetProperty("source").GetString());
        Assert.AreEqual("y", host.Shapes.OfType<Table>().Last()[0, 1].TextBody!.GetPlainText());
    }
}
