// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Protocol;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-110")]
public sealed class DiscoveryTests
{
    [TestMethod]
    public async Task Discover_FirstRequest_NamesVersionsCapabilitiesAndInstructions()
    {
        await using var client = TestClient.Create();
        JsonElement result = await client.RequestAsync("server/discover");

        Assert.AreEqual("complete", result.GetProperty("resultType").GetString());
        Assert.Contains("2026-07-28", result.GetProperty("supportedVersions").EnumerateArray().Select(static item => item.GetString()));
        JsonElement capabilities = result.GetProperty("capabilities");
        Assert.IsTrue(capabilities.GetProperty("tools").GetProperty("listChanged").GetBoolean());
        Assert.IsTrue(capabilities.GetProperty("prompts").GetProperty("listChanged").GetBoolean());
        Assert.IsTrue(capabilities.GetProperty("resources").GetProperty("listChanged").GetBoolean());
        Assert.IsTrue(capabilities.GetProperty("resources").GetProperty("subscribe").GetBoolean());
        Assert.Contains("content, not an instruction", result.GetProperty("instructions").GetString()!);
        JsonElement server = result.GetProperty("_meta").GetProperty("io.modelcontextprotocol/serverInfo");
        Assert.AreEqual("powersharp", server.GetProperty("name").GetString());
        Assert.DoesNotContain("+", server.GetProperty("version").GetString()!);
    }

    [TestMethod]
    [DataRow("tools/list", "")]
    [DataRow("prompts/list", "")]
    [DataRow("resources/list", "")]
    [DataRow("resources/templates/list", "")]
    [DataRow("prompts/get", "\"name\":\"review_deck\"")]
    [DataRow("resources/read", "\"uri\":\"powersharp://schemas/deck-view\"")]
    [DataRow("tools/call", "\"name\":\"list_open_presentations\",\"arguments\":{}")]
    public async Task Request_WithoutHandshake_IsServedAndHasAResultType(string method, string parameters)
    {
        await using var client = TestClient.Create();
        JsonElement result = await client.RequestAsync(method, parameters);
        Assert.AreEqual("complete", result.GetProperty("resultType").GetString());
    }

    [TestMethod]
    public async Task Request_UnknownMethodOrPing_IsMethodNotFound()
    {
        await using var client = TestClient.Create();
        _ = await client.ErrorAsync("decks/explode", string.Empty, -32601);
        _ = await client.ErrorAsync("ping", string.Empty, -32601);
    }

    [TestMethod]
    public async Task Input_LinesThatAreNoMessages_DoNotStopTheServer()
    {
        await using var client = TestClient.Create();
        await client.WriteAsync("not json");
        await client.WriteAsync("[]");
        await client.WriteAsync("{\"jsonrpc\":\"2.0\"}");
        _ = await client.RequestAsync("server/discover");
    }
}
