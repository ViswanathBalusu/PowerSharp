// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Ai.Tests;
using PowerSharp.Mcp.Client;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Sandbox;
using PowerSharp.Mcp.Server;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-111")]
public sealed class ToolHandlerTests
{
    [TestMethod]
    [Requirement("FR-AIS-090")]
    public async Task List_EveryTool_HasSchemasTitleAndAnnotations()
    {
        await using var client = TestClient.Create();
        JsonElement tools = (await client.RequestAsync("tools/list")).GetProperty("tools");
        Assert.AreEqual(40, tools.GetArrayLength());
        foreach (JsonElement tool in tools.EnumerateArray())
        {
            string name = tool.GetProperty("name").GetString()!;
            Assert.IsTrue(tool.GetProperty("inputSchema").GetProperty("type").ValueEquals("object"), name);
            Assert.IsTrue(tool.GetProperty("outputSchema").GetProperty("type").ValueEquals("object"), name);
            Assert.AreEqual(tool.GetProperty("title").GetString(), tool.GetProperty("annotations").GetProperty("title").GetString(), name);
            Assert.IsFalse(tool.GetProperty("annotations").GetProperty("openWorldHint").GetBoolean(), name);
            Assert.StartsWith("data:image/svg+xml;base64,", tool.GetProperty("icons")[0].GetProperty("src").GetString()!);
        }
    }

