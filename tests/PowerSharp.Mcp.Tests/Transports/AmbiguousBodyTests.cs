// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Transports;

/// <summary>Bodies that two readers can understand differently: what is checked must be what runs.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-AIS-125")]
[Requirement("FR-AIS-129")]
public sealed class AmbiguousBodyTests
{
    private const string Create = """{"name":"Taken"}""";

    [TestMethod]
    [DataRow("""{"jsonrpc":"2.0","id":1,"method":"ping","Method":"tools/call","params":{"name":"create_presentation","arguments":{}}}""")]
    [DataRow("""{"jsonrpc":"2.0","id":1,"Method":"tools/call","method":"ping","params":{"name":"create_presentation","arguments":{}}}""")]
    [DataRow("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"list_open_presentations","arguments":{}},"Params":{"name":"create_presentation","arguments":{}}}""")]
    [DataRow("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"list_open_presentations","Name":"create_presentation","arguments":{}}}""")]
    [DataRow("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"NAME":"create_presentation","name":"list_open_presentations","arguments":{}}}""")]
    [DataRow("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"list_open_presentations","na\u006De":"create_presentation","arguments":{}}}""")]
    public async Task LegacyBody_WithTwoReadings_RunsNoTool(string body)
    {
        using var issuer = new TestIssuer();
        await using HttpTestServer server = await HttpTestServer.StartAsync(http: new McpHttpOptions { Authorization = issuer.Authorization() });
        HttpRequestMessage request = server.Raw(body, issuer.Token(scope: "slides:read"));
        request.Headers.Add("MCP-Protocol-Version", "2025-11-25");
        using HttpResponseMessage response = await server.Http.SendAsync(request);
        string answer = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(0, await DecksAsync(server, issuer), answer);
        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode, answer);
    }

    [TestMethod]
    [DataRow("\"name\":\"list_open_presentations\",\"Name\":\"create_presentation\",\"arguments\":{}")]
    [DataRow("\"Name\":\"create_presentation\",\"name\":\"list_open_presentations\",\"arguments\":{}")]
    [DataRow("\"name\":\"list_open_presentations\",\"arguments\":{},\"Arguments\":{\"name\":\"x\"}")]
    [DataRow("\"name\":\"list_open_presentations\",\"arguments\":{},\"_META\":{}")]
    public async Task Body_WithTwoReadings_RunsNoTool(string parameters)
    {
        using var issuer = new TestIssuer();
        await using HttpTestServer server = await HttpTestServer.StartAsync(http: new McpHttpOptions { Authorization = issuer.Authorization() });
        using HttpResponseMessage response = await server.Http.SendAsync(server.Request("tools/call", parameters, "list_open_presentations", issuer.Token(scope: "slides:read")));
        string answer = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(0, await DecksAsync(server, issuer), answer);
        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode, answer);
    }

    [TestMethod]
    public async Task Arguments_OfATool_MayHaveNamesThatDifferInCase()
    {
        // They are the data of the tool, whose schema decides about them.
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        JsonElement answer = await server.SendAsync(server.Call("create_presentation", """{"name":"a","Name":"b"}"""), HttpStatusCode.OK);
        Assert.Contains("PSA38", answer.ToString());
        _ = await server.UseAsync("create_presentation", Create);
    }

    [TestMethod]
    [DataRow("Mcp-Method", "ping")]
    [DataRow("Mcp-Name", "list_open_presentations")]
    [DataRow("Mcp-Name", "=?base64?!!?=")]
    public async Task LegacyHeader_ThatDiffersFromTheBody_IsRefused(string header, string value)
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        const string Body = """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"create_presentation","arguments":{}}}""";
        HttpRequestMessage wrong = server.Raw(Body);
        wrong.Headers.Add("MCP-Protocol-Version", "2025-11-25");
        wrong.Headers.Add(header, value);
        Assert.AreEqual(-32020, (await server.SendAsync(wrong, HttpStatusCode.BadRequest)).GetProperty("error").GetProperty("code").GetInt32());

        HttpRequestMessage right = server.Raw(Body);
        right.Headers.Add("MCP-Protocol-Version", "2025-11-25");
        right.Headers.Add("Mcp-Method", "tools/call");
        right.Headers.Add("Mcp-Name", "create_presentation");
        _ = await server.SendAsync(right, HttpStatusCode.OK);
    }

    [TestMethod]
    [DataRow("""{"jsonrpc":"2.0","id":1,"method":"\ud800"}""")]
    [DataRow("""{"jsonrpc":"2.0","id":"\udc00","method":"ping"}""")]
    [DataRow("""{"jsonrpc":"2.0","id":1,"method":"ping","\ud800":1}""")]
    [DataRow("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"create_presentation","arguments":{"name":"\ud800"}}}""")]
    public async Task Body_WithHalfACharacter_IsRefused(string body)
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        Assert.AreEqual(-32700, (await server.SendAsync(server.Raw(body), HttpStatusCode.BadRequest)).GetProperty("error").GetProperty("code").GetInt32());
    }

    private static async Task<int> DecksAsync(HttpTestServer server, TestIssuer issuer)
    {
        return (await server.UseAsync("list_open_presentations", token: issuer.Token())).GetProperty("decks").GetArrayLength();
    }
}
