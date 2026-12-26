// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Tools;

/// <summary>Tests of <c>describe_import_source</c> (T39.04.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-104")]
public sealed class DescribeImportSourceToolTests
{
    private const string Csv = "Region,Sales\nNorth,12\nSouth,8\n";

    private const string PdfText = "%PDF-1.7\n";

    // What PowerSharp.Import.Pdf writes; this project does not have it. PowerSharp.Mcp.Tests reads a real file.
    private static string PdfView(int pages = 1)
    {
        string list = string.Join(',', Enumerable.Range(1, pages).Select(static number =>
            $$"""{"number":{{number}},"sizePoints":{"width":200,"height":100},"rotation":0,"hasText":true,"imageOnly":false,"imageCount":0,"annotationCount":0,"approximateOperatorCount":9}"""));
        return $$"""
            {"pdfVersion":"1.7","pageCount":{{pages}},"encrypted":false,"encryption":null,"permissions":"all","tagged":false,"language":null,
            "info":{"title":"Report","author":null,"subject":null,"keywords":null,"creator":null,"producer":null,"created":null,"modified":null},
            "pages":[{{list}}],"fonts":[],"repaired":false}
            """;
    }

    private static ToolsetOptions Options(Func<Stream, CancellationToken, string>? pdf = null)
    {
        return new ToolsetOptions { IncludeEnhancementTools = true, PdfSourceReader = pdf };
    }

    private static string Data(string mediaType, ReadOnlySpan<byte> bytes)
    {
        return "{\"source\":{\"dataUri\":\"data:" + mediaType + ";base64," + Convert.ToBase64String(bytes) + "\"}}";
    }

    private static byte[] Workbook()
    {
        const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Package = "http://schemas.openxmlformats.org/package/2006/";
        const string Types = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
        using var file = new MemoryStream();
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add("[Content_Types].xml", $"<Types xmlns=\"{Package}content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + $"<Override PartName=\"/xl/workbook.xml\" ContentType=\"{Types}sheet.main+xml\"/><Override PartName=\"/xl/sheet1.xml\" ContentType=\"{Types}worksheet+xml\"/></Types>");
            Add("_rels/.rels", $"<Relationships xmlns=\"{Package}relationships\"><Relationship Id=\"r1\" Type=\"{Office}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{Package}relationships\"><Relationship Id=\"r1\" Type=\"{Office}/worksheet\" Target=\"sheet1.xml\"/></Relationships>");
            Add("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Office}\"><sheets><sheet name=\"Data\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>");
            Add("xl/sheet1.xml", $"<worksheet xmlns=\"{Main}\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"str\"><v>North</v></c><c r=\"B1\"><v>12</v></c></row></sheetData></worksheet>");

            void Add(string path, string text)
            {
                using var writer = new StreamWriter(archive.CreateEntry(path).Open());
                writer.Write(text);
            }
        }

