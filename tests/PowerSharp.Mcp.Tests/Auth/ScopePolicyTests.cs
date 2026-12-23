// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Auth;

[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-AIS-125")]
public sealed class ScopePolicyTests
{
    private static readonly string[] s_scopes = ["slides:read", "slides:write", "slides:export", "Slides:Read"];

    [TestMethod]
    [DataRow("open_presentation", "slides:read")]
    [DataRow("describe_presentation", "slides:read")]
    [DataRow("render_slide", "slides:read")]
    [DataRow("apply_operations", "slides:write")]
    [DataRow("create_presentation", "slides:write")]
    [DataRow("undo", "slides:write")]
    [DataRow("mine", "slides:write")]
    [DataRow("no_such_tool", "slides:write")]
    [DataRow("save_presentation", "slides:export")]
    public async Task Tool_NeedsTheScopeOfItsGroup(string tool, string needed)
    {
        using var issuer = new TestIssuer();
        await using HttpTestServer server = await StartAsync(issuer);
        string others = string.Join(' ', s_scopes.Where(scope => scope != needed));
        using HttpResponseMessage response = await server.Http.SendAsync(server.Call(tool, "{}", issuer.Token(scope: others)));
        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.StartsWith("Bearer error=\"insufficient_scope\", scope=\"" + needed + "\", resource_metadata=", response.Headers.WwwAuthenticate.Single().ToString());

        // With the scope the call gets to the tool, which may still find fault with its arguments.
        using HttpResponseMessage allowed = await server.Http.SendAsync(server.Call(tool, "{}", issuer.Token(scope: needed)));
        Assert.AreEqual(HttpStatusCode.OK, allowed.StatusCode);
    }

    [TestMethod]
    public async Task Method_ThatReads_NeedsTheReadScope()
    {
        using var issuer = new TestIssuer();
        await using HttpTestServer server = await StartAsync(issuer);
        string token = issuer.Token(scope: "slides:write");
        _ = await server.SendAsync(server.Request("server/discover", token: token), HttpStatusCode.OK);
        _ = await server.SendAsync(server.Request("resources/list", token: token), HttpStatusCode.Forbidden);
        _ = await server.SendAsync(server.Request("subscriptions/listen", "\"notifications\":{}", token: token), HttpStatusCode.Forbidden);
    }

    [TestMethod]
    [Requirement("FR-AIS-117")]
    public async Task CancellingATask_NeedsTheScopeOfItsTool()
    {
        using var issuer = new TestIssuer();
        await using HttpTestServer server = await StartAsync(issuer);
        string outline = "{\"outline\":" + TestClient.Outline.ReplaceLineEndings(" ") + "}";
        string task = (await server.SendAsync(WithTasks(server.Call("build_from_outline", outline, issuer.Token())), HttpStatusCode.OK)).GetProperty("result").GetProperty("taskId").GetString()!;
        HttpRequestMessage Cancel(string id, string scope)
        {
            return WithTasks(server.Request("tasks/cancel", "\"taskId\":\"" + id + "\"", id, issuer.Token(scope: scope)));
        }

        _ = await server.SendAsync(Cancel(task, "slides:read"), HttpStatusCode.Forbidden);
        _ = await server.SendAsync(Cancel(task, "slides:write"), HttpStatusCode.OK);

        // Nothing tells a stranger whether there is such a task.
        Assert.AreEqual(-32602, (await server.SendAsync(Cancel("task-0", "slides:read"), HttpStatusCode.OK)).GetProperty("error").GetProperty("code").GetInt32());
    }

    [TestMethod]
    public async Task Scopes_CanBeRenamedOrLeftOut()
    {
        using var issuer = new TestIssuer();
        var http = new McpHttpOptions { Authorization = issuer.Authorization() with { ReadScope = null, WriteScope = "edit", ExportScope = "edit" } };
        await using HttpTestServer server = await HttpTestServer.StartAsync(http: http);
        _ = await server.SendAsync(server.Request("tools/list", token: issuer.Token(scope: "")), HttpStatusCode.OK);
        _ = await server.SendAsync(server.Call("create_presentation", token: issuer.Token(scope: "")), HttpStatusCode.Forbidden);
        _ = await server.UseAsync("create_presentation", token: issuer.Token(scope: "edit"));
    }

    [TestMethod]
    [Requirement("FR-AIS-132")]
    public async Task Principals_SeeOnlyTheirOwnDecks()
    {
        using var issuer = new TestIssuer();
        await using HttpTestServer server = await StartAsync(issuer);
        string deck = (await server.UseAsync("create_presentation", token: issuer.Token("ann"))).GetProperty("deck").GetString()!;
        JsonElement stranger = await server.SendAsync(server.Call("describe_presentation", "{\"deck\":\"" + deck + "\"}", issuer.Token("bob")), HttpStatusCode.OK);
        Assert.IsTrue(stranger.GetProperty("result").GetProperty("isError").GetBoolean());
        Assert.Contains("PSA4010", stranger.ToString());
        Assert.AreEqual(0, (await server.UseAsync("list_open_presentations", token: issuer.Token("bob"))).GetProperty("decks").GetArrayLength());

        // Another token of the same subject finds the deck again.
        Assert.AreEqual(1, (await server.UseAsync("list_open_presentations", token: issuer.Token("ann", "slides:read"))).GetProperty("decks").GetArrayLength());
    }

    private static HttpRequestMessage WithTasks(HttpRequestMessage request)
    {
        string body = request.Content!.ReadAsStringAsync().Result.Replace("Capabilities\":{}", "Capabilities\":{\"extensions\":{\"io.modelcontextprotocol/tasks\":{}}}", StringComparison.Ordinal);
        request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        return request;
    }

    private static Task<HttpTestServer> StartAsync(TestIssuer issuer)
    {
        AIFunction mine = AIFunctionFactory.Create(static () => "done", "mine", "A tool of the host.");
        return HttpTestServer.StartAsync(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { AdditionalTools = [mine] } }, new McpHttpOptions { Authorization = issuer.Authorization() });
    }
}
