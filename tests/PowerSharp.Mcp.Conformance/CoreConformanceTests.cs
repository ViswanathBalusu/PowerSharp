// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Ai;
using PowerSharp.Ai.Tests;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Conformance;

/// <summary>What every client of revision 2026-07-28 relies on: discovery, metadata, lists, tools, resources, prompts and errors, over both transports (T39.17.02).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-AIS-002")]
[Requirement("FR-AIS-110")]
public sealed class CoreConformanceTests
{
    private const string VersionKey = "io.modelcontextprotocol/protocolVersion";
    private const string CapabilitiesKey = "io.modelcontextprotocol/clientCapabilities";

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Discovery_NamesTheVersionTheCapabilitiesAndTheExtensions(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync();
        JsonElement result = await client.RequestAsync("server/discover");
        Assert.AreEqual("complete", McpTestClient.TypeOf(result));
        Assert.Contains(McpTestClient.Revision, Texts(result.GetProperty("supportedVersions")));
        JsonElement capabilities = result.GetProperty("capabilities");
        foreach (string name in new[] { "tools", "prompts", "resources" })
        {
            Assert.IsTrue(capabilities.GetProperty(name).GetProperty("listChanged").GetBoolean(), name);
        }

        Assert.IsTrue(capabilities.GetProperty("resources").GetProperty("subscribe").GetBoolean());
        Assert.IsTrue(capabilities.GetProperty("extensions").TryGetProperty("io.modelcontextprotocol/tasks", out _));
        Assert.IsGreaterThan(0, result.GetProperty("instructions").GetString()!.Length);
        AssertCache(result);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Metadata_ThatIsMissingOrWrong_IsTheErrorOfTheProtocol(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync();
        foreach (string method in new[] { "server/discover", "tools/list", "resources/list", "prompts/list" })
        {
            _ = await client.ErrorAsync(method, "{}", -32602, static message => Meta(message).Remove(VersionKey));
            _ = await client.ErrorAsync(method, "{}", -32602, static message => Meta(message).Remove(CapabilitiesKey));
            JsonElement unknown = await client.ErrorAsync(method, "{}", -32022, static message => Meta(message)[VersionKey] = "2099-01-01");
            Assert.Contains(McpTestClient.Revision, Texts(unknown.GetProperty("data").GetProperty("supported")));
        }

        // A call without the metadata does nothing.
        _ = await client.ErrorAsync("tools/call", """{"name":"create_presentation","arguments":{}}""", -32602, static message => Meta(message).Remove(VersionKey));
        Assert.AreEqual(0, (await client.UseAsync("list_open_presentations")).GetProperty("decks").GetArrayLength());

        // The error names the capability that the request has to declare.
        JsonElement missing = await client.ErrorAsync("tasks/get", """{"taskId":"task-0"}""", -32021);
        Assert.IsTrue(missing.GetProperty("data").GetProperty("requiredCapabilities").GetProperty("extensions").TryGetProperty("io.modelcontextprotocol/tasks", out _), missing.ToString());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Methods_ThatDoNotExistHere_AreNotFound(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync();
        foreach (string method in new[] { "ping", "decks/explode", "logging/setLevel", "sampling/createMessage", "roots/list" })
        {
            _ = await client.ErrorAsync(method, "{}", -32601);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-220")]
    public async Task Lists_HaveThePagesAndTheCachingFields(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync();
        _ = await McpTestHost.BuildAsync(client);
        foreach ((string method, string member, string key, string scope) in new[]
        {
            ("tools/list", "tools", "name", "public"),
            ("prompts/list", "prompts", "name", "public"),
            ("resources/templates/list", "resourceTemplates", "uriTemplate", "public"),
            ("resources/list", "resources", "uri", "private"),
        })
        {
            var keys = new List<string>();
            string? cursor = null;
            do
            {
                JsonElement page = await client.RequestAsync(method, cursor is null ? "{}" : new JsonObject { ["cursor"] = cursor }.ToJsonString());
                Assert.AreEqual("complete", McpTestClient.TypeOf(page), method);
                AssertCache(page, scope);
                keys.AddRange(page.GetProperty(member).EnumerateArray().Select(item => item.GetProperty(key).GetString()!));
                cursor = page.TryGetProperty("nextCursor", out JsonElement next) ? next.GetString() : null;
            }
            while (cursor is not null);
            Assert.IsNotEmpty(keys, method);
            Assert.HasCount(keys.Count, keys.ToHashSet(StringComparer.Ordinal), method);
            _ = await client.ErrorAsync(method, """{"cursor":"no cursor"}""", -32602);
            _ = await client.ErrorAsync(method, """{"cursor":7}""", -32602);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(60_000)]
    [Requirement("FR-AIS-111")]
    [Requirement("FR-AIS-101")]
    public async Task EveryTool_AnswersWithTheStructureOfItsSchema(bool isHttp)
    {
        using var folder = new TestTempDirectory();
        // A deck of the default template is 105 kB as code, more than the default budget of a result.
        var options = new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path], Tools = new ToolsetOptions { MaxResultTokens = 100_000 } };
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp, options);
        await using McpTestClient client = await host.ConnectAsync();
        var schemas = (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray()
            .ToDictionary(static tool => tool.GetProperty("name").GetString()!, static tool => (Input: tool.GetProperty("inputSchema"), Output: tool.GetProperty("outputSchema")), StringComparer.Ordinal);
        var called = new HashSet<string>(StringComparer.Ordinal);
        string deck = (await UseAsync("create_presentation", """{"name":"Plan"}""")).GetProperty("deck").GetString()!;
        _ = await UseAsync("apply_operations", Of("""
            "ops":[{"op":"addSlide","layout":{"hint":"title"},"placeholders":{"title":"Plan 2027","subtitle":"Draft"}},
                   {"op":"addSlide","layout":{"hint":"bullets"},"placeholders":{"title":"Goals","body":"Grow in the North\nLearn faster"}}]
            """));
        _ = await UseAsync("describe_presentation", Of("\"detail\":\"layout\""));
        _ = await UseAsync("describe_slide", Of("\"slide\":\"slide#2\""));
        _ = await UseAsync("describe_template", Of());
        JsonElement match = (await UseAsync("find_text", Of("\"query\":\"Goals\""))).GetProperty("matches")[0];
        string run = match.GetProperty("ref").GetString()!;
        string shape = run[..run.IndexOf("/text", StringComparison.Ordinal)];
        _ = await UseAsync("explain_text_layout", Of("\"target\":\"" + shape + "\""));
        _ = await UseAsync("measure_text", Of("\"target\":\"" + shape + "\""));
        _ = await UseAsync("explain_formatting", Of("\"target\":\"" + shape + "/text/para:0/run:0\""));
        _ = await UseAsync("render_slide", Of("\"slide\":\"slide#1\",\"maxLongEdge\":200"));
        _ = await UseAsync("render_contact_sheet", Of());
        _ = await UseAsync("lint_presentation", Of());
        _ = await UseAsync("undo", Of("\"steps\":1"));
        _ = await UseAsync("get_schema", """{"name":"operations/setText"}""");
        _ = await UseAsync("inspect_document", Of());
        _ = await UseAsync("scan_security", Of());
        _ = await UseAsync("check_accessibility", Of());
        _ = await UseAsync("check_brand_kit", Of("\"kit\":{\"allowedFonts\":[\"Aptos\"]}"));
        _ = await UseAsync("derive_brand_kit", Of());
        string built = (await UseAsync("build_from_outline", """{"outline":{"title":"Plan","slides":[{"kind":"title","title":"Plan"}]}}""")).GetProperty("deck").GetString()!;
        _ = await UseAsync("export_presentation", "{\"deck\":\"" + built + "\",\"format\":\"pdf\",\"output\":{\"target\":\"plan.pdf\"}}");
        _ = await UseAsync("save_presentation", "{\"deck\":\"" + built + "\",\"path\":\"plan.pptx\"}");
        _ = await UseAsync("open_presentation", """{"path":"plan.pptx"}""");
        Assert.AreEqual(3, (await UseAsync("list_open_presentations", "{}")).GetProperty("decks").GetArrayLength());
        _ = await UseAsync("close_presentation", Of());

        // The tools of the enhancements (spec 40 section 12).
        string other = (await UseAsync("create_presentation", """{"name":"Other"}""")).GetProperty("deck").GetString()!;
        deck = (await UseAsync("create_presentation", """{"name":"Third"}""")).GetProperty("deck").GetString()!;
        _ = await UseAsync("apply_operations", Of("\"ops\":[{\"op\":\"addSlide\",\"layout\":{\"hint\":\"title\"},\"placeholders\":{\"title\":\"Plan\"}}]"));
        _ = await UseAsync("diff_decks", "{\"before\":\"" + deck + "\",\"after\":\"" + other + "\"}");
        _ = await UseAsync("merge_decks", "{\"base\":\"" + deck + "\",\"ours\":\"" + deck + "\",\"theirs\":\"" + deck + "\"}");
        _ = await UseAsync("extract_binding_schema", Of());
        _ = await UseAsync("bind_template", Of("\"data\":{}"));
        _ = await UseAsync("import_markdown", """{"markdown":"# Plan"}""");
        _ = await UseAsync("pseudo_localize", Of());
        _ = await UseAsync("preview_reflow", Of("\"size\":\"screen4x3\",\"mode\":\"fit\""));
        JsonElement document = await UseAsync("export_deck_as_code", Of());
        _ = await UseAsync("import_deck_as_code", "{\"document\":" + document.GetRawText() + "}");
        _ = await UseAsync("export_xliff", Of("\"language\":\"de-DE\""));
        _ = await UseAsync("estimate_rehearsal", Of());
        _ = await UseAsync("read_provenance", Of());
        _ = await UseAsync("sanitize_document", Of("\"categories\":[\"speakerNotes\"]"));

        _ = await UseAsync("describe_import_source", """{"source":{"dataUri":"data:text/csv,Region%2CSales%0ANorth%2C12"}}""");

        // A session of the server records no operation log, so this one answers with an error.
        Assert.IsTrue(McpTestClient.IsError(await client.CallAsync("export_operation_log", Of())));
        _ = called.Add("export_operation_log");

        // A tool that this test does not know yet makes it fail, so that no tool stays without a call.
        CollectionAssert.AreEquivalent(schemas.Keys.ToArray(), called.ToArray());

        string Of(string members = "")
        {
            return "{\"deck\":\"" + deck + "\"" + (members.Length == 0 ? string.Empty : "," + members) + "}";
        }

        async Task<JsonElement> UseAsync(string tool, string arguments)
        {
            Schemas.AssertValid(schemas[tool].Input, JsonElement.Parse(arguments), tool + ", arguments");
            JsonElement result = await client.CallAsync(tool, arguments);
            Assert.IsFalse(McpTestClient.IsError(result), tool + ": " + result);
            Assert.AreEqual("complete", McpTestClient.TypeOf(result), tool);
            JsonElement content = result.GetProperty("structuredContent");
            Schemas.AssertValid(schemas[tool].Output, content, tool);
            Assert.IsTrue(JsonElement.DeepEquals(content, JsonElement.Parse(McpTestClient.TextOf(result), new JsonDocumentOptions { MaxDepth = 1024 })), tool + ": the text form says the same.");
            _ = called.Add(tool);
            return content;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-118")]
    public async Task Mistakes_OfTheModelAreResults_AndThoseOfTheClientAreErrors(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync();
        _ = await McpTestHost.BuildAsync(client);
        foreach ((string tool, string arguments) in new[]
        {
            ("describe_slide", """{"slide":"slide#99"}"""),
            ("describe_slide", "{}"),
            ("describe_presentation", """{"deck":"deck-00000000000000000000000000000000"}"""),
            ("describe_presentation", """{"detail":"everything"}"""),
            ("open_presentation", """{"path":"plan.pptx"}"""),
        })
        {
            JsonElement result = await client.CallAsync(tool, arguments);
            Assert.StartsWith("PS", McpTestClient.CodeOf(result)!, result.ToString());
            Assert.IsFalse(result.TryGetProperty("structuredContent", out _), tool + ": an error does not have the form of the output schema.");
            JsonElement error = JsonElement.Parse(McpTestClient.TextOf(result)).GetProperty("error");
            Assert.IsGreaterThan(0, error.GetProperty("message").GetString()!.Length);
        }

        // A batch that was refused has the form of every batch, so a model finds each of its errors in one place.
        JsonElement refused = await client.CallAsync("apply_operations", """{"ops":[{"op":"noSuchOperation"}]}""");
        Assert.IsTrue(McpTestClient.IsError(refused), refused.ToString());
        Assert.StartsWith("PS", refused.GetProperty("structuredContent").GetProperty("errors")[0].GetProperty("code").GetString()!, refused.ToString());

        foreach ((string method, string parameters) in new[]
        {
            ("tools/call", """{"name":"no_such_tool"}"""),
            ("tools/call", """{"name":"undo","arguments":[]}"""),
            ("resources/read", """{"uri":"powersharp://schemas/none"}"""),
            ("resources/read", """{"uri":"powersharp://decks/deck-00000000000000000000000000000000/view"}"""),
            ("prompts/get", """{"name":"no_such_prompt"}"""),
            ("prompts/get", """{"name":"translate_deck"}"""),
        })
        {
            _ = await client.ErrorAsync(method, parameters, -32602);
        }

        Assert.AreEqual(2, await McpTestHost.SlidesAsync(client));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-AIS-112")]
    public async Task Resources_AreReadByTheLinksOfTheTools(bool isHttp)
    {
        using var folder = new TestTempDirectory();
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp, new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        await using McpTestClient client = await host.ConnectAsync();
        string deck = await McpTestHost.BuildAsync(client);

        JsonElement view = await ReadAsync("powersharp://decks/" + deck + "/view", "application/json", "private");
        Assert.AreEqual(2, JsonElement.Parse(view.GetProperty("text").GetString()!).GetProperty("deck").GetProperty("slides").GetArrayLength());
        _ = await ReadAsync("powersharp://decks/" + deck + "/view?detail=outline", "application/json", "private");
        _ = await ReadAsync("powersharp://schemas/operations/setText", "application/schema+json", "public");

        JsonElement picture = await ReadAsync(LinkOf(await client.CallAsync("render_slide", """{"slide":"slide#2","maxLongEdge":200}""")), "image/png", "private");
        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, picture.GetProperty("blob").GetBytesFromBase64()[..4]);
        JsonElement file = await ReadAsync(LinkOf(await client.CallAsync("export_presentation", """{"format":"pdf","output":{"target":"plan.pdf"}}""")), "application/pdf", "private");
        CollectionAssert.AreEqual(await File.ReadAllBytesAsync(folder.GetPath("plan.pdf")), file.GetProperty("blob").GetBytesFromBase64());

        async Task<JsonElement> ReadAsync(string uri, string mediaType, string scope)
        {
            JsonElement result = await client.RequestAsync("resources/read", new JsonObject { ["uri"] = uri }.ToJsonString());
            Assert.AreEqual("complete", McpTestClient.TypeOf(result));
            AssertCache(result, scope);
            JsonElement content = result.GetProperty("contents").EnumerateArray().Single();
            Assert.AreEqual(uri, content.GetProperty("uri").GetString());
            Assert.AreEqual(mediaType, content.GetProperty("mimeType").GetString());
            return content;
        }

        static string LinkOf(JsonElement result)
        {
            Assert.IsFalse(McpTestClient.IsError(result), result.ToString());
            return result.GetProperty("content").EnumerateArray().Single(static item => item.GetProperty("type").ValueEquals("resource_link")).GetProperty("uri").GetString()!;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task EveryPrompt_IsRenderedWithItsArguments(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync();
        JsonElement prompts = (await client.RequestAsync("prompts/list")).GetProperty("prompts");
        Assert.AreEqual(4, prompts.GetArrayLength());
        foreach (JsonElement prompt in prompts.EnumerateArray())
        {
            var arguments = new JsonObject();
            foreach (JsonElement argument in prompt.GetProperty("arguments").EnumerateArray())
            {
                arguments[argument.GetProperty("name").GetString()!] = "value-" + arguments.Count.ToString(CultureInfo.InvariantCulture);
            }

            JsonElement result = await client.RequestAsync("prompts/get", new JsonObject { ["name"] = prompt.GetProperty("name").GetString(), ["arguments"] = arguments }.ToJsonString());
            Assert.AreEqual("complete", McpTestClient.TypeOf(result));
            JsonElement message = result.GetProperty("messages").EnumerateArray().Single();
            Assert.AreEqual("user", message.GetProperty("role").GetString());
            string text = message.GetProperty("content").GetProperty("text").GetString()!;
            for (int i = 0; i < arguments.Count; i++)
            {
                Assert.Contains("value-" + i.ToString(CultureInfo.InvariantCulture), text);
            }
        }
    }

    private static JsonObject Meta(JsonObject message)
    {
        return message["params"]!["_meta"]!.AsObject();
    }

    private static IEnumerable<string?> Texts(JsonElement array)
    {
        return array.EnumerateArray().Select(static item => item.GetString());
    }

    private static void AssertCache(JsonElement result, string? scope = null)
    {
        Assert.IsGreaterThanOrEqualTo(0, result.GetProperty("ttlMs").GetInt64());
        string? found = result.GetProperty("cacheScope").GetString();
        Assert.Contains(found, (string?[])["public", "private"]);
        Assert.AreEqual(scope ?? found, found);
    }
}
