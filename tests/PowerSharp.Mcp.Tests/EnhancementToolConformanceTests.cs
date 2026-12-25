// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai.Tests;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests;

/// <summary>The tools of spec 40 section 12 over the protocol (FR-ENH-902, T40.35.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-902")]
public sealed class EnhancementToolConformanceTests
{
    private static readonly string[] s_required = ["diff_decks", "inspect_document", "sanitize_document", "bind_template", "import_markdown", "check_brand_kit", "scan_security"];

    [TestMethod]
    public async Task ToolsList_HasTheToolsOfTheSpecification_WithSchemasAndAnnotations()
    {
        await using var client = TestClient.Create();

        JsonElement tools = (await client.RequestAsync("tools/list")).GetProperty("tools");

        var byName = tools.EnumerateArray().ToDictionary(static tool => tool.GetProperty("name").GetString()!);
        foreach (string name in s_required)
        {
            Assert.IsTrue(byName.TryGetValue(name, out JsonElement tool), name);
            Assert.IsTrue(tool.GetProperty("inputSchema").GetProperty("type").ValueEquals("object"), name);
            Assert.IsTrue(tool.GetProperty("outputSchema").GetProperty("type").ValueEquals("object"), name);
            Assert.IsTrue(tool.GetProperty("annotations").TryGetProperty("readOnlyHint", out _), name);
        }

        Assert.IsTrue(byName["diff_decks"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.IsTrue(byName["scan_security"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        CollectionAssert.AreEqual(
            (string[])["json", "sarif"], byName["scan_security"].GetProperty("inputSchema").GetProperty("properties").GetProperty("format").GetProperty("enum").EnumerateArray().Select(static name => name.GetString()).ToArray());
        Assert.IsTrue(byName["sanitize_document"].GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
        Assert.IsTrue(byName["merge_decks"].GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
    }

    [TestMethod]
    public async Task Call_EveryTool_AnswersByItsOutputSchema()
    {
        await using var client = TestClient.Create();
        var schemas = (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray()
            .ToDictionary(static tool => tool.GetProperty("name").GetString()!, static tool => tool.GetProperty("outputSchema").Clone());
        string deck = await client.BuildAsync();

        (string Tool, string Arguments)[] calls =
        [
            ("diff_decks", $$"""{"before":"{{deck}}","after":"{{deck}}"}"""),
            ("inspect_document", $$"""{"deck":"{{deck}}"}"""),
            ("check_brand_kit", $$$"""{"deck":"{{{deck}}}","kit":{"allowedFonts":["Aptos"]}}"""),
            ("bind_template", $$$"""{"deck":"{{{deck}}}","data":{}}"""),
            ("import_markdown", """{"markdown":"# Plan\n\n- Grow\n"}"""),
            ("sanitize_document", $$"""{"deck":"{{deck}}","categories":["speakerNotes"]}"""),
            ("scan_security", $$"""{"deck":"{{deck}}"}"""),
            ("scan_security", $$"""{"deck":"{{deck}}","format":"sarif","categories":["hyperlinks"]}"""),
            ("read_provenance", $$"""{"deck":"{{deck}}"}"""),
        ];
        foreach ((string tool, string arguments) in calls)
        {
            Schemas.AssertValid(schemas[tool], await client.UseAsync(tool, arguments), tool);
        }
    }

    [TestMethod]
    [Requirement("FR-ENH-200")]
    public async Task ScanSecurity_FindsALinkThatDeceives_InBothFormats()
    {
        await using var client = TestClient.Create();
        string deck = await client.BuildAsync();
        const string Link = """
            {"ops":[
              {"op":"addShape","parent":"slide#2","kind":"textBox","bounds":{"x":"1in","y":"5in","width":"6in","height":"1in"},"text":"https://bank.example/login","as":"box"},
              {"op":"setHyperlink","target":"$box/text/para:0","event":"click","link":{"url":"https://thief.example/login"}}]}
            """;
        _ = await client.UseAsync("apply_operations", Link.ReplaceLineEndings(string.Empty));

        JsonElement json = await client.UseAsync("scan_security", $$"""{"deck":"{{deck}}","categories":["hyperlinks"]}""");
        JsonElement sarif = await client.UseAsync("scan_security", $$"""{"deck":"{{deck}}","categories":["hyperlinks"],"format":"sarif"}""");

        JsonElement[] findings = [.. json.GetProperty("findings").EnumerateArray()];
        Assert.IsNotEmpty(findings, json.ToString());
        JsonElement log = sarif.GetProperty("sarif");
        Assert.AreEqual("2.1.0", log.GetProperty("version").GetString());
        Assert.HasCount(findings.Length, log.GetProperty("runs")[0].GetProperty("results").EnumerateArray().ToArray());
    }

    [TestMethod]
    public async Task Call_Errors_AreToolErrorsWithTheirCodes()
    {
        await using var client = TestClient.Create();
        string deck = await client.BuildAsync();

        _ = await client.FailAsync("diff_decks", $$"""{"before":"{{deck}}","after":"deck-00000000000000000000000000000000"}""", "PSA4010");
        _ = await client.FailAsync("check_brand_kit", $$$"""{"deck":"{{{deck}}}","kit":{"allowedFonts":7}}""", "PSA4006");
        _ = await client.FailAsync("scan_security", $$"""{"deck":"{{deck}}","categories":["weather"]}""", "PSA3805");
        _ = await client.FailAsync("scan_security", $$"""{"deck":"{{deck}}","format":"xml"}""", "PSA3805");
        _ = await client.FailAsync("import_markdown", """{"markdown":"---\n: [\n---\n# A"}""", "PSA4004");
        _ = await client.FailAsync("inspect_document", """{"deck":"deck-00000000000000000000000000000000"}""", "PSA4010");

        // A batch that the engine refuses answers with its report, as apply_operations does.
        JsonElement refused = await client.CallAsync("sanitize_document", $$"""{"deck":"{{deck}}","categories":["everything"]}""");
        Assert.IsTrue(refused.GetProperty("isError").GetBoolean());
        Assert.AreEqual("PSA4005", refused.GetProperty("structuredContent").GetProperty("errors")[0].GetProperty("code").GetString());
    }

    [TestMethod]
    public async Task ImportMarkdown_PictureOfAFile_IsNotOpened()
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-mcp-").FullName;
        try
        {
            // A picture that exists, outside of every root: without a resolver no file is read, whatever the path says.
            string picture = Path.Combine(folder, "secret.png");
            await File.WriteAllBytesAsync(picture, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
            await using var client = TestClient.Create();

            JsonElement made = await client.UseAsync("import_markdown", JsonSerializer.Serialize(new Dictionary<string, string> { ["markdown"] = "# A\n\n![x](" + picture + ")\n" }));

            string handle = made.GetProperty("deck").GetString()!;
            JsonElement view = await client.UseAsync("describe_presentation", $$"""{"deck":"{{handle}}"}""");
            Assert.DoesNotContain("\"picture\"", view.GetRawText());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
