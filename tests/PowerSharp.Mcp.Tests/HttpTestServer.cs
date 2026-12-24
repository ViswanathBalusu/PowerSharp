// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Mcp.Tests;

/// <summary>A server on a free port of loopback, and a client that writes the requests itself.</summary>
internal sealed class HttpTestServer : IAsyncDisposable
{
    private readonly PowerSharpMcpServer _server;
    private readonly McpHttpHost _host;

    private HttpTestServer(PowerSharpMcpServer server, McpHttpHost host)
    {
        _server = server;
        _host = host;
        Http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(60) };
    }

    internal HttpClient Http { get; }

    internal Uri Address => _host.Address;

    internal static async Task<HttpTestServer> StartAsync(PowerSharpMcpServerOptions? options = null, McpHttpOptions? http = null)
    {
        var server = new PowerSharpMcpServer(options);
        return new HttpTestServer(server, await server.StartHttpAsync((http ?? new McpHttpOptions()) with { Endpoint = new IPEndPoint(IPAddress.Loopback, 0) }));
    }

    /// <summary>Opens a port for a server that the test has and disposes, which can be done twice.</summary>
    internal static async Task<HttpTestServer> StartAsync(PowerSharpMcpServer server, McpHttpOptions http)
    {
        return new HttpTestServer(server, await server.StartHttpAsync(http with { Endpoint = new IPEndPoint(IPAddress.Loopback, 0) }));
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await _host.DisposeAsync();
        _server.Dispose();
    }

    /// <summary>Makes a request of revision 2026-07-28 with all its headers.</summary>
    internal HttpRequestMessage Request(string method, string parameters = "", string? name = null, string? token = null, string id = "1")
    {
        string body = "{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"method\":\"" + method + "\",\"params\":{" + (parameters.Length == 0 ? TestClient.Meta : parameters + "," + TestClient.Meta) + "}}";
        HttpRequestMessage request = Raw(body, token);
        request.Headers.Add("MCP-Protocol-Version", "2026-07-28");
        request.Headers.Add("Mcp-Method", method);
        if (name is not null)
        {
            request.Headers.Add("Mcp-Name", name);
        }

        return request;
    }

    internal HttpRequestMessage Raw(string body, string? token = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Address) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    internal HttpRequestMessage Call(string tool, string arguments = "{}", string? token = null)
    {
        return Request("tools/call", "\"name\":\"" + tool + "\",\"arguments\":" + arguments, tool, token);
    }

    /// <summary>Calls a tool that must succeed and gives its structured content.</summary>
    internal async Task<JsonElement> UseAsync(string tool, string arguments = "{}", string? token = null)
    {
        JsonElement result = await SendAsync(Call(tool, arguments, token), HttpStatusCode.OK);
        return result.GetProperty("result").GetProperty("structuredContent");
    }

    /// <summary>Sends a request and gives the JSON of the answer, which must have the status.</summary>
    internal async Task<JsonElement> SendAsync(HttpRequestMessage request, HttpStatusCode expected)
    {
        using HttpResponseMessage response = await Http.SendAsync(request);
        string text = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(expected, response.StatusCode, text);
        AssertNoSession(response);
        return text.Length == 0 ? default : JsonElement.Parse(text, new JsonDocumentOptions { MaxDepth = 1024 });
    }

    internal static void AssertNoSession(HttpResponseMessage response)
    {
        Assert.IsFalse(response.Headers.Contains("Mcp-Session-Id"));
        Assert.IsFalse(response.Headers.Contains("Server"));
    }

    internal static async Task<JsonElement> ReadEventAsync(StreamReader reader)
    {
        Assert.AreEqual("event: message", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60)));
        string data = (await reader.ReadLineAsync())!;
        Assert.StartsWith("data: ", data);
        Assert.AreEqual(string.Empty, await reader.ReadLineAsync());
        return JsonElement.Parse(data["data: ".Length..]);
    }
}
