// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;

namespace PowerSharp.AgentServer.Tests;

/// <summary>Reads an event stream line by line, as a front end does with a streaming fetch.</summary>
internal sealed class EventStreamClient : IDisposable
{
    private readonly HttpResponseMessage _response;
    private readonly StreamReader _reader;

    private EventStreamClient(HttpResponseMessage response, StreamReader reader)
    {
        _response = response;
        _reader = reader;
    }

    internal static async Task<EventStreamClient> OpenAsync(TestServer server, string workspace, string? lastEvent = null, string token = TestServer.Ann)
    {
        HttpResponseMessage response = await SendAsync(server, workspace, lastEvent, token);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        return new EventStreamClient(response, new StreamReader(await response.Content.ReadAsStreamAsync()));
    }

    internal static async Task<HttpResponseMessage> SendAsync(TestServer server, string workspace, string? lastEvent = null, string token = TestServer.Ann)
    {
        using HttpRequestMessage request = TestServer.Request(HttpMethod.Get, "/api/v1/workspaces/" + workspace + "/events", token: token);
        if (lastEvent is not null)
        {
            _ = request.Headers.TryAddWithoutValidation("Last-Event-ID", lastEvent);
        }

        return await server.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
    }

    /// <summary>Reads the next event; comments are left out.</summary>
    /// <returns>The event, or <see langword="null"/> at the end of the stream.</returns>
    internal async Task<(string Id, string Name, JsonElement Data)?> ReadAsync()
    {
        string id = string.Empty, name = string.Empty;
        while (await LineAsync() is { } line)
        {
            if (line.StartsWith("id: ", StringComparison.Ordinal))
            {
                id = line[4..];
            }
            else if (line.StartsWith("event: ", StringComparison.Ordinal))
            {
                name = line[7..];
            }
            else if (line.StartsWith("data: ", StringComparison.Ordinal))
            {
                var data = JsonElement.Parse(line[6..]);
                Assert.AreEqual(string.Empty, await LineAsync());
                return (id, name, data);
            }
        }

        return null;
    }

    internal async Task<string?> LineAsync()
    {
        return await _reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
    }

    public void Dispose()
    {
        _reader.Dispose();
        _response.Dispose();
    }
}
