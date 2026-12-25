// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text;
using System.Text.Json;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-200")]
[Requirement("FR-AGT-213")]
public sealed class EventMapperTests
{
    private static readonly RunUsage s_before = new(InputTokens: 100, OutputTokens: 10);

    [TestMethod]
    public async Task Events_OfTheHost_HaveTheirGoldenForm()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(
            AgUiTest.Call("call-q", "ask_user", """{"title":"Audience?","options":[{"id":"a","label":"The board"},{"id":"b","label":"The team"}]}"""))));
        AgUiStream stream = await test.StreamAsync(test.Input("Ask me."));
        var asked = (RunFinished)await LastAsync(test, stream);
        AgentUiState state = await test.StateAsync();
        var usage = new RunUsage(InputTokens: 150, OutputTokens: 12);
        AgentEvent[] events =
        [
            Make<RunStarted>("host-thread", ChangeChannel.AgUi, false),
            Make<StepStarted>("Plan"),
            Make<TextStarted>("m1"),
            Make<TextDelta>("m1", "Hello, \"wörld\"\n"),
            Make<TextDelta>("m1", ""),
            Make<TextEnded>("m1"),
            Make<ToolCallStarted>("c1", "apply_operations", "m1"),
            Make<ToolCallArgs>("c1", "{\"ops\":"),
            Make<ToolCallArgs>("c1", "[]}"),
            Make<ToolCallEnded>("c1"),
            Make<ToolCallResult>("r1", "c1", "apply_operations", "{\"version\":2}", false),
            Make<ToolCallResult>("r2", "c2", "render_slide", "{\"code\":\"PSA2001\"}", true),
            Make<StepFinished>("Plan"),
            Make<MessagesSnapshot>((IReadOnlyList<ThreadMessage>)await test.MessagesAsync()),
            Make<ArtifactCreated>(new ArtifactSummary("artifact-1", "Deck.pdf", "application/pdf", 1234) { Version = 7 }),
            Make<InteractionRequested>(asked.Interactions[0]),
            Make<InteractionResolved>(asked.Interactions[0].Id, InteractionStatus.Resolved),
            Make<RunFinished>(RunOutcome.Completed, Array.Empty<Interaction>(), usage),
            Make<RunFinished>(RunOutcome.Cancelled, Array.Empty<Interaction>(), s_before),
            Make<RunFinished>(RunOutcome.Waiting, asked.Interactions, usage),
            Make<RunFailed>("PSA4108", "The run has used its budget.", "Start another run.", usage),
            Make<RunFailed>("PSA3809", "The run has failed.", null!, s_before),
        ];

        // Every kind of event is here, or in the tests of the state and of the reasoning.
        CollectionAssert.AreEquivalent(
            typeof(AgentEvent).Assembly.GetTypes().Where(type => type.BaseType == typeof(AgentEvent) && type != typeof(StateSnapshot) && type != typeof(StateDelta)
                && type != typeof(ReasoningStarted) && type != typeof(ReasoningDelta) && type != typeof(ReasoningEnded)).ToArray(),
            events.Select(item => item.GetType()).Distinct().ToArray());
        var mapper = new EventMapper("client-thread", "client-run", new StateEvents(null), s_before);
        var golden = new StringBuilder();
        foreach (AgentEvent item in events)
        {
            AgUiEvent? mapped = item switch
            {
                RunFinished end => mapper.Finish(end),
                RunFailed end => mapper.Finish(end),
                _ => mapper.Map(item),
            };
            string json = mapped is null ? "nothing" : Encoding.UTF8.GetString(AgUiJson.Write(mapped));
            if (mapped is not null)
            {
                IReadOnlyList<string> errors = SpecSchema.Instance.Validate(JsonElement.Parse(json));
                Assert.IsEmpty(errors, string.Join('\n', errors) + "\n" + json);
            }

            _ = golden.Append(item.GetType().Name).Append(": ").Append(json).Append('\n');
        }

        Assert.IsEmpty(mapper.Close());
        Assert.IsNotEmpty(state.Slides);
        Snapshot.Match(golden.ToString(), "events");
    }

    [TestMethod]
    [Requirement("FR-AGT-202")]
    public void Close_EndsWhatIsOpenOnce()
    {
        var mapper = new EventMapper("t", "r", new StateEvents(null));
        _ = mapper.Map(Make<StepStarted>("Outer"));
        _ = mapper.Map(Make<StepStarted>("Inner"));
        _ = mapper.Map(Make<TextStarted>("m1"));
        _ = mapper.Map(Make<ToolCallStarted>("c1", "apply_operations", "m1"));
        CollectionAssert.AreEqual(
            (AgUiEvent[])[new TextMessageEndEvent("m1"), new ToolCallEndEvent("c1"), new StepFinishedEvent("Inner"), new StepFinishedEvent("Outer")], mapper.Close().ToArray());
        Assert.IsEmpty(mapper.Close());
        Assert.IsNull(mapper.Map(Make<TextEnded>("m1")), "An end that comes late is not sent twice.");
        Assert.IsNull(mapper.Map(Make<ToolCallEnded>("c1")));
        Assert.IsNull(mapper.Map(Make<StepFinished>("Outer")));
    }

    private static async Task<AgentEvent> LastAsync(AgUiTest test, AgUiStream stream)
    {
        string run = stream.State!.Value.GetProperty("run").GetProperty("id").GetString()!;
        AgentEvent? last = null;
        await foreach (AgentEvent item in test.Host.AttachAsync(AgUiTest.Ann, run))
        {
            last = item;
            if (item is RunFinished)
            {
                break;
            }
        }

        return last!;
    }

    // Only the host makes events, and some kinds come from parts of it that are not there yet.
    private static T Make<T>(params object[] arguments)
        where T : AgentEvent
    {
        ConstructorInfo constructor = Assert.ContainsSingle(typeof(T).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Where(item => item.IsAssembly));
        return (T)constructor.Invoke(arguments);
    }
}
