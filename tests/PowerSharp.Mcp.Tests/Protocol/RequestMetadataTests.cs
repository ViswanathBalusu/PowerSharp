// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Protocol;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-110")]
public sealed class RequestMetadataTests
{
    private const string Version = "\"io.modelcontextprotocol/protocolVersion\":\"2026-07-28\"";

    [TestMethod]
    [DataRow("{\"jsonrpc\":\"2.0\",\"id\":700,\"method\":\"tools/list\"}")]
    [DataRow("{\"jsonrpc\":\"2.0\",\"id\":700,\"method\":\"tools/list\",\"params\":{}}")]
    [DataRow("{\"jsonrpc\":\"2.0\",\"id\":700,\"method\":\"tools/list\",\"params\":{\"_meta\":{}}}")]
    [DataRow("{\"jsonrpc\":\"2.0\",\"id\":700,\"method\":\"tools/list\",\"params\":{\"_meta\":7}}")]
    [DataRow("{\"jsonrpc\":\"2.0\",\"id\":700,\"method\":\"tools/list\",\"params\":{\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":7}}}")]
    [DataRow("{\"jsonrpc\":\"2.0\",\"id\":700,\"method\":\"tools/list\",\"params\":{\"_meta\":{" + Version + "}}}")]
    [DataRow("{\"jsonrpc\":\"2.0\",\"id\":700,\"method\":\"tools/call\",\"params\":{\"name\":\"create_presentation\"}}")]
    [DataRow("{\"jsonrpc\":\"2.0\",\"id\":700,\"method\":\"ping\"}")]
    public async Task Request_WithoutVersionOrCapabilities_IsInvalidParams(string line)
    {
        await using var client = TestClient.Create();
        await client.WriteAsync(line);
        JsonElement response = await client.ResponseAsync(700);
        Assert.AreEqual(-32602, response.GetProperty("error").GetProperty("code").GetInt32(), response.ToString());

        Assert.AreEqual(0, (await client.UseAsync("list_open_presentations")).GetProperty("decks").GetArrayLength());
    }

    [TestMethod]
    public async Task Request_UnknownVersion_NamesTheSupportedOnes()
    {
        await using var client = TestClient.Create();
        await client.WriteAsync("{\"jsonrpc\":\"2.0\",\"id\":700,\"method\":\"tools/list\",\"params\":{\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":\"2099-01-01\",\"io.modelcontextprotocol/clientCapabilities\":{}}}}");
        JsonElement error = (await client.ResponseAsync(700)).GetProperty("error");
        Assert.AreEqual(-32022, error.GetProperty("code").GetInt32());
        Assert.AreEqual("2099-01-01", error.GetProperty("data").GetProperty("requested").GetString());
        Assert.Contains("2026-07-28", error.GetProperty("data").GetProperty("supported").EnumerateArray().Select(static item => item.GetString()));
    }

    [TestMethod]
    public async Task Request_NeedsACapabilityOfTheClient_NamesIt()
    {
        // No tool of this story asks the client for something, so a fake application does.
        var application = new FakeApplication { Failure = new McpFailureException(McpFailureKind.MissingClientCapability, "This needs elicitation.", "elicitation") };
        await using var server = new FakeServer(application);
        JsonElement response = await server.RequestAsync("tools/call", "\"name\":\"any\",\"arguments\":{}");
        JsonElement error = response.GetProperty("error");
        Assert.AreEqual(-32021, error.GetProperty("code").GetInt32());
        Assert.IsTrue(error.GetProperty("data").GetProperty("requiredCapabilities").TryGetProperty("elicitation", out _), response.ToString());
    }
}
