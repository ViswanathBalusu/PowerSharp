// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.Tests.Events;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-AGT-003")]
[Requirement("FR-AGT-092")]
[Requirement("FR-AGT-104")]
public sealed class AgentEventContractTests
{
    private const string RunId = "r_00000000000000000000000000000001";

    private static readonly DateTimeOffset s_time = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    public static IEnumerable<string> Names => Samples().Select(item => item.GetType().Name);

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void ToJson_EachEvent_HasItsGoldenForm(string name)
    {
        AgentEvent item = Samples().Single(sample => sample.GetType().Name == name) with { Sequence = 7, RunId = RunId, Time = s_time };
        string json = item.ToJson();

        // A person reads the golden file; what a client gets is compact.
        using var document = JsonDocument.Parse(json);
        Assert.AreEqual("type", document.RootElement.EnumerateObject().First().Name);
        Assert.DoesNotContain('\n', json);
        Snapshot.Match(json, name, ".json");
    }

    [TestMethod]
    public void Samples_CoverEveryEvent()
    {
        Type[] events = [.. typeof(AgentEvent).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(AgentEvent)))];
        CollectionAssert.AreEquivalent(events, Samples().Select(item => item.GetType()).ToArray());
        foreach (Type type in events)
        {
            Assert.IsTrue(type.IsSealed, type.Name);
            Assert.IsEmpty(type.GetConstructors(), type.Name + " can be made by anybody.");
            foreach (PropertyInfo property in type.GetProperties().Where(property => property.SetMethod is not null))
            {
                Assert.IsFalse(property.SetMethod!.IsPublic, type.Name + "." + property.Name + " can be set by anybody.");
            }
        }
    }

    [TestMethod]
    public async Task Log_ManyAtOnce_NumbersWithoutGapsForEverybody()
    {
        var log = new RunEventLog(RunId, AgentHostLimits.Default, new TestClock());
        using RunEventLog.Subscription first = log.Subscribe(0);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (int i = 0; i < 50; i++)
            {
                log.Add(new StepStarted("lint"));
            }
        })));
        using RunEventLog.Subscription second = log.Subscribe(150);
        log.End(Finished());
        log.Add(new StepStarted("too late"));

        CollectionAssert.AreEqual(Enumerable.Range(1, 401).Select(number => (long)number).ToArray(), await NumbersAsync(first));
        CollectionAssert.AreEqual(Enumerable.Range(151, 251).Select(number => (long)number).ToArray(), await NumbersAsync(second));
        Assert.AreEqual(401, log.Last);
    }

    [TestMethod]
    public async Task Log_EventsGone_BeginsWithTheState()
    {
        var log = new RunEventLog(RunId, new AgentHostLimits { MaxRetainedRunEvents = 3 }, new TestClock());
        log.Add(new StateSnapshot(State(1)), State(1));
        for (int i = 0; i < 5; i++)
        {
            log.Add(new StepStarted("lint"));
        }

        log.Add(new StateDelta(new StatePatch("[]"u8.ToArray())), State(2));
        using (RunEventLog.Subscription running = log.Subscribe(1))
        {
            log.Add(new StepFinished("lint"));
            StateSnapshot snapshot = Assert.IsExactInstanceOfType<StateSnapshot>(await running.Queue.TakeAsync(CancellationToken.None));
            Assert.AreEqual((7L, 2L), (snapshot.Sequence, snapshot.State.Seq));
            Assert.AreEqual(8, (await running.Queue.TakeAsync(CancellationToken.None))!.Sequence);
        }

        // Those that the log still has come one by one, without a snapshot.
        using (RunEventLog.Subscription near = log.Subscribe(5))
        {
            Assert.AreEqual(6, (await near.Queue.TakeAsync(CancellationToken.None))!.Sequence);
        }

        log.End(Finished());
        foreach (long after in (long[])[0, 1, 99, -5])
        {
            using RunEventLog.Subscription ended = log.Subscribe(after);
            Assert.IsExactInstanceOfType<StateSnapshot>(await ended.Queue.TakeAsync(CancellationToken.None));
            RunFinished last = Assert.IsExactInstanceOfType<RunFinished>(await ended.Queue.TakeAsync(CancellationToken.None));
            Assert.AreEqual(9, last.Sequence);
            Assert.IsNull(await ended.Queue.TakeAsync(CancellationToken.None));
        }

        using RunEventLog.Subscription complete = log.Subscribe(9);
        Assert.IsNull(await complete.Queue.TakeAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task Log_ManyBytes_KeepsTheLastEvent()
    {
        var log = new RunEventLog(RunId, new AgentHostLimits { MaxRetainedRunBytes = 1_000 }, new TestClock());
        log.Add(new StateSnapshot(State(1)), State(1));
        for (int i = 0; i < 20; i++)
        {
            log.Add(new ToolCallResult("m_9", "a", "find_text", new string('x', 2_000), false));
        }

        log.End(Finished());
        using RunEventLog.Subscription late = log.Subscribe(3);
        Assert.IsExactInstanceOfType<StateSnapshot>(await late.Queue.TakeAsync(CancellationToken.None));
        Assert.IsExactInstanceOfType<RunFinished>(await late.Queue.TakeAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task Log_SlowSubscriber_EndsAlone()
    {
        var log = new RunEventLog(RunId, new AgentHostLimits { MaxQueuedEvents = 5 }, new TestClock());
        using RunEventLog.Subscription slow = log.Subscribe(0);
        using RunEventLog.Subscription quick = log.Subscribe(0);
        for (int i = 1; i <= 10; i++)
        {
            log.Add(new StepStarted("lint"));
            Assert.AreEqual(i, (await quick.Queue.TakeAsync(CancellationToken.None))!.Sequence);
        }

        Assert.IsNull(await slow.Queue.TakeAsync(CancellationToken.None));
    }

    [TestMethod]
    public void Size_EachEvent_IsNotFarBelowItsJson()
    {
        foreach (AgentEvent item in Samples())
        {
            AgentEvent sent = item with { Sequence = 7, RunId = RunId, Time = s_time };
            Assert.IsGreaterThanOrEqualTo(Encoding.UTF8.GetByteCount(sent.ToJson()) / 3, sent.Size, item.GetType().Name);
        }
    }

    [TestMethod]
    public async Task Run_Events_HaveOneOrder()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New")))).Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        List<AgentEvent> again = await RunTest.ReadAsync(test.Host.AttachAsync(TestHost.Ann, events[0].RunId));
        CollectionAssert.AreEqual(events.Select(item => item.ToJson()).ToArray(), again.Select(item => item.ToJson()).ToArray());
    }

    private static async Task<long[]> NumbersAsync(RunEventLog.Subscription subscription)
    {
        var numbers = new List<long>();
        while (await subscription.Queue.TakeAsync(CancellationToken.None) is { } item)
        {
            numbers.Add(item.Sequence);
        }

        return [.. numbers];
    }

    private static RunFinished Finished()
    {
        return new RunFinished(RunOutcome.Completed, [], new RunUsage());
    }

    private static AgentUiState State(long number)
    {
        return new AgentUiState
        {
            Seq = number,
            Workspace = new WorkspaceSummary("w_1", "Plan", 3, "abc-3", new SlideDimensions(12192000, 6858000), true, false, true, null),
            Lint = new LintSummary(new LintCounts(0, 0, 0), false, []),
        };
    }

    private static AgentEvent[] Samples()
    {
        var question = new Interaction(
            "i_1",
            InteractionKind.Approval,
            "Make this change to the deck?",
            "Deletes 1 slide (number 3).",
            ResponseSchemas.Approval,
            s_time.AddMinutes(30),
            new ApprovalPayload("apply_operations", "Deletes 1 slide (number 3).", [new SlideImpact(ElementRef.Parse("slide:258"), SlideChangeKind.Deleted, 3, 0, 0, 0)], 7, "00ff"),
            "call_1");
        var usage = new RunUsage(3, 7, 18234, 912);
        return
        [
            new RunStarted("t_1", ChangeChannel.AgUi, isResumed: false),
            new TextStarted("m_1"),
            new TextDelta("m_1", "Größe <b> 😀 \"quoted\"\n"),
            new TextEnded("m_1"),
            new ReasoningStarted("m_2"),
            new ReasoningDelta("m_2", "The person wants <b>one</b> slide."),
            new ReasoningEnded("m_2"),
            new ToolCallStarted("call_1", "apply_operations", "m_1"),
            new ToolCallArgs("call_1", """{"ops":[]}"""),
            new ToolCallEnded("call_1"),
            new ToolCallResult("m_3", "call_1", "apply_operations", """{"status":"applied"}""", isError: false),
            new StepStarted("render"),
            new StepFinished("render"),
            new StateSnapshot(State(5)),
            new StateDelta(new StatePatch("""[{"op":"replace","path":"/seq","value":6}]"""u8.ToArray())),
            new MessagesSnapshot([new UserMessage("m_1", s_time, RunId, "Hello", ["u_1"]), new AssistantMessage("m_2", s_time, RunId, "", [new ThreadToolCall("call_1", "undo", "{}")]),
                new ToolResultMessage("m_3", s_time, RunId, "call_1", "{}")]),
            new InteractionRequested(question),
            new InteractionResolved("i_1", InteractionStatus.Resolved),
            new ArtifactCreated(new ArtifactSummary("a_1", "Plan.pdf", "application/pdf", 12345) { Version = 3 }),
            new RunFinished(RunOutcome.Waiting, [question], usage),
            new RunFailed("PSA4108", "The run was stopped.", "Ask for less.", usage with { DurationMs = 600000 }),
        ];
    }
}
