// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-090")]
[Requirement("FR-AGT-091")]
[Requirement("FR-AGT-102")]
[Requirement("FR-AGT-029")]
[Requirement("IR-AGT-001")]
public sealed class RunLifecycleTests
{
    [TestMethod]
    public async Task Run_Completed_HasItsStateItsThreadAndASavedDeck()
    {
        var store = new SwitchableWorkspaceStore();
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript()
                .Turn(turn => turn.StreamText("I change it.").Named("text only first"))
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New"))))
                .Respond("Done."),
            options => options with { WorkspaceStore = store }));
        RunTest.AssertCompleted(await test.RunAsync("First"));
        List<AgentEvent> events = await test.RunAsync("Second");

        RunTest.AssertCompleted(events);
        var started = (RunStarted)events[0];
        Assert.IsTrue(EntityId.Is(started.RunId, EntityKind.Run));
        Assert.AreEqual((test.Thread, ChangeChannel.Api, false), (started.ThreadId, started.Channel, started.IsResumed));
        AgentUiState first = ((StateSnapshot)events[1]).State;
        Assert.AreEqual((started.RunId, RunState.Running), (first.Run!.Id, first.Run.State));

        RunSummary run = (await test.StateAsync()).Run!;
        Assert.AreEqual((started.RunId, RunState.Completed, test.Thread), (run.Id, run.State, run.ThreadId));
        Assert.AreEqual(new RunUsage(2, 1) { DurationMs = 0 }, run.Usage);
        Assert.AreEqual(((RunFinished)events[^1]).Usage, run.Usage);
        Assert.HasCount(1, run.Versions);

        IReadOnlyList<ThreadMessage> messages = await test.MessagesAsync();
        CollectionAssert.AreEqual(
            (string[])["UserMessage First", "AssistantMessage I change it.", "UserMessage Second", "AssistantMessage ", "ToolResultMessage a", "AssistantMessage Done."],
            messages.Select(Describe).ToArray());
        Assert.IsTrue(messages.Skip(2).All(message => message.RunId == started.RunId));
        Assert.AreEqual(((TextStarted)events.Single(item => item is TextStarted)).MessageId, messages[^1].Id, "The thread has the ID that the events had.");
        await test.AssertFreeAsync();

        // What is in the store is what the run made.
        await using Stream file = await test.Host.Workspaces.DownloadAsync(TestHost.Ann, test.Workspace);
        CollectionAssert.AreEqual((string[])["New", "Two"], await TestHost.TitlesAsync(file));
        Assert.IsGreaterThan(0, store.Updates);
    }

    [TestMethod]
    public async Task Start_WhileOneRunsOrWaits_IsRefusedAndLeavesTheThreadAlone()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()).Respond("Hello."));
        (IAsyncEnumerator<AgentEvent> events, RunStarted started) = await test.StartSilentAsync();
        _ = await TestHost.FailsAsync("PSA4102", () => test.RunAsync("Another"));

        // Until runs can ask a person, no run waits by itself.
        AgentRun run = test.Host.Runs.Find(TestHost.Ann, started.RunId);
        run.State = RunState.Waiting;
        _ = await TestHost.FailsAsync("PSA4103", () => test.RunAsync("Another"));
        run.State = RunState.Running;
        Assert.HasCount(1, await test.MessagesAsync());

        await test.Host.CancelRunAsync(TestHost.Ann, started.RunId);
        await events.DisposeAsync();
        RunTest.AssertCompleted(await test.RunAsync("Another"));
    }

    [TestMethod]
    public async Task Start_ManyAtOnce_OneRuns()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()));
        IAsyncEnumerator<AgentEvent>[] starts = [.. Enumerable.Range(0, 8).Select(_ => test.Host.StartRunAsync(test.Request()).GetAsyncEnumerator())];
        Task<bool>[] first = [.. starts.Select(start => Task.Run(() => start.MoveNextAsync().AsTask()))];
        await Task.WhenAll((Task[])first).WaitAsync(RunTest.Patience).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        Assert.AreEqual(1, first.Count(task => task.IsCompletedSuccessfully));
        Assert.IsTrue(first.Where(task => task.IsFaulted).All(task => task.Exception!.InnerException is AgentHostException exception && exception.Code.ToString() == "PSA4102"));
        foreach (IAsyncEnumerator<AgentEvent> start in starts)
        {
            await start.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task Attach_ByTheOwner_GetsTheEventsAndByAnotherNothing()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Turn(turn => turn.StreamText("One ", "two")));
        List<AgentEvent> events = await test.RunAsync();
        string id = events[0].RunId;

        List<AgentEvent> tail = await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, id, 4));
        CollectionAssert.AreEqual(events.Skip(4).Select(item => item.ToJson()).ToArray(), tail.Select(item => item.ToJson()).ToArray());

        AgentHostException foreign = await TestHost.FailsAsync("PSA4101", () => RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Bob, id)));
        AgentHostException unknown = await TestHost.FailsAsync("PSA4101", () => RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, "r_" + new string('f', 32))));
        AgentHostException nonsense = await TestHost.FailsAsync("PSA4101", () => test.Host.CancelRunAsync(TestHost.Ann, "../x").AsTask());
        AgentHostException cancel = await TestHost.FailsAsync("PSA4101", () => test.Host.CancelRunAsync(TestHost.Bob, id).AsTask());
        Assert.HasCount(1, new[] { foreign, unknown, nonsense, cancel }.Select(exception => exception.Message).Distinct());

        // Cancelling what has ended does nothing.
        await test.Host.CancelRunAsync(TestHost.Ann, id);
        Assert.AreEqual(RunState.Completed, (await test.StateAsync()).Run!.State);
    }

    [TestMethod]
    public async Task Start_ForeignWorkspaceOrThread_IsNotFound()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript());
        string other = await test.Host.CreateAsync(TestHost.Ann, "Other");
        _ = await TestHost.FailsAsync("PSA4101", () => RunTest.ReadAsync(test.Host.StartRunAsync(test.Request() with { Principal = TestHost.Bob })));
        _ = await TestHost.FailsAsync("PSA4101", () => RunTest.ReadAsync(test.Host.StartRunAsync(test.Request() with { ThreadId = "t_none" })));
        _ = await TestHost.FailsAsync("PSA4101", () => RunTest.ReadAsync(test.Host.StartRunAsync(test.Request() with { WorkspaceId = other })));
        Assert.IsEmpty(test.Model.Requests);
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task Start_BadRequest_IsRejected()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript());
        UserInput[][] inputs = [[], [new TextInput("  ")], [new TextInput("half \uD83D")], [null!], [new UploadInput("../etc")], [new UploadInput("u_" + new string('0', 32))]];
        foreach (UserInput[] input in inputs)
        {
            AgentHostException exception = await TestHost.FailsAsync("PSA4110", () => RunTest.ReadAsync(test.Host.StartRunAsync(test.Request() with { Input = input })));
            Assert.StartsWith("/input", exception.RequestPointer);
        }

        var client = new ClientState { View = new ClientView { Zoom = double.NaN } };
        _ = await TestHost.FailsAsync("PSA4110", () => test.RunAsync(client: client));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => test.Host.StartRunAsync(test.Request() with { Channel = (ChangeChannel)99 }));
        Assert.ThrowsExactly<ArgumentNullException>(() => test.Host.StartRunAsync(null!));
        Assert.IsEmpty(await test.MessagesAsync());
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task Leave_BeforeTheEnd_CancelsTheRunButNotOneOfA2A()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()).Turn(turn => turn.WaitForCancellation()));
        (IAsyncEnumerator<AgentEvent> events, RunStarted started) = await test.StartUntilAsync<RunStarted>(test.Request(channel: ChangeChannel.AgUi));
        await events.DisposeAsync();
        RunTest.AssertCancelled(await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, started.RunId)));
        await test.AssertFreeAsync();

        (events, started) = await test.StartUntilAsync<RunStarted>(test.Request(channel: ChangeChannel.A2A));
        await events.DisposeAsync();
        AgentRun run = test.Host.Runs.Find(TestHost.Ann, started.RunId);
        Assert.IsTrue(run is { IsActive: true, Cancellation.Reason: RunStop.None });
        await test.Host.CancelRunAsync(TestHost.Ann, started.RunId);
        Assert.IsFalse(run.IsActive);
    }

    [TestMethod]
    public async Task Cancel_TheEnumeration_CancelsTheRun()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()));
        using var source = new CancellationTokenSource();
        await using IAsyncEnumerator<AgentEvent> events = test.Host.StartRunAsync(test.Request(), source.Token).GetAsyncEnumerator(CancellationToken.None);
        Assert.IsTrue(await events.MoveNextAsync());
        string id = events.Current.RunId;
        await source.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            while (await events.MoveNextAsync())
            {
            }
        });
        RunTest.AssertCancelled(await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, id)));
    }

    [TestMethod]
    public async Task Delete_DuringARun_CancelsIt()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New")))).Turn(turn => turn.WaitForCancellation()));
        (IAsyncEnumerator<AgentEvent> events, _) = await test.StartUntilAsync<ToolCallResult>();
        await test.Host.Workspaces.DeleteAsync(TestHost.Ann, test.Workspace).AsTask().WaitAsync(RunTest.Patience);

        AgentEvent last = events.Current;
        while (await events.MoveNextAsync())
        {
            last = events.Current;
        }

        Assert.AreEqual(RunOutcome.Cancelled, Assert.IsExactInstanceOfType<RunFinished>(last).Outcome);
        await events.DisposeAsync();
        _ = await TestHost.FailsAsync("PSA4101", test.StateAsync);
        _ = await TestHost.FailsAsync("PSA4101", () => RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, last.RunId)));
    }

    [TestMethod]
    public async Task Dispose_DuringARun_EndsItAndSaves()
    {
        using var folder = new TestTempDirectory();
        string workspace;
        string thread;
        using (var stores = FileSystemStores.Open(folder.Path))
        {
            var kit = new AgentTestHost(
                new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New")))).Turn(turn => turn.WaitForCancellation()),
                options => options.With(stores));
            RunTest test = await RunTest.CreateAsync(kit);
            (workspace, thread) = (test.Workspace, test.Thread);
            (IAsyncEnumerator<AgentEvent> events, _) = await test.StartUntilAsync<ToolCallResult>();
            await test.DisposeAsync();
            await events.DisposeAsync();
            await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => test.RunAsync());
        }

        using var again = FileSystemStores.Open(folder.Path);
        await using var host = new AgentHost(TestHost.Options().With(again));
        CollectionAssert.AreEqual((string[])["New", "Two"], await host.TitlesAsync(TestHost.Ann, workspace));
        Assert.HasCount(3, (await host.Threads.GetAsync(TestHost.Ann, workspace, thread)).Messages);
    }

    [TestMethod]
    public async Task Store_FailsAtTheEnd_FailsTheRun()
    {
        var store = new SwitchableWorkspaceStore();
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New"))))
                .Turn(turn => turn.Respond(_ =>
                {
                    store.RefusesUpdates = true;
                    return new Microsoft.Extensions.AI.ChatResponse(new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.Assistant, "Done."));
                })),
            options => options with { WorkspaceStore = store }));
        List<AgentEvent> events = await test.RunAsync();
        _ = RunTest.AssertFailed(events, "PSA4114");
        AgentUiState state = await test.StateAsync();
        Assert.AreEqual(RunState.Failed, state.Run!.State);
        Assert.IsFalse(state.Workspace.Saved);
        Assert.AreEqual("New", (await test.TitlesAsync())[0], "The change stays in memory and is saved later.");
        store.RefusesUpdates = false;
    }

    [TestMethod]
    public async Task Idle_LongRun_KeepsTheWorkspace()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Turn(turn => turn.WaitForCancellation()), options => options with { Budget = options.Budget with { MaxDuration = TimeSpan.FromHours(5) } }));
        (IAsyncEnumerator<AgentEvent> events, RunStarted started) = await test.StartUntilAsync<RunStarted>();
        test.Kit.Clock.Advance(TimeSpan.FromHours(2));
        await test.Host.Catalog().WhenIdleAsync();
        Assert.IsTrue(test.Host.Runs.Find(TestHost.Ann, started.RunId).IsActive);
        Assert.IsTrue((await test.Host.Workspaces.GetAsync(TestHost.Ann, test.Workspace)).IsLoaded);

        await test.Host.CancelRunAsync(TestHost.Ann, started.RunId);
        await events.DisposeAsync();
        test.Kit.Clock.Advance(TimeSpan.FromHours(2));
        await test.Host.Catalog().WhenIdleAsync();
        Assert.IsFalse((await test.Host.Workspaces.GetAsync(TestHost.Ann, test.Workspace)).IsLoaded, "The run has ended, so the workspace may go.");
    }

    [TestMethod]
    public async Task Thread_Full_EndsTheRunBeforeAnythingIsExecuted()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(
                RunTest.Apply("a", RunTest.SetTitle("slide:256", "New")), RunTest.Call("b", "find_text"), RunTest.Call("c", "find_text"))),
            options => options with { Limits = options.Limits with { MaxMessagesPerThread = 4 } }));
        _ = RunTest.AssertFailed(await test.RunAsync(), "PSA4110");
        Assert.AreEqual("One", (await test.TitlesAsync())[0]);
        Assert.IsLessThanOrEqualTo(4, (await test.MessagesAsync()).Count);
    }

    [TestMethod]
    public async Task Failure_InTheHost_EndsTheRunAndIsToldTheOperatorOnly()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Respond("Hello."), options => options with { Tools = options.Tools with { Tokens = new BrokenEstimator() } }));
        RunFailed failed = RunTest.AssertFailed(await test.RunAsync(), "PSA3809");
        Assert.DoesNotContain("secret", failed.ToJson());
        Assert.Contains("secret", test.Kit.Failures.Single().Message);
        Assert.AreEqual(RunState.Failed, (await test.StateAsync()).Run!.State);
        await test.AssertFreeAsync();
    }

    private static string Describe(ThreadMessage message)
    {
        return message.GetType().Name + " " + message switch
        {
            UserMessage user => user.Text,
            AssistantMessage assistant => assistant.Text,
            ToolResultMessage result => result.ToolCallId,
            _ => JsonSerializer.Serialize(message.Id),
        };
    }

    private sealed class BrokenEstimator : PowerSharp.AgentInterface.Views.ITokenEstimator
    {
        public int Count(ReadOnlySpan<char> text)
        {
            throw new InvalidOperationException("a secret of the machine");
        }
    }
}
