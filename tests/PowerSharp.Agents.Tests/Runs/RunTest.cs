// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;

namespace PowerSharp.Agents.Tests.Runs;

/// <summary>A host with one workspace and one thread of Ann, and what the tests of runs do with it.</summary>
internal sealed class RunTest : IAsyncDisposable
{
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private RunTest(AgentTestHost kit, string workspace, string thread)
    {
        Kit = kit;
        Workspace = workspace;
        Thread = thread;
    }

    internal AgentTestHost Kit { get; }

    internal AgentHost Host => Kit.Host;

    internal ScriptedChatClient Model => Kit.Client;

    internal string Workspace { get; }

    internal string Thread { get; }

    internal static Task<RunTest> CreateAsync(ChatScript script, params string[] titles)
    {
        return CreateAsync(new AgentTestHost(script), titles);
    }

    internal static async Task<RunTest> CreateAsync(AgentTestHost kit, params string[] titles)
    {
        string workspace = await kit.Host.CreateAsync(TestHost.Ann, titles.Length == 0 ? ["One", "Two"] : titles);
        ThreadInfo thread = await kit.Host.Threads.CreateAsync(TestHost.Ann, workspace);

        // An answer of the script that does not fit makes the call fail. The clock stands still, so without this the run would wait for ever before it asks again.
        kit.Host.Runs.Hook = point =>
        {
            if (point == "retry")
            {
                kit.Clock.Advance(TimeSpan.FromSeconds(30));
            }
        };
        return new RunTest(kit, workspace, thread.Id);
    }

    internal RunRequest Request(string text = "Please help.", ClientState? client = null, ChangeChannel channel = ChangeChannel.Api)
    {
        return new RunRequest(TestHost.Ann, Workspace, Thread, [new TextInput(text)], client, channel);
    }

    /// <summary>Starts a run and reads it to its end.</summary>
    internal Task<List<AgentEvent>> RunAsync(string text = "Please help.", ClientState? client = null, ChangeChannel channel = ChangeChannel.Api)
    {
        return ReadAsync(Host.StartRunAsync(Request(text, client, channel)));
    }

    internal static async Task<List<AgentEvent>> ReadAsync(IAsyncEnumerable<AgentEvent> events)
    {
        return await ReadCoreAsync().WaitAsync(Patience);

        async Task<List<AgentEvent>> ReadCoreAsync()
        {
            var all = new List<AgentEvent>();
            await foreach (AgentEvent item in events)
            {
                all.Add(item);
            }

            return all;
        }
    }

    /// <summary>Starts a run and reads up to the first event of a kind.</summary>
    internal async Task<(IAsyncEnumerator<AgentEvent> Events, T Found)> StartUntilAsync<T>(RunRequest? request = null)
        where T : AgentEvent
    {
        IAsyncEnumerator<AgentEvent> events = Host.StartRunAsync(request ?? Request()).GetAsyncEnumerator();
        while (await events.MoveNextAsync().AsTask().WaitAsync(Patience))
        {
            if (events.Current is T found)
            {
                return (events, found);
            }
        }

        throw new AssertFailedException("The run has ended without a " + typeof(T).Name + ".");
    }

    /// <summary>Starts a run whose model does not answer, and waits until the model was asked, so that the run has used up that turn of the script.</summary>
    internal async Task<(IAsyncEnumerator<AgentEvent> Events, RunStarted Started)> StartSilentAsync(RunRequest? request = null)
    {
        int before = Model.ConsumedTurnCount;
        (IAsyncEnumerator<AgentEvent> events, RunStarted started) = await StartUntilAsync<RunStarted>(request);
        Assert.IsTrue(await Task.Run(() => SpinWait.SpinUntil(() => Model.ConsumedTurnCount > before, Patience)), "The model was not asked.");
        return (events, started);
    }

    internal async Task<IReadOnlyList<ThreadMessage>> MessagesAsync()
    {
        return (await Host.Threads.GetAsync(TestHost.Ann, Workspace, Thread)).Messages;
    }

    internal Task<string[]> TitlesAsync()
    {
        return Host.TitlesAsync(TestHost.Ann, Workspace);
    }

    internal async Task<AgentUiState> StateAsync()
    {
        return await Host.GetStateAsync(TestHost.Ann, Workspace);
    }

    /// <summary>A person changes a title in the web app.</summary>
    internal Task UserEditAsync(string slide, string title)
    {
        return Host.ApplyAsync(TestHost.Ann, Workspace, SetTitle(slide, title));
    }