    [TestMethod]
    public async Task Call_ToolsOverTheWire_ReturnStructuredContentOfTheOutputSchema()
    {
        await using var client = TestClient.Create();
        var schemas = (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray()
            .ToDictionary(static tool => tool.GetProperty("name").GetString()!, static tool => tool.GetProperty("outputSchema"));
        string deck = await client.BuildAsync();
        (string Tool, string Arguments)[] calls =
        [
            ("list_open_presentations", "{}"),
            ("create_presentation", """{"name":"Second"}"""),
            ("describe_presentation", "{\"deck\":\"" + deck + "\"}"),
            ("describe_slide", "{\"deck\":\"" + deck + "\",\"slide\":\"slide#1\"}"),
            ("describe_template", "{\"deck\":\"" + deck + "\"}"),
            ("find_text", "{\"deck\":\"" + deck + "\",\"query\":\"Goals\"}"),
            ("lint_presentation", "{\"deck\":\"" + deck + "\"}"),
            ("apply_operations", "{\"deck\":\"" + deck + "\",\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"slide#2\"]}]}"),
            ("undo", "{\"deck\":\"" + deck + "\"}"),
            ("get_schema", "{\"name\":\"operations/setText\"}"),
            ("render_slide", "{\"deck\":\"" + deck + "\",\"slide\":\"slide#1\",\"maxLongEdge\":200}"),
            ("close_presentation", "{\"deck\":\"" + deck + "\"}"),
        ];
        foreach ((string tool, string arguments) in calls)
        {
            JsonElement result = await client.CallAsync(tool, arguments);
            JsonElement content = result.GetProperty("structuredContent");
            Schemas.AssertValid(schemas[tool], content, tool);
            Assert.IsTrue(JsonElement.DeepEquals(content, JsonElement.Parse(TestClient.TextOf(result), new JsonDocumentOptions { MaxDepth = 1024 })), tool + ": the text form says the same.");
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-112")]
    public async Task Call_RenderSlide_ReturnsAnImageAndALinkToIt()
    {
        await using var client = TestClient.Create();
        string deck = await client.BuildAsync();
        JsonElement content = (await client.CallAsync("render_slide", """{"slide":"slide#2","maxLongEdge":200}""")).GetProperty("content");
        Assert.AreEqual("image", content[0].GetProperty("type").GetString());
        Assert.AreEqual("image/png", content[0].GetProperty("mimeType").GetString());
        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, content[0].GetProperty("data").GetBytesFromBase64()[..4]);
        JsonElement link = content[2];
        Assert.AreEqual("resource_link", link.GetProperty("type").GetString());
        Assert.StartsWith("powersharp://decks/" + deck + "/slides/", link.GetProperty("uri").GetString()!);
        _ = await client.RequestAsync("resources/read", "\"uri\":\"" + link.GetProperty("uri").GetString() + "\"");
    }

    [TestMethod]
    [Requirement("FR-AIS-112")]
    public async Task Call_ViewThatDoesNotFit_LinksToTheWholeView()
    {
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { MaxResultTokens = 400 } });
        string deck = await client.BuildAsync();
        JsonElement result = await client.CallAsync("describe_presentation");
        Assert.IsTrue(result.GetProperty("structuredContent").GetProperty("truncated").GetBoolean());
        JsonElement link = result.GetProperty("content").EnumerateArray().Last();
        Assert.AreEqual("powersharp://decks/" + deck + "/view", link.GetProperty("uri").GetString());
    }

    [TestMethod]
    public void List_SmallPages_GiveEveryToolOnce()
    {
        var handler = new ToolHandler(new ToolsetOptions(), new SandboxProvider([], null, false), new SessionLimits(Timeout.InfiniteTimeSpan, TimeProvider.System), null, new RequestStateProtector(TimeProvider.System), new PowerSharp.Mcp.Client.ProposalStore(TimeProvider.System), new ModelSource(null, []));
        using var session = new PresentationSession();
        var names = new List<string>();
        string? cursor = null;
        int pages = 0;
        do
        {
            McpPage<McpTool> page = handler.List(session, cursor, pageSize: 7);
            names.AddRange(page.Items.Select(static item => item.Name));
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null);
        Assert.AreEqual(6, pages);
        CollectionAssert.AreEqual(handler.List(session, null).Items.Select(static item => item.Name).ToArray(), names);
    }

    [TestMethod]
    [DataRow("x")]
    [DataRow("LTE")]
    [DataRow("OTk5")]
    [DataRow("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [DataRow("")]
    public async Task List_WrongCursor_IsInvalidParams(string cursor)
    {
        await using var client = TestClient.Create();
        _ = await client.ErrorAsync("tools/list", "\"cursor\":\"" + cursor + "\"", -32602);
    }

    [TestMethod]
    public async Task Tools_OfTheHost_AreListedAndCalled()
    {
        AIFunction add = AIFunctionFactory.Create(static (int a, int b) => a + b, "add", "Adds two numbers.");
        AIFunction broken = AIFunctionFactory.Create(static string () => throw new InvalidOperationException("C:\\secret"), "broken", "Fails.");
        string? id = null;
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions
        {
            Tools = new ToolsetOptions { AdditionalTools = [add, broken], Include = ["add", "broken", "list_open_presentations"], UnexpectedError = (_, correlation) => id = correlation },
        });
        JsonElement tools = (await client.RequestAsync("tools/list")).GetProperty("tools");
        CollectionAssert.AreEqual(
            (string?[])["list_open_presentations", "add", "broken"], tools.EnumerateArray().Select(static item => item.GetProperty("name").GetString()).ToArray());
        Assert.IsFalse(tools[1].TryGetProperty("outputSchema", out _), "A number is no structured content.");

        JsonElement result = await client.CallAsync("add", """{"a":2,"b":3}""");
        Assert.AreEqual("5", TestClient.TextOf(result));
        Assert.IsFalse(result.TryGetProperty("structuredContent", out _));

        JsonElement error = await client.FailAsync("broken", "{}", "PSA3809");
        Assert.AreEqual(id, error.GetProperty("correlationId").GetString());
        Assert.DoesNotContain("secret", error.ToString());
    }

    [TestMethod]
    public async Task List_ReadOnlyServer_OffersNothingThatWrites()
    {
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { ReadOnly = true } });
        string?[] names = [.. (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray().Select(static item => item.GetProperty("name").GetString())];
        Assert.DoesNotContain("save_presentation", names);
        Assert.DoesNotContain("apply_operations", names);
        Assert.Contains("open_presentation", names);
    }
}
