// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-098")]
public sealed partial class RunCancellationTests
{
    // All waiting of the host is on the clock of the test, which stands still unless a test moves it. A run that ends without that needs no time but that of the machine, and one
    // that would wait for something first does not end at all.
    private static readonly TimeSpan s_bound = TimeSpan.FromMilliseconds(200);

    [TestMethod]
    [DataRow(ChangeChannel.AgUi, RunState.Cancelled)]
    [DataRow(ChangeChannel.Api, RunState.Completed)]
    public async Task Reader_StuckWithAnEvent_IsTooSlowAtOnce(ChangeChannel channel, RunState expected)
    {
        // Between two events the reader does something that never ends, as a stream does whose client does not read. It asks for no event, so it cannot learn that it is too slow.
        string[] chunks = [.. Enumerable.Range(0, 2_000).Select(i => "word " + i + " ")];

        // The model waits until the reader has its first event. On a busy machine the queue would else be full, and the reader gone, before that.
        var hasRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var kit = new AgentTestHost(
            new ChatScript().Turn(turn => turn.Expect(_ => hasRead.Task.WaitAsync(RunTest.Patience).GetAwaiter().GetResult()).StreamText(chunks)),
            options => options with { Limits = options.Limits with { MaxQueuedEvents = 20 } });
        RunTest test = await RunTest.CreateAsync(kit);
        await using IAsyncEnumerator<AgentEvent> events = test.Host.StartRunAsync(test.Request(channel: channel)).GetAsyncEnumerator();
        Assert.IsTrue(await events.MoveNextAsync().AsTask().WaitAsync(RunTest.Patience));
        hasRead.SetResult();
        await test.Host.Runs.Find(TestHost.Ann, events.Current.RunId).End.WaitAsync(RunTest.Patience);
        Assert.AreEqual(expected, (await test.StateAsync()).Run!.State);
        await test.AssertFreeAsync();
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [TestCategory(TestCategories.Slow)]
    public async Task Cancel_AtEveryPoint_LeavesEverythingInOrder()
    {
        int points = 0;
        await using (RunTest whole = await RunTest.CreateAsync(Script()))
        {
            whole.Host.Runs.Hook = _ => points++;
            RunTest.AssertCompleted(await whole.RunAsync());
            CollectionAssert.AreEqual((string[])["A", "B"], await whole.TitlesAsync());
        }

        Assert.IsGreaterThan(10, points);
        for (int stop = 0; stop < points; stop++)
        {
            await using RunTest test = await RunTest.CreateAsync(Script());
            var found = new TaskCompletionSource<AgentRun>(TaskCreationOptions.RunContinuationsAsynchronously);
            int count = 0;
            int target = stop;
            DateTimeOffset stopped = test.Kit.Clock.GetUtcNow();
            test.Host.Runs.Hook = _ =>
            {
                if (count++ == target)
                {
                    found.Task.GetAwaiter().GetResult().Cancellation.Stop(RunStop.Cancelled);
                }
            };
            (IAsyncEnumerator<AgentEvent> stream, RunStarted started) = await test.StartUntilAsync<RunStarted>();
            found.SetResult(test.Host.Runs.Find(TestHost.Ann, started.RunId));
            while (await stream.MoveNextAsync().AsTask().WaitAsync(RunTest.Patience))
            {
            }

            await stream.DisposeAsync();
            List<AgentEvent> events = await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, started.RunId));
            RunTest.AssertCancelled(events);
            Assert.IsLessThanOrEqualTo(s_bound, events[^1].Time - stopped);
            await AssertInOrderAsync(test, events);
        }
    }

    [TestMethod]
    public async Task Cancel_InTheMiddleOfABatch_TakesItBack()
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int applied = 0;
        var run = new TaskCompletionSource<AgentRun>(TaskCreationOptions.RunContinuationsAsynchronously);
        OperationRegistry registry = new OperationRegistryBuilder().AddCore().Add(new PauseModule(() =>
        {
            if (++applied == 1)
            {
                // The dry run that is made first to see what the batch does.
                return;
            }

            reached.SetResult();
            _ = run.Task.GetAwaiter().GetResult().Cancellation.Token.WaitHandle.WaitOne(RunTest.Patience);
        })).Build();
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "Before"))))
                .Turn(turn => turn.RespondWithFunctionCalls(
                    RunTest.Apply("b", RunTest.SetTitle("slide:256", "Half"), """{"op":"pause"}""", RunTest.SetTitle("slide:257", "Other half")),
                    RunTest.Apply("c", RunTest.SetTitle("slide:257", "Never")))),
            options => options with { Session = options.Session with { Operations = registry }, Approval = new ApprovalPolicy { Mode = ApprovalMode.None } }));
        (IAsyncEnumerator<AgentEvent> stream, RunStarted started) = await test.StartUntilAsync<RunStarted>();
        run.SetResult(test.Host.Runs.Find(TestHost.Ann, started.RunId));
        await reached.Task.WaitAsync(RunTest.Patience);
        await test.Host.CancelRunAsync(TestHost.Ann, started.RunId).AsTask().WaitAsync(RunTest.Patience);

        List<AgentEvent> events = await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, started.RunId));
        await stream.DisposeAsync();
        RunTest.AssertCancelled(events);
        CollectionAssert.AreEqual((string[])["Before", "Two"], await test.TitlesAsync());
        ToolCallResult[] results = [.. events.OfType<ToolCallResult>()];
        Assert.Contains("PSA0502", results[1].Result, "It says that the batch was taken back.");
        Assert.Contains("\"isDryRun\":false", results[1].Result);
        Assert.Contains("notExecuted", results[2].Result);
        AgentUiState state = await test.StateAsync();
        Assert.HasCount(1, state.Run!.Versions);
        Assert.AreEqual(state.Run.Versions[0], state.Workspace.Version);

        // The batch before stays, and a person can take it back.
        using (WorkspaceAccess access = await test.Host.Catalog().AcquireAsync(TestHost.Ann, test.Workspace, exclusive: true, CancellationToken.None))
        {
            Assert.IsNotNull(await access.UndoAsync(OriginScope.User(ChangeChannel.Web), CancellationToken.None));
        }

        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    /// <summary>
    /// A chat client or a tool that takes no notice of a cancellation does not hold up the end of the run: the run ends while they still hang, so the 200 ms do not
    /// depend on them.
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Cancel_ClientThatNeverReturns_EndsTheRun(bool blocksThread)
    {
        using var client = new HangingClient(blocksThread);
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(client));
        (IAsyncEnumerator<AgentEvent> stream, RunStarted started) = await test.StartUntilAsync<RunStarted>();
        await client.Reached.WaitAsync(RunTest.Patience);
        await test.Host.CancelRunAsync(TestHost.Ann, started.RunId).AsTask().WaitAsync(RunTest.Patience);
        Assert.IsFalse(client.HasReturned);
        RunTest.AssertCancelled(await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, started.RunId)));
        await stream.DisposeAsync();
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task Cancel_ExtraToolThatNeverReturns_EndsTheRun()
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var never = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        AIFunction tool = AIFunctionFactory.Create(
            () =>
            {
                reached.SetResult();
                return never.Task;
            },
            "hangs");
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("a", "hangs"))),
            options => options with { ExtraTools = [tool], Approval = new ApprovalPolicy { Mode = ApprovalMode.None } }));
        (IAsyncEnumerator<AgentEvent> stream, RunStarted started) = await test.StartUntilAsync<RunStarted>();
        await reached.Task.WaitAsync(RunTest.Patience);
        await test.Host.CancelRunAsync(TestHost.Ann, started.RunId).AsTask().WaitAsync(RunTest.Patience);
        await stream.DisposeAsync();
        await test.AssertFreeAsync();
        never.SetResult("too late");
        Assert.HasCount(3, await test.MessagesAsync());
    }

    [TestMethod]
    [DataRow("stream")]
    [DataRow("retry")]
    [DataRow("question")]
    public async Task Cancel_WhileTheRunWaits_EndsItWithinTheBound(string wait)
    {
        ChatScript script = wait switch
        {
            "stream" => new ChatScript().Turn(turn => turn.WaitForCancellation()),
            "retry" => new ChatScript().Turn(turn => turn.Throw(new IOException("The model is busy."))).Respond("Never."),
            _ => new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", """{"op":"deleteSlide","slides":["slide:256"]}"""))),
        };
        await using RunTest test = await RunTest.CreateAsync(script);

        // The hook of the test host would move the clock on, and the run would not wait for its next attempt.
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        test.Host.Runs.Hook = point =>
        {
            if (point == "retry")
            {
                waiting.SetResult();
            }
        };
        (IAsyncEnumerator<AgentEvent> stream, RunStarted started) = await test.StartSilentAsync();
        if (wait == "retry")
        {
            await waiting.Task.WaitAsync(RunTest.Patience);
        }
        else if (wait == "question")
        {
            while (await stream.MoveNextAsync().AsTask().WaitAsync(RunTest.Patience))
            {
            }
        }

        DateTimeOffset stopped = test.Kit.Clock.GetUtcNow();
        await test.Host.CancelRunAsync(TestHost.Ann, started.RunId).AsTask().WaitAsync(RunTest.Patience);
        await stream.DisposeAsync();
        List<AgentEvent> events = await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, started.RunId));
        string all = string.Join('\n', events);
        Assert.AreEqual(RunOutcome.Cancelled, Assert.IsInstanceOfType<RunFinished>(events[^1], all).Outcome, all);
        Assert.IsLessThanOrEqualTo(s_bound, events[^1].Time - stopped);
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task Stop_TheFirstReasonCounts()
    {
        using var cancellation = new RunCancellation(null);
        cancellation.Stop(RunStop.OutOfTime);
        cancellation.Stop(RunStop.Cancelled);
        Assert.AreEqual(RunStop.OutOfTime, cancellation.Reason);
        Assert.IsTrue(cancellation.Token.IsCancellationRequested);
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => Task.Run(() => cancellation.Checkpoint("x")));

        var ended = new RunCancellation(null);
        ended.Dispose();
        ended.Stop(RunStop.Cancelled);
        Assert.AreEqual(RunStop.Ended, ended.Reason);
    }

    private static ChatScript Script()
    {
        return new ChatScript()
            .Turn(turn => turn.Stream(
                new ChatResponseUpdate(ChatRole.Assistant, "I "),
                new ChatResponseUpdate(ChatRole.Assistant, "begin."),
                new ChatResponseUpdate(ChatRole.Assistant, [RunTest.Apply("a", RunTest.SetTitle("slide:256", "A"))])))
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("b", "describe_presentation"), RunTest.Apply("c", RunTest.SetTitle("slide:257", "B"))))
            .Respond("Done.");
    }

    private static async Task AssertInOrderAsync(RunTest test, List<AgentEvent> events)
    {
        // The deck has the batches whose change is in the run, whole, and the history can take each of them back.
        AgentUiState state = await test.StateAsync();
        Assert.AreEqual(RunState.Cancelled, state.Run!.State);
        string[] titles = await test.TitlesAsync();
        CollectionAssert.AreEqual(
            (string[])[state.Run.Versions.Count > 0 ? "A" : "One", state.Run.Versions.Count > 1 ? "B" : "Two"], titles);
        if (state.Run.Versions.Count > 0)
        {
            Assert.AreEqual(state.Run.Versions[^1], state.Workspace.Version);
        }

        Assert.AreEqual(state.Run.Versions.Count > 0, state.Workspace.CanUndo);
        Assert.IsTrue(state.Workspace.Saved);

        // The thread has what the subscribers saw: every text, and a result for every call.
        IReadOnlyList<ThreadMessage> messages = await test.MessagesAsync();
        string[] calls = [.. messages.OfType<AssistantMessage>().SelectMany(message => message.ToolCalls).Select(call => call.Id)];
        CollectionAssert.AreEqual(events.OfType<ToolCallStarted>().Select(item => item.ToolCallId).ToArray(), calls);
        CollectionAssert.AreEqual(calls, messages.OfType<ToolResultMessage>().Select(message => message.ToolCallId).ToArray());
        Assert.AreEqual(
            string.Concat(events.OfType<TextDelta>().Select(item => item.Text)), string.Concat(messages.OfType<AssistantMessage>().Select(message => message.Text)));
        await test.AssertFreeAsync();
    }

    internal sealed record PauseOperation() : DeckOperation("pause");

    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
    [JsonSerializable(typeof(PauseOperation))]
    internal sealed partial class PauseJsonContext : JsonSerializerContext;

    private sealed class PauseModule(Action pause) : IOperationModule
    {
        public string Name => "Pause";

        public IReadOnlyList<OperationDescriptor> Operations { get; } =
        [
            new OperationDescriptor<PauseOperation>(
                "pause",
                "Shapes",
                OperationFlags.None,
                PauseJsonContext.Default.PauseOperation,
                static () => JsonElement.Parse("""{ "type": "object", "additionalProperties": false, "required": ["op"], "properties": { "op": { "type": "string" }, "id": { "type": "string" }, "as": { "type": "string" } } }"""),
                static (_, _) => { },
                (_, context) => pause()),
        ];
    }

    private sealed class HangingClient(bool blocksThread) : IChatClient
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _never = new();
        private readonly TaskCompletionSource _neverAsync = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Task Reached => _reached.Task;

        internal bool HasReturned { get; private set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            _reached.SetResult();
            if (blocksThread)
            {
                _never.Wait(CancellationToken.None);
            }
            else
            {
                await _neverAsync.Task;
            }

            HasReturned = true;
            yield break;
        }

        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            return null;
        }

        public void Dispose()
        {
            _never.Set();
            _ = _neverAsync.TrySetResult();
        }
    }
}
