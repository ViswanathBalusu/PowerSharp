// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Apps;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-231")]
[Requirement("FR-AIS-111")]
public sealed partial class ViewerToolMetadataTests
{
    private const string Apps = """{"extensions":{"io.modelcontextprotocol/ui":{"mimeTypes":["text/html;profile=mcp-app"]}}}""";

    private static readonly string[] s_tools =
    [
        "apply_operations", "build_from_outline", "create_presentation", "describe_presentation", "describe_slide", "lint_presentation", "open_presentation", "render_contact_sheet", "render_slide",
    ];

    [TestMethod]
    [DataRow("{}")]
    [DataRow(Apps)]
    public async Task Tools_ThatShowADeck_NameTheViewer_AndNoneIsOnlyForIt(string capabilities)
    {
        await using var client = new TestClient(new PowerSharpMcpServer()) { Capabilities = capabilities };
        var named = new List<string>();
        foreach (JsonElement tool in (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray())
        {
            if (!tool.TryGetProperty("_meta", out JsonElement meta) || !meta.TryGetProperty("ui", out JsonElement ui))
            {
                continue;
            }

            named.Add(tool.GetProperty("name").GetString()!);
            Assert.AreEqual("ui://powersharp/deck-viewer", ui.GetProperty("resourceUri").GetString());

            // Without a visibility a tool is there for the model and for the viewer.
            Assert.IsFalse(ui.TryGetProperty("visibility", out _), tool.ToString());
        }

        CollectionAssert.AreEqual(s_tools, named.Order(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public async Task Results_AreTheSameForAHostWithAndWithoutTheExtension()
    {
        using var folder = new TestTempDirectory();
        string path = Path.Join(folder.Path, "plan.pptx");
        Dictionary<string, string> without = await UseAllAsync("{}", folder.Path, path);
        File.Delete(path);
        Dictionary<string, string> with = await UseAllAsync(Apps, folder.Path, path);
        CollectionAssert.AreEquivalent(s_tools, without.Keys);
        foreach (string tool in s_tools)
        {
            Assert.AreEqual(without[tool], with[tool], tool);
        }
    }

    private static async Task<Dictionary<string, string>> UseAllAsync(string capabilities, string root, string path)
    {
        await using var client = new TestClient(new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = [root] })) { Capabilities = capabilities };
        var results = new Dictionary<string, string>(StringComparer.Ordinal);
        string? deck = null;
        await UseAsync("create_presentation", """{"name":"Plan 2027"}""");
        await UseAsync("apply_operations", """{"deck":"{deck}","ops":[{"op":"addSlide","layout":{"hint":"title"},"placeholders":{"title":"Plan 2027"}}]}""");
        await UseAsync("describe_presentation", """{"deck":"{deck}"}""");
        await UseAsync("describe_slide", """{"deck":"{deck}","slide":"slide#1"}""");
        await UseAsync("render_slide", """{"deck":"{deck}","slide":"slide#1","maxLongEdge":200}""");
        await UseAsync("render_contact_sheet", """{"deck":"{deck}"}""");
        await UseAsync("lint_presentation", """{"deck":"{deck}"}""");
        _ = await client.UseAsync("save_presentation", "{\"deck\":\"" + deck + "\",\"path\":" + JsonSerializer.Serialize(path) + "}");
        await UseAsync("open_presentation", "{\"path\":" + JsonSerializer.Serialize(path) + "}");
        await UseAsync("build_from_outline", "{\"outline\":" + TestClient.Outline.ReplaceLineEndings(" ") + "}");
        return results;

        async Task UseAsync(string tool, string arguments)
        {
            JsonElement result = await client.CallAsync(tool, arguments.Replace("{deck}", deck, StringComparison.Ordinal));
            Assert.IsFalse(result.TryGetProperty("isError", out JsonElement failed) && failed.GetBoolean(), result.ToString());
            JsonElement structured = result.GetProperty("structuredContent");
            Assert.IsGreaterThan(0, TestClient.TextOf(result).Length, tool);
            string text = result.GetRawText();
            if (structured.TryGetProperty("deck", out JsonElement handle) && handle.ValueKind == JsonValueKind.String)
            {
                deck ??= handle.GetString();
                text = text.Replace(handle.GetString()!, "deck", StringComparison.Ordinal);
            }

            // A handle is random, and the first part of an ETag comes from the time at which the presentation was made. The version behind it has to be the same.
            results.Add(tool, DeckOfETag().Replace(text.Replace(deck!, "deck", StringComparison.Ordinal), "deck"));
        }
    }

    [GeneratedRegex(@"[0-9a-f]{16}(?=-[0-9])", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex DeckOfETag();
}
