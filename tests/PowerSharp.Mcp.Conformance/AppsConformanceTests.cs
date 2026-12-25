// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Conformance;

/// <summary>What a host with MCP Apps 2026-01-26 relies on, and what a host without it must not notice, over both transports (T39.23.03).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-AIS-006")]
[Requirement("FR-AIS-230")]
[Requirement("FR-AIS-231")]
public sealed class AppsConformanceTests
{
    private const string Extension = "io.modelcontextprotocol/ui";
    private const string MediaType = "text/html;profile=mcp-app";

    [TestMethod]
    [DataRow(false, null)]
    [DataRow(true, null)]
    [DataRow(false, "2025-11-25")]
    [DataRow(true, "2025-11-25")]
    public async Task Extension_IsDeclared(bool isHttp, string? legacyRevision)
    {
        await using McpTestHost host = await StartAsync(isHttp, legacyRevision);
        await using McpTestClient client = await host.ConnectAsync(new McpTestFeatures { LegacyRevision = legacyRevision });
        JsonElement said = legacyRevision is null ? await client.RequestAsync("server/discover") : client.Handshake;
        JsonElement extension = said.GetProperty("capabilities").GetProperty("extensions").GetProperty(Extension);
        Assert.AreEqual(MediaType, extension.GetProperty("mimeTypes").EnumerateArray().Single().GetString());
    }

    [TestMethod]
    [DataRow(false, null)]
    [DataRow(true, null)]
    [DataRow(false, "2025-11-25")]
    [DataRow(true, "2025-11-25")]
    public async Task EveryViewOfATool_IsAListedDocumentThatCanBeRead(bool isHttp, string? legacyRevision)
    {
        await using McpTestHost host = await StartAsync(isHttp, legacyRevision);
        await using McpTestClient client = await host.ConnectAsync(new McpTestFeatures { LegacyRevision = legacyRevision });
        var views = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement tool in await ListAsync(client, "tools/list", "tools"))
        {
            if (tool.TryGetProperty("_meta", out JsonElement meta) && meta.TryGetProperty("ui", out JsonElement ui))
            {
                _ = views.Add(ui.GetProperty("resourceUri").GetString()!);

                // A tool that only a viewer sees would be hidden from the model.
                Assert.IsTrue(!ui.TryGetProperty("visibility", out JsonElement visibility) || visibility.EnumerateArray().Any(static item => item.ValueEquals("model")), tool.ToString());
            }
        }

        Assert.IsNotEmpty(views);
        JsonElement[] resources = await ListAsync(client, "resources/list", "resources");
        foreach (string view in views)
        {
            Assert.StartsWith("ui://", view);
            JsonElement listed = resources.Single(resource => resource.GetProperty("uri").ValueEquals(view));
            Assert.AreEqual(MediaType, listed.GetProperty("mimeType").GetString());
            JsonElement content = (await client.RequestAsync("resources/read", new JsonObject { ["uri"] = view }.ToJsonString())).GetProperty("contents").EnumerateArray().Single();
            Assert.AreEqual(MediaType, content.GetProperty("mimeType").GetString());
            Assert.StartsWith("<!doctype html>", content.GetProperty("text").GetString()!);
            foreach (JsonElement item in new[] { listed, content })
            {
                JsonElement ui = item.GetProperty("_meta").GetProperty("ui");
                Assert.IsFalse(ui.TryGetProperty("permissions", out _), "The viewer asks for no permission of the device.");
                foreach (JsonProperty domains in ui.GetProperty("csp").EnumerateObject())
                {
                    Assert.AreEqual(0, domains.Value.GetArrayLength(), domains.Name);
                }
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Results_AreCompleteForAHostWithoutTheExtension(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient plain = await host.ConnectAsync();
        await using McpTestClient apps = await host.ConnectAsync(new McpTestFeatures { Apps = true });
        string deck = await McpTestHost.BuildAsync(plain);
        foreach ((string tool, string more) in new[] { ("describe_presentation", string.Empty), ("describe_slide", ",\"slide\":\"slide#1\""), ("render_slide", ",\"slide\":\"slide#1\",\"maxLongEdge\":200"), ("render_contact_sheet", string.Empty), ("lint_presentation", string.Empty) })
        {
            string call = "{\"name\":\"" + tool + "\",\"arguments\":{\"deck\":\"" + deck + "\"" + more + "}}";
            JsonElement expected = await plain.RequestAsync("tools/call", call);
            Assert.AreEqual(expected.GetRawText(), (await apps.RequestAsync("tools/call", call)).GetRawText(), tool);
            JsonElement structured = expected.GetProperty("structuredContent");
            Assert.AreEqual(JsonValueKind.Object, structured.ValueKind, tool);
            JsonElement text = expected.GetProperty("content").EnumerateArray().Single(static item => item.GetProperty("type").ValueEquals("text"));
            Assert.IsTrue(JsonElement.DeepEquals(structured, JsonElement.Parse(text.GetProperty("text").GetString()!)), tool);
        }
    }

    private static Task<McpTestHost> StartAsync(bool isHttp, string? legacyRevision)
    {
        return McpTestHost.StartAsync(isHttp, new PowerSharpMcpServerOptions { AcceptLegacyClients = legacyRevision is not null });
    }

    private static async Task<JsonElement[]> ListAsync(McpTestClient client, string method, string member)
    {
        var items = new List<JsonElement>();
        string? cursor = null;
        do
        {
            JsonElement page = await client.RequestAsync(method, cursor is null ? "{}" : new JsonObject { ["cursor"] = cursor }.ToJsonString());
            items.AddRange(page.GetProperty(member).EnumerateArray());
            cursor = page.TryGetProperty("nextCursor", out JsonElement next) ? next.GetString() : null;
        }
        while (cursor is not null);
        return [.. items];
    }
}