        return file.ToArray();
    }

    [TestMethod]
    public async Task Tool_OnlyReads_AndComesWithTheEnhancements()
    {
        using TestSession test = await TestSession.CreateAsync(Options());
        Assert.IsTrue(test.Tool("describe_import_source").Annotations is { ReadOnly: true, Idempotent: true, Destructive: false, OpenWorld: false });
        using TestSession plain = await TestSession.CreateAsync();
        CollectionAssert.DoesNotContain(plain.Tools.Select(static tool => tool.Name).ToArray(), "describe_import_source");
    }

    [TestMethod]
    public async Task Workbook_IsDescribedByItsSheets()
    {
        using TestSession test = await TestSession.CreateAsync(Options());
        long version = await test.VersionAsync();

        JsonElement workbook = await test.CallAsync("describe_import_source", Data("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", Workbook()));
        JsonElement csv = await test.CallAsync("describe_import_source", Data("text/csv", Encoding.UTF8.GetBytes(Csv)));

        Assert.AreEqual("workbook", workbook.GetProperty("kind").GetString());
        JsonElement sheet = workbook.GetProperty("workbook").GetProperty("sheets")[0];
        Assert.AreEqual("Data A1:B1", sheet.GetProperty("name").GetString() + " " + sheet.GetProperty("usedRange").GetString());
        Assert.AreEqual("A1:B3", csv.GetProperty("workbook").GetProperty("sheets")[0].GetProperty("usedRange").GetString());
        Assert.AreEqual(version, await test.VersionAsync(), "The tool changed the deck.");
    }

    [TestMethod]
    public async Task Pdf_IsDescribedByTheReaderOfTheHost()
    {
        byte[]? seen = null;
        using TestSession test = await TestSession.CreateAsync(Options((stream, _) =>
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            seen = copy.ToArray();
            return PdfView();
        }));

        // Some programs write other bytes in front of the header, and the media type says nothing.
        byte[] file = Encoding.Latin1.GetBytes("\r\n" + PdfText);
        JsonElement result = await test.CallAsync("describe_import_source", Data("application/octet-stream", file));

        Assert.AreEqual("pdf", result.GetProperty("kind").GetString());
        Assert.AreEqual(1, result.GetProperty("pdf").GetProperty("pageCount").GetInt32());
        Assert.IsFalse(result.TryGetProperty("workbook", out _));
        CollectionAssert.AreEqual(file, seen);
    }

    [TestMethod]
    [Requirement("FR-AIS-102")]
    public async Task LongPdf_LosesPagesAndSaysSo()
    {
        using TestSession test = await TestSession.CreateAsync(Options(static (_, _) => PdfView(500)) with { MaxResultTokens = 1_000 });
        JsonElement result = await test.CallAsync("describe_import_source", Data("application/pdf", Encoding.Latin1.GetBytes(PdfText)));
        int kept = result.GetProperty("pdf").GetProperty("pages").GetArrayLength();
        Assert.IsTrue(result.GetProperty("truncated").GetBoolean());
        Assert.AreEqual(500, kept + result.GetProperty("omitted").GetProperty("count").GetInt32());
        Assert.AreEqual(500, result.GetProperty("pdf").GetProperty("pageCount").GetInt32());
    }

    [TestMethod]
    public async Task Blob_IsThatOfTheDeck()
    {
        using TestSession test = await TestSession.CreateAsync(Options(static (_, _) => PdfView()));
        byte[] workbook = Workbook();
        _ = await test.Session.UseAsync(
            test.Deck,
            open =>
            {
                // A workbook that is embedded is kept as it is, so its hash is the name of the blob.
                var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(2), Length.FromInches(2));
                return open.Presentation.Slides[0].Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(workbook, "sales.xlsx", "Excel.Sheet.12"), bounds).Name;
            },
            CancellationToken.None);
        string blob = Convert.ToHexStringLower(SHA256.HashData(workbook));
        JsonElement result = await test.CallAsync("describe_import_source", "{\"source\":{\"blob\":\"" + blob + "\"},\"deck\":\"" + test.Deck + "\"}");
        Assert.AreEqual("workbook", result.GetProperty("kind").GetString());
        _ = await test.ErrorAsync("describe_import_source", """{"source":{"blob":"0000000000"}}""", "PSA3101");
        _ = await test.ErrorAsync("describe_import_source", """{"source":{"blob":"0000000000"},"deck":"deck-00000000000000000000000000000000"}""", "PSA4010");
    }

    [TestMethod]
    public async Task Path_IsReadByTheResolverOfTheSession()
    {
        var kinds = new List<ResourceKind>();
        IResourceResolver resolver = new Resolver(request =>
        {
            kinds.Add(request.Kind);
            return request.Target == "missing.pdf" ? new ResourceResolution.NotFound() : new ResourceResolution.Provided(ResourceContent.FromBytes(Encoding.UTF8.GetBytes(request.Target == "a.pdf" ? PdfText : Csv), null));
        });
        using TestSession test = await TestSession.CreateAsync(Options(static (_, _) => PdfView()), new PresentationSessionOptions { Resources = resolver });

        Assert.AreEqual("pdf", (await test.CallAsync("describe_import_source", """{"source":{"path":"a.pdf"}}""")).GetProperty("kind").GetString());
        Assert.AreEqual("workbook", (await test.CallAsync("describe_import_source", """{"source":{"path":"a.csv"}}""")).GetProperty("kind").GetString());
        JsonElement missing = await test.ErrorAsync("describe_import_source", """{"source":{"path":"missing.pdf"}}""", "PSA3101");

        Assert.AreEqual("/source/path", missing.GetProperty("jsonPointer").GetString());
        CollectionAssert.AreEqual((ResourceKind[])[ResourceKind.Document, ResourceKind.Workbook, ResourceKind.Document], kinds);
    }

    [TestMethod]
    public async Task WrongSources_HaveTheErrorsOfTheOperations()
    {
        using TestSession test = await TestSession.CreateAsync(Options(static (_, _) => throw new EncryptedDocumentException(DiagnosticCode.Parse("PSA3103"), "It needs a password.")));
        _ = await test.ErrorAsync("describe_import_source", Data("application/pdf", Encoding.Latin1.GetBytes(PdfText)), "PSA3103");
        _ = await test.ErrorAsync("describe_import_source", Data("text/html", "<p>Text</p>"u8), "PSA3102");
        _ = await test.ErrorAsync("describe_import_source", """{"source":{"path":"a.pdf"}}""", "PSA3101");
        _ = await test.ErrorAsync("describe_import_source", """{"source":{}}""", "PSA3806");
        using TestSession none = await TestSession.CreateAsync(Options());
        _ = await none.ErrorAsync("describe_import_source", Data("application/pdf", Encoding.Latin1.GetBytes(PdfText)), "PSA3102");
    }

    private sealed class Resolver(Func<ResourceRequest, ResourceResolution> answer) : IResourceResolver
    {
        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(answer(request));
        }
    }
}
