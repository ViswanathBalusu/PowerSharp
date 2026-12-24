// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;

namespace PowerSharp.Agents.AgUi.Tests;

/// <summary>
/// Takes a scenario through the protocol: every start and every answer is a POST of a client that has followed each stream before. What the client got is checked and kept in
/// <see cref="Streams"/>. The scenario itself goes on with the events of the host, which it reads beside the stream, because it does things while the run goes on.
/// </summary>
internal sealed class ScenarioAgUiDoor : ScenarioDoor, IAsyncDisposable
{
    private readonly List<InMemoryHttpServer> _servers = [];
    private AgentHost? _host;
    private int _requests;
    private int _messages;

    /// <summary>Gets the streams as they came over the wire.</summary>
    internal StringBuilder Streams { get; } = new();

    /// <summary>Gets the events of all streams.</summary>
    internal List<JsonElement> Events { get; } = [];

    public override IAsyncEnumerable<AgentEvent> StartAsync(AgentHost host, RunRequest request)
    {
        string text = ((TextInput)request.Input[0]).Text;
        string id = "client-message-" + ++_messages;
        return PlayAsync(host, request.Principal, request.WorkspaceId, request.ThreadId, request.Client, 0, input =>
            input["messages"]!.AsArray().Add(AgUiTest.User(id, text)));
    }

    public override IAsyncEnumerable<AgentEvent> ResumeAsync(AgentHost host, ResumeRequest request)
    {
        return ResumeCoreAsync();

        async IAsyncEnumerable<AgentEvent> ResumeCoreAsync()
        {
            // The scenario knows the run; a client knows its thread.
            string workspace = (await host.Workspaces.ListAsync(request.Principal)).Single().Id;
            RunSummary run = (await host.GetStateAsync(request.Principal, workspace)).Run!;
            long sequence = 0;
            await foreach (AgentEvent item in host.AttachAsync(request.Principal, run.Id))
            {
                sequence = item.Sequence;
                if (item is RunFinished { Outcome: RunOutcome.Waiting })
                {
                    break;
                }
            }

            IAsyncEnumerable<AgentEvent> events = PlayAsync(host, request.Principal, workspace, run.ThreadId, request.Client, sequence, input =>
                input["resume"] = new JsonArray([.. request.Responses.Select(response => AgUiTest.Answer(response.InteractionId, response.Payload?.GetRawText()))]));
            await foreach (AgentEvent item in events)
            {
                yield return item;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (InMemoryHttpServer server in _servers)
        {
            await server.DisposeAsync();
        }
    }

    private async IAsyncEnumerable<AgentEvent> PlayAsync(
        AgentHost host, Principal principal, string workspace, string thread, ClientState? client, long sequence, Action<JsonObject> complete)
    {
        if (host != _host)
        {
            _host = host;
            _servers.Add(await InMemoryHttpServer.StartAsync(application => application.MapPowerSharpAgUi(AgUiTest.Pattern, host)));
        }

        string label = "client-run-" + ++_requests;
        IReadOnlyList<ThreadMessage> stored = (await host.Threads.GetAsync(principal, workspace, thread)).Messages;
        var input = new JsonObject
        {
            ["threadId"] = thread,
            ["runId"] = label,
            ["messages"] = JsonNode.Parse(AgUiJson.Write(EventMapper.Map(stored)))!["messages"]!.DeepClone(),
        };
        if (client is not null)
        {
            input["state"] = new JsonObject { ["client"] = JsonNode.Parse(AgUiJson.Write(client)) };
        }

        complete(input);
        IReadOnlyList<string> errors = SpecSchema.Instance.Validate(JsonElement.Parse(input.ToJsonString()), "RunAgentInput");
        Assert.IsEmpty(errors, string.Join('\n', errors));
        using var request = new HttpRequestMessage(HttpMethod.Post, AgUiTest.Pattern) { Content = new StringContent(input.ToJsonString(), Encoding.UTF8, "application/json") };
        request.Options.Set(InMemoryHttpServer.User, InMemoryHttpServer.SignedIn(principal.Id));
        using HttpResponseMessage response = await _servers[^1].Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        Assert.AreEqual("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
        string first = (await reader.ReadLineAsync())!;
        Task<string> reading = reader.ReadToEndAsync();
        if (first.Contains("\"RUN_ERROR\"", StringComparison.Ordinal))
        {
            JsonElement error = Keep(first + "\n" + await reading, thread, label).Last;
            throw new AgentHostException(error.GetProperty("code").GetString()!);
        }

        string run = (await host.GetStateAsync(principal, workspace)).Run!.Id;
        await foreach (AgentEvent item in host.AttachAsync(principal, run, sequence))
        {
            yield return item;
            if (item is RunFinished or RunFailed)
            {
                break;
            }
        }

        _ = Keep(first + "\n" + await reading.WaitAsync(AgUiTest.Patience), thread, label);
    }

    private AgUiStream Keep(string text, string thread, string label)
    {
        var stream = AgUiStream.Read(text, thread, label);
        Events.AddRange(stream.Events);

        // How often a comment comes depends on the threads: the clock of a scenario jumps.
        foreach (JsonElement item in stream.Events)
        {
            _ = Streams.Append(item.GetRawText()).Append('\n');
        }

        _ = Streams.Append('\n');
        return stream;
    }
}

/// <summary>Takes a scenario straight into the host, with the requests that the adapter should make of what a client sends.</summary>
internal sealed class ReferenceDoor : ScenarioDoor
{
    private int _messages;

    public override IAsyncEnumerable<AgentEvent> StartAsync(AgentHost host, RunRequest request)
    {
        return base.StartAsync(host, request with { Channel = ChangeChannel.AgUi, MessageId = "client-message-" + ++_messages });
    }
}
