// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>
/// Takes a scenario through the protocol: every message and every answer is a stream of a client. What the client got is checked and kept in <see cref="Streams"/>. The scenario
/// itself goes on with the events of the host, which it reads beside the stream, because it does things while the run goes on.
/// </summary>
internal sealed class ScenarioA2ADoor(Way way) : ScenarioDoor, IAsyncDisposable
{
    private readonly List<InMemoryHttpServer> _servers = [];
    private AgentHost? _host;
    private int _messages;
    private int _calls;

    /// <summary>Gets the events as they came over the wire, without the envelope of JSON-RPC.</summary>
    internal StringBuilder Streams { get; } = new();

    public override IAsyncEnumerable<AgentEvent> StartAsync(AgentHost host, RunRequest request)
    {
        var message = new JsonObject { ["contextId"] = request.ThreadId, ["parts"] = new JsonArray(A2ATest.Text(((TextInput)request.Input[0]).Text)) };
        return PlayAsync(host, request.Principal, message, 0, () => base.StartAsync(host, request));
    }

    public override IAsyncEnumerable<AgentEvent> ResumeAsync(AgentHost host, ResumeRequest request)
    {
        // The client has read up to the question. What comes after it is what the answer does.
        long sequence = host.FindRun(request.Principal, request.RunId)?.Sequence ?? 0;
        var message = new JsonObject
        {
            ["taskId"] = request.RunId,
            ["parts"] = new JsonArray([.. request.Responses.Select(response => A2ATest.Answer(response.InteractionId, response.Payload?.GetRawText()))]),
        };
        return PlayAsync(host, request.Principal, message, sequence, () => base.ResumeAsync(host, request));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (InMemoryHttpServer server in _servers)
        {
            await server.DisposeAsync();
        }
    }

    private async IAsyncEnumerable<AgentEvent> PlayAsync(AgentHost host, Principal principal, JsonObject message, long sequence, Func<IAsyncEnumerable<AgentEvent>> askHost)
    {
        if (host != _host)
        {
            _host = host;
            _servers.Add(await InMemoryHttpServer.StartAsync(application => application.MapPowerSharpA2A(A2ATest.BasePath, host, A2ATest.Options)));
        }

        message["messageId"] = "client-message-" + ++_messages;
        message["role"] = "ROLE_USER";
        var body = new JsonObject { ["message"] = message };
        ProtocolSchema.Instance.AssertValid(JsonElement.Parse(body.ToJsonString()), "SendMessageRequest");
        if (way == Way.Rpc)
        {
            body = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = "call-" + ++_calls, ["method"] = "SendStreamingMessage", ["params"] = body };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, A2ATest.BasePath + (way == Way.Rpc ? string.Empty : "/message:stream"))
        {
            Content = A2ATest.Json(body.ToJsonString(), "application/json"),
            Headers = { { "A2A-Version", "1.0" } },
        };
        request.Options.Set(InMemoryHttpServer.User, InMemoryHttpServer.SignedIn(principal.Id));
        using HttpResponseMessage response = await _servers[^1].Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        if (response.Content.Headers.ContentType?.MediaType != "text/event-stream")
        {
            JsonElement error = JsonElement.Parse(await response.Content.ReadAsStringAsync()).GetProperty("error");
            _ = Streams.Append("error: ").Append(error.GetProperty("message").GetString()).Append("\n\n");

            // The host says the same when it is asked without the protocol, and with which code.
            await foreach (AgentEvent item in askHost())
            {
                yield return item;
            }

            yield break;
        }

        await using var stream = new A2AStream(way, response, new StreamReader(await response.Content.ReadAsStreamAsync()));
        JsonElement task = (await stream.NextAsync())!.Value.GetProperty("task");
        Assert.AreEqual(message.ContainsKey("taskId") ? TaskStates.Working : TaskStates.Submitted, A2ATest.StateOf(task));
        Task<IReadOnlyList<JsonElement>> reading = stream.ReadToEndAsync();
        await foreach (AgentEvent item in host.AttachAsync(principal, A2ATest.IdOf(task), sequence))
        {
            yield return item;
            if (item is RunFinished or RunFailed)
            {
                break;
            }
        }

        foreach (JsonElement item in await reading.WaitAsync(A2ATest.Patience))
        {
            // How many updates of the text come depends on the threads, because the clock of a scenario jumps. StreamingTests looks at them.
            if (A2AStream.TextOf(item) is null)
            {
                _ = Streams.Append(item.GetRawText()).Append('\n');
            }
        }

        _ = Streams.Append('\n');
    }
}

/// <summary>Takes a scenario straight into the host, with the requests that the adapter should make of what a client sends.</summary>
internal sealed class ReferenceDoor : ScenarioDoor
{
    private int _messages;

    public override IAsyncEnumerable<AgentEvent> StartAsync(AgentHost host, RunRequest request)
    {
        return base.StartAsync(host, request with { Channel = ChangeChannel.A2A, MessageId = "client-message-" + ++_messages });
    }

    public override IAsyncEnumerable<AgentEvent> ResumeAsync(AgentHost host, ResumeRequest request)
    {
        // An answer is a message as well, so the numbers go on.
        _messages++;
        return base.ResumeAsync(host, request);
    }
}
