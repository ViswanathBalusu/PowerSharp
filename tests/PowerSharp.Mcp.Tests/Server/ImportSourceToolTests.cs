// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Ai.Tests;
using PowerSharp.Conversion;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

/// <summary><c>describe_import_source</c> and the import operations on the server (T39.04.04): real files, below the allowed directories only.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-104")]
[Requirement("FR-AIS-115")]
public sealed class ImportSourceToolTests
{
    private const string Content = "BT /F1 12 Tf 10 60 Td (Imported) Tj ET";

    private static readonly byte[] s_pdf = Encoding.Latin1.GetBytes(
        "%PDF-1.7\n1 0 obj << /Pages 2 0 R >> endobj 2 0 obj << /Kids [3 0 R 3 0 R] /MediaBox [0 0 200 100] >> endobj "
        + "3 0 obj << /Type /Page /Contents 4 0 R /Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >> >> >> >> endobj "
        + $"4 0 obj << /Length {Content.Length} >> stream\n{Content}\nendstream endobj trailer << /Root 1 0 R >>");

    private static TestFolder Folder()
    {
        var folder = new TestFolder();
        File.WriteAllBytes(folder.File("report.pdf"), s_pdf);
        File.WriteAllText(folder.File("sales.csv"), "Region,Sales\nNorth,12\n");
        File.WriteAllText(folder.File("plan.html"), "<h1>Plan</h1><p>Grow</p>");
        return folder;
    }

    private static TestClient Client(TestFolder folder)
    {
        return TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
    }

    [TestMethod]
    public async Task Files_AreDescribed_ByTheSchemaOfTheTool()
    {
        using TestFolder folder = Folder();
        await using TestClient client = Client(folder);
        JsonElement tool = (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray().Single(static item => item.GetProperty("name").ValueEquals("describe_import_source"));
        JsonElement schema = tool.GetProperty("outputSchema");

        // No deck is open: the answer helps to decide what to make.
        JsonElement pdf = await client.UseAsync("describe_import_source", """{"source":{"path":"report.pdf"}}""");
        JsonElement csv = await client.UseAsync("describe_import_source", """{"source":{"path":"sales.csv"}}""");

        Schemas.AssertValid(schema, pdf, "pdf");
        Schemas.AssertValid(schema, csv, "workbook");
        Assert.AreEqual(2, pdf.GetProperty("pdf").GetProperty("pageCount").GetInt32());
        Assert.IsTrue(pdf.GetProperty("pdf").GetProperty("pages")[0].GetProperty("hasText").GetBoolean());
        Assert.AreEqual("A1:B2", csv.GetProperty("workbook").GetProperty("sheets")[0].GetProperty("usedRange").GetString());
        Assert.IsTrue(tool.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
    }

    [TestMethod]
    [Requirement("FR-IMP-470")]
    public async Task ApplyOperations_ImportsWhatWasDescribed()
    {
        using TestFolder folder = Folder();
        await using TestClient client = Client(folder);
        string deck = await client.BuildAsync();

        JsonElement result = await client.UseAsync("apply_operations", $$$"""
            {"deck":"{{{deck}}}","lint":false,"ops":[
              {"op":"importPdfPages","source":{"path":"report.pdf"},"pages":"1"},
              {"op":"importPdfPages","source":{"path":"report.pdf"},"pages":"2","mode":"picture"},
              {"op":"importHtmlSlides","source":{"path":"plan.html"}},
              {"op":"importWorkbookTable","source":{"path":"sales.csv"},"range":"A1:B2","slide":"slide#1"}]}
            """.ReplaceLineEndings(string.Empty));

        Assert.AreEqual("applied", result.GetProperty("status").GetString(), result.ToString());
        JsonElement found = await client.UseAsync("find_text", """{"query":"Imported"}""");
        Assert.AreEqual(1, found.GetProperty("matches").GetArrayLength(), found.ToString());
        JsonElement schema = await client.UseAsync("get_schema", """{"name":"importPdfPages"}""");
        Assert.AreEqual("operations/importPdfPages", schema.GetProperty("name").GetString());
    }

    [TestMethod]
    [Requirement("FR-AIS-130")]
    public async Task Paths_OutsideOfTheDirectories_AreRefused()
    {
        using TestFolder folder = Folder();
        using TestFolder other = Folder();
        await using TestClient client = Client(folder);
        string deck = await client.BuildAsync();
        string[] paths = ["../" + Path.GetFileName(other.Path) + "/report.pdf", other.File("report.pdf"), "missing.pdf", "file:///etc/hosts", "."];
        foreach (string path in paths)
        {
            string source = "{\"path\":" + JsonSerializer.Serialize(path) + "}";
            JsonElement error = await client.FailAsync("describe_import_source", "{\"source\":" + source + "}", "PSA3101");
            Assert.DoesNotContain(folder.Path, error.ToString());
            JsonElement refused = (await client.CallAsync("apply_operations", "{\"deck\":\"" + deck + "\",\"ops\":[{\"op\":\"importPdfPages\",\"source\":" + source + "}]}")).GetProperty("structuredContent");
            Assert.AreEqual("PSA3101", refused.GetProperty("errors")[0].GetProperty("code").GetString(), path);
        }

        // Without a directory there is no file at all.
        await using var none = TestClient.Create();
        _ = await none.FailAsync("describe_import_source", """{"source":{"path":"report.pdf"}}""", "PSA3101");
    }

    [TestMethod]
    [Requirement("FR-AIS-201")]
    public async Task OtherOperations_GetNoFile()
    {
        using TestFolder folder = Folder();
        await File.WriteAllBytesAsync(folder.File("dot.png"), Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        await using TestClient client = Client(folder);
        string deck = await client.BuildAsync();

        JsonElement result = await client.CallAsync(
            "apply_operations", "{\"deck\":\"" + deck + "\",\"ops\":[{\"op\":\"addPicture\",\"target\":\"slide#1\",\"altText\":\"Dot\",\"source\":{\"path\":\"dot.png\"},\"bounds\":{\"x\":\"1in\",\"y\":\"1in\",\"width\":\"1in\",\"height\":\"1in\"}}]}");

        Assert.IsTrue(result.GetProperty("isError").GetBoolean(), result.ToString());
    }

    [TestMethod]
    [Requirement("FR-AIS-108")]
    public async Task Principals_ReadTheirOwnFilesOnly()
    {
        using TestFolder first = Folder();
        using var second = new TestFolder();
        using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { RootsOfPrincipal = principal => [principal == "first" ? first.Path : second.Path] });
        await using var one = new TestClient(server, owns: false, principal: "first");
        await using var two = new TestClient(server, owns: false, principal: "second");

        _ = await one.UseAsync("describe_import_source", """{"source":{"path":"report.pdf"}}""");
        _ = await two.FailAsync("describe_import_source", """{"source":{"path":"report.pdf"}}""", "PSA3101");
    }

    [TestMethod]
    public async Task Host_CanKeepTheImportsOut()
    {
        using TestFolder folder = Folder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions
        {
            AllowedRoots = [folder.Path],
            Session = new PresentationSessionOptions(),
            Tools = new ToolsetOptions { Exclude = ["describe_import_source"] },
        });
        string tools = (await client.RequestAsync("tools/list")).GetRawText();
        Assert.DoesNotContain("importPdfPages\"", tools);
        Assert.DoesNotContain("\"describe_import_source\"", tools);
        Assert.IsTrue(ImportOperations.Registry.Operations.Any(static operation => operation.Name == "importPdfPages"));
    }
}
