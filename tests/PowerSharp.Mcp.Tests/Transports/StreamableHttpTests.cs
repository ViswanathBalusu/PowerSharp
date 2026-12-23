// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Transports;

[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-AIS-121")]
[Requirement("FR-AIS-129")]
public sealed class StreamableHttpTests
{
    [TestMethod]
    public async Task Requests_AreAnsweredWithJson_AndDecksOutliveThem()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        JsonElement discovered = (await server.SendAsync(server.Request("server/discover"), HttpStatusCode.OK)).GetProperty("result");
        Assert.AreEqual("2026-07-28", discovered.GetProperty("supportedVersions")[0].GetString());

        string deck = (await server.UseAsync("build_from_outline", "{\"outline\":" + TestClient.Outline.ReplaceLineEndings(" ") + "}")).GetProperty("deck").GetString()!;
        JsonElement view = await server.UseAsync("describe_presentation", "{\"deck\":\"" + deck + "\"}");
        Assert.Contains("Goals", view.ToString());

        string uri = "powersharp://deck/" + deck + "/view";
        JsonElement resources = (await server.SendAsync(server.Request("resources/list"), HttpStatusCode.OK)).GetProperty("result").GetProperty("resources");
        uri = resources[0].GetProperty("uri").GetString() ?? uri;
        _ = await server.SendAsync(server.Request("resources/read", "\"uri\":\"" + uri + "\"", uri), HttpStatusCode.OK);
    }

    [TestMethod]
    [DataRow("GET")]
    [DataRow("DELETE")]
    [DataRow("PUT")]
    public async Task OtherVerbs_AreNotAllowed(string verb)
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        using HttpResponseMessage response = await server.Http.SendAsync(new HttpRequestMessage(new HttpMethod(verb), server.Address));
        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.AreEqual("POST", string.Join(',', response.Content.Headers.Allow));
    }

    [TestMethod]
    public async Task Notification_IsAccepted_WithoutABody()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        HttpRequestMessage request = server.Raw("""{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":7}}""");
        request.Headers.Add("MCP-Protocol-Version", "2026-07-28");
        request.Headers.Add("Mcp-Method", "notifications/cancelled");
        JsonElement body = await server.SendAsync(request, HttpStatusCode.Accepted);
        Assert.AreEqual(JsonValueKind.Undefined, body.ValueKind);
    }

    [TestMethod]
    [DataRow("MCP-Protocol-Version", null)]
    [DataRow("MCP-Protocol-Version", "2027-01-01")]
    [DataRow("Mcp-Method", null)]
    [DataRow("Mcp-Method", "tools/list")]
    [DataRow("Mcp-Method", "Tools/Call")]
    [DataRow("Mcp-Name", null)]
    [DataRow("Mcp-Name", "undo")]
    [DataRow("Mcp-Name", "=?base64?!!?=")]
    public async Task Header_MissingOrDifferent_IsAMismatch(string header, string? value)
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        HttpRequestMessage request = server.Call("list_open_presentations");
        Assert.IsTrue(request.Headers.Remove(header));
        if (value is not null)
        {
            request.Headers.Add(header, value);
        }

        JsonElement answer = await server.SendAsync(request, HttpStatusCode.BadRequest);
        Assert.AreEqual(-32020, answer.GetProperty("error").GetProperty("code").GetInt32());
        Assert.AreEqual(1, answer.GetProperty("id").GetInt32());
    }

    [TestMethod]
    public async Task Header_NameInBase64_IsDecoded()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        HttpRequestMessage request = server.Call("list_open_presentations");
        _ = request.Headers.Remove("Mcp-Name");
        request.Headers.Add("Mcp-Name", "=?base64?" + Convert.ToBase64String("list_open_presentations"u8) + "?=");
        _ = await server.SendAsync(request, HttpStatusCode.OK);
    }

    [TestMethod]
    public async Task Method_Unknown_Is404()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        JsonElement answer = await server.SendAsync(server.Request("sampling/createMessage"), HttpStatusCode.NotFound);
        Assert.AreEqual(-32601, answer.GetProperty("error").GetProperty("code").GetInt32());
    }

    [TestMethod]
    [DataRow("https://evil.example.com", HttpStatusCode.Forbidden)]
    [DataRow("null", HttpStatusCode.Forbidden)]
    [DataRow("http://localhost:1", HttpStatusCode.Forbidden)]
    [DataRow("https://app.example.com", HttpStatusCode.OK)]
    public async Task Origin_Unexpected_IsForbidden(string origin, HttpStatusCode expected)
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync(http: new McpHttpOptions { AllowedOrigins = ["https://app.example.com"] });
        HttpRequestMessage request = server.Request("tools/list");
        request.Headers.Add("Origin", origin);
        _ = await server.SendAsync(request, expected);
    }

    [TestMethod]
    [DataRow("evil.example.com")]
    [DataRow("localhost.evil.example.com")]
    [DataRow("127.0.0.1.evil.example.com:80")]
    public async Task Host_Unexpected_IsForbidden(string host)
    {
        // A page that made its own name lead to 127.0.0.1 has the same origin as the server, so only the host gives it away.
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        HttpRequestMessage request = server.Request("tools/list");
        request.Headers.Host = host;
        request.Headers.Add("Origin", "http://" + host);
        _ = await server.SendAsync(request, HttpStatusCode.Forbidden);
    }

    [TestMethod]
    [DataRow("{", -32700)]
    [DataRow("[]", -32600)]
    [DataRow("""{"id":1,"method":"tools/list"}""", -32600)]
    [DataRow("""{"jsonrpc":"2.0","id":{},"method":"tools/list"}""", -32600)]
    [DataRow("""{"jsonrpc":"2.0","id":1,"id":2,"method":"tools/list"}""", -32700)]
    public async Task Body_Malformed_IsRefused(string body, int code)
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        HttpRequestMessage request = server.Raw(body);
        request.Headers.Add("MCP-Protocol-Version", "2026-07-28");
        request.Headers.Add("Mcp-Method", "tools/list");
        JsonElement answer = await server.SendAsync(request, HttpStatusCode.BadRequest);
        Assert.AreEqual(code, answer.GetProperty("error").GetProperty("code").GetInt32());
    }

    [TestMethod]
    public async Task Body_OfAnotherKindOrTooLarge_IsRefused()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        HttpRequestMessage text = server.Request("tools/list");
        text.Content = new StringContent("{}", Encoding.UTF8, "text/plain");
        _ = await server.SendAsync(text, HttpStatusCode.UnsupportedMediaType);

        HttpRequestMessage jsonOnly = server.Request("tools/list");
        jsonOnly.Headers.Accept.Clear();
        jsonOnly.Headers.Accept.ParseAdd("application/json");
        _ = await server.SendAsync(jsonOnly, HttpStatusCode.NotAcceptable);

        // Without a length, so that the server has to count.
        long limit = new ToolsetOptions().RequestLimits.MaxRequestBytes + (64 * 1024);
        HttpRequestMessage large = server.Request("tools/list");
        large.Content = new StreamContent(new MemoryStream(new byte[limit + 1]));
        large.Content.Headers.ContentType = new("application/json");
        large.Headers.TransferEncodingChunked = true;
        _ = await server.SendAsync(large, HttpStatusCode.RequestEntityTooLarge);
    }

    [TestMethod]
    [Requirement("FR-AIS-221")]
    public async Task Subscription_IsAStream_ThatProxiesDoNotHoldBack()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        string deck = (await server.UseAsync("build_from_outline", "{\"outline\":" + TestClient.Outline.ReplaceLineEndings(" ") + "}")).GetProperty("deck").GetString()!;
        using HttpResponseMessage response = await server.Http.SendAsync(
            server.Request("subscriptions/listen", "\"notifications\":{\"resourcesListChanged\":true}"), HttpCompletionOption.ResponseHeadersRead);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("text/event-stream", response.Content.Headers.ContentType!.MediaType);
        Assert.AreEqual("no", response.Headers.GetValues("X-Accel-Buffering").Single());
        HttpTestServer.AssertNoSession(response);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
        Assert.AreEqual("notifications/subscriptions/acknowledged", (await HttpTestServer.ReadEventAsync(reader)).GetProperty("method").GetString());
        _ = await server.UseAsync("close_presentation", "{\"deck\":\"" + deck + "\"}");
        Assert.AreEqual("notifications/resources/list_changed", (await HttpTestServer.ReadEventAsync(reader)).GetProperty("method").GetString());
    }

    [TestMethod]
    [Requirement("FR-AIS-116")]
    public async Task Client_ThatClosesTheResponse_CancelsTheCall()
    {
        var started = new TaskCompletionSource();
        var stopped = new TaskCompletionSource();
        AIFunction slow = AIFunctionFactory.Create(
            async (CancellationToken token) =>
            {
                started.SetResult();
                try
                {
                    await Task.Delay(Timeout.Infinite, token);
                }
                finally
                {
                    stopped.SetResult();
                }
            },
            "slow",
            "Never ends.");
        await using HttpTestServer server = await HttpTestServer.StartAsync(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { AdditionalTools = [slow] } });
        using var stop = new CancellationTokenSource();
        Task<HttpResponseMessage> call = server.Http.SendAsync(server.Call("slow"), stop.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await stop.CancelAsync();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(30));
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await call);
    }

    [TestMethod]
    [Requirement("FR-AIS-126")]
    public async Task LegacyClient_IsServedWithoutASession()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        JsonElement result = (await server.SendAsync(
            server.Raw("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}"""),
            HttpStatusCode.OK)).GetProperty("result");
        Assert.AreEqual("2025-11-25", result.GetProperty("protocolVersion").GetString());

        // Changes are not pushed to a client that has no connection, so they are not promised.
        Assert.IsFalse(result.GetProperty("capabilities").GetProperty("resources").TryGetProperty("subscribe", out _));

        foreach (string? version in new[] { "2025-11-25", null })
        {
            HttpRequestMessage list = server.Raw("""{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}""");
            HttpRequestMessage done = server.Raw("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
            if (version is not null)
            {
                list.Headers.Add("MCP-Protocol-Version", version);
                done.Headers.Add("MCP-Protocol-Version", version);
            }

            _ = await server.SendAsync(done, HttpStatusCode.Accepted);
            Assert.IsGreaterThan(5, (await server.SendAsync(list, HttpStatusCode.OK)).GetProperty("result").GetProperty("tools").GetArrayLength());
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-126")]
    public async Task LegacyClient_WhenNotAccepted_HearsTheVersions()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync(new PowerSharpMcpServerOptions { AcceptLegacyClients = false });
        JsonElement error = (await server.SendAsync(
            server.Raw("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}"""),
            HttpStatusCode.BadRequest)).GetProperty("error");
        Assert.AreEqual(-32022, error.GetProperty("code").GetInt32());
        Assert.AreEqual("2026-07-28", error.GetProperty("data").GetProperty("supported")[0].GetString());
        _ = await server.SendAsync(server.Raw("""{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}"""), HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public void Library_UsesAspNetCoreOnlyBehindTheHttpTransport()
    {
        string root = Path.Join(RepositoryRoot(), "src", "PowerSharp.Mcp");
        string[] found =
        [
            .. Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
                .Where(static file => !file.StartsWith("obj/", StringComparison.Ordinal) && !file.StartsWith("bin/", StringComparison.Ordinal))
                .Where(static file => !file.StartsWith("Transports/", StringComparison.Ordinal) && !file.StartsWith("Auth/", StringComparison.Ordinal))
                .Where(file => File.ReadAllText(Path.Join(root, file)).Contains("Microsoft.AspNetCore", StringComparison.Ordinal)),
        ];
        Assert.IsEmpty(found, string.Join(", ", found));
    }

    private static string RepositoryRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Join(directory, "PowerSharp.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory ?? throw new InvalidOperationException("The repository was not found.");
    }
}