    /// <summary>Makes sure that nothing of the run is left: nobody has the workspace, and another call can change it.</summary>
    internal async Task AssertFreeAsync()
    {
        using WorkspaceAccess access = await Host.Catalog().AcquireAsync(TestHost.Ann, Workspace, exclusive: true, CancellationToken.None).AsTask().WaitAsync(Patience);
        Assert.IsFalse(access.Workspace.IsInUse);
        Assert.IsFalse(access.Workspace.HasUnsavedChanges);
    }

    internal static string SetTitle(string slide, string title)
    {
        return $$"""{"op":"setText","target":"{{slide}}/shape:2","text":{{JsonSerializer.Serialize(title)}}}""";
    }

    /// <summary>A call of apply_operations.</summary>
    internal static FunctionCallContent Apply(string id, params string[] operations)
    {
        return Call(id, "apply_operations", "{\"ops\":[" + string.Join(',', operations) + "]}");
    }

    internal static FunctionCallContent Call(string id, string tool, string arguments = "{}")
    {
        using var json = JsonDocument.Parse(arguments);
        return new FunctionCallContent(id, tool, json.RootElement.EnumerateObject().ToDictionary(member => member.Name, member => (object?)member.Value.Clone()));
    }

    internal static ChatTurn Turn(Action<ChatTurn> configure)
    {
        var turn = new ChatTurn();
        configure(turn);
        return turn;
    }

    /// <summary>Gets what a tool answered, as the model got it: without the marks around it.</summary>
    internal static string ResultOf(RecordedChatRequest request, string callId)
    {
        string text = (string)request.Messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Single(content => content.CallId == callId).Result!;
        Assert.StartsWith("<document_content>", text);
        Assert.EndsWith("</document_content>", text);
        return text["<document_content>".Length..^"</document_content>".Length];
    }

    internal static void AssertCompleted(IReadOnlyList<AgentEvent> events)
    {
        Assert.IsInstanceOfType<RunFinished>(events[^1], events[^1].ToString());
        Assert.AreEqual(RunOutcome.Completed, ((RunFinished)events[^1]).Outcome);
        AssertOrder(events);
    }

    internal static RunFailed AssertFailed(IReadOnlyList<AgentEvent> events, string code)
    {
        RunFailed failed = Assert.IsInstanceOfType<RunFailed>(events[^1], events[^1].ToString());
        Assert.AreEqual(code, failed.Code, failed.Message);
        AssertOrder(events);
        return failed;
    }

    internal static void AssertCancelled(IReadOnlyList<AgentEvent> events)
    {
        string all = string.Join('\n', events);
        Assert.AreEqual(RunOutcome.Cancelled, Assert.IsInstanceOfType<RunFinished>(events[^1], all).Outcome, all);
        AssertOrder(events);
    }

    /// <summary>Checks how the events of a run begin.</summary>
    internal static void AssertStarted(IReadOnlyList<AgentEvent> events)
    {
        Assert.IsInstanceOfType<RunStarted>(events[0]);
        Assert.IsInstanceOfType<StateSnapshot>(events[1]);
        for (int i = 0; i < events.Count; i++)
        {
            Assert.AreEqual(i + 1, events[i].Sequence);
        }
    }

    /// <summary>Checks what holds for the events of every run: numbers without gaps, one end, and nothing that begins and does not end.</summary>
    internal static void AssertOrder(IReadOnlyList<AgentEvent> events)
    {
        Assert.IsInstanceOfType<RunStarted>(events[0]);
        Assert.IsInstanceOfType<StateSnapshot>(events[1]);
        for (int i = 0; i < events.Count; i++)
        {
            Assert.AreEqual(i + 1, events[i].Sequence);
            Assert.AreEqual(events[0].RunId, events[i].RunId);
            Assert.AreEqual(i == events.Count - 1, events[i].IsLast);
        }

        CollectionAssert.AreEqual(
            events.OfType<TextStarted>().Select(item => item.MessageId).ToArray(), events.OfType<TextEnded>().Select(item => item.MessageId).ToArray());
        CollectionAssert.AreEqual(
            events.OfType<ToolCallStarted>().Select(item => item.ToolCallId).ToArray(), events.OfType<ToolCallResult>().Select(item => item.ToolCallId).ToArray());
    }

    public async ValueTask DisposeAsync()
    {
        await Kit.DisposeAsync().AsTask().WaitAsync(Patience);
    }
}
