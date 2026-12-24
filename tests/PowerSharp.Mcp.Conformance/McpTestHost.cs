// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agents.TestKit;

namespace PowerSharp.Mcp.Conformance;

/// <summary>A server that clients reach over streams or over HTTP, as the test wants it. Nothing opens a port.</summary>
internal sealed class McpTestHost : IAsyncDisposable
{
    /// <summary>The path of the endpoint, for tests over HTTP.</summary>
    internal const string Path = "/mcp";

    /// <summary>A batch that takes the second slide away, which needs an approval.</summary>
    internal const string DeleteSecond = """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""";

    private const string Slides =
        """{"op":"addSlide","layout":{"hint":"title"},"placeholders":{"title":"Plan 2027","subtitle":"Draft"}},{"op":"addSlide","layout":{"hint":"bullets"},"placeholders":{"title":"Goals","body":"Grow in the North\nLearn faster"},"notes":"Speak slowly."}""";

    private readonly InMemoryHttpServer? _http;

    private McpTestHost(PowerSharpMcpServer server, InMemoryHttpServer? http)
    {
        Server = server;
        _http = http;
    }

    internal PowerSharpMcpServer Server { get; }

    /// <summary>Gets what sends requests to the endpoint, for tests over HTTP.</summary>
    internal HttpClient Http => _http!.Client;

    internal static async Task<McpTestHost> StartAsync(bool isHttp, PowerSharpMcpServerOptions? options = null, McpHttpOptions? http = null)
    {
        var server = new PowerSharpMcpServer(options);
        try
        {
            return new McpTestHost(server, isHttp ? await InMemoryHttpServer.StartAsync(application => application.MapPowerSharpMcp(server, http)) : null);
        }
        catch
        {
            server.Dispose();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_http is not null)
        {
            await _http.DisposeAsync();
        }

        Server.Dispose();
    }

    internal Task<McpTestClient> ConnectAsync(McpTestFeatures? features = null, string? token = null)
    {
        return _http is null ? McpTestClient.OverStreamsAsync(Server, features) : McpTestClient.OverHttpAsync(_http.Client, Path, features, token);
    }

    /// <summary>Makes a deck of two slides and gives its handle.</summary>
    internal static async Task<string> BuildAsync(McpTestClient client)
    {
        string deck = (await client.UseAsync("create_presentation", """{"name":"Plan 2027"}""")).GetProperty("deck").GetString()!;
        _ = await client.UseAsync("apply_operations", "{\"deck\":\"" + deck + "\",\"ops\":[" + Slides + "]}");
        return deck;
    }

    /// <summary>Counts the slides of the only open deck.</summary>
    internal static async Task<int> SlidesAsync(McpTestClient client)
    {
        JsonElement decks = (await client.UseAsync("list_open_presentations")).GetProperty("decks");
        return decks.EnumerateArray().Single().GetProperty("slideCount").GetInt32();
    }
}
