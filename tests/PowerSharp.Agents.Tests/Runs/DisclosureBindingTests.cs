// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;
using PowerSharp.Disclosure;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

/// <summary>What a run changes is reported as the work of a model, and nothing else is (T41.16.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-103")]
[Requirement("FR-AIS-207")]
public sealed class DisclosureBindingTests
{
    private const string AddSlide = """{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"New"}}""";

    [TestMethod]
    public async Task EveryBatchOfARun_IsReportedOnce_AndWhatAPersonDoesIsNot()
    {
        var hook = new RecordingHook();
        await using RunTest test = await StartAsync(hook, Script());

        // The person changes the deck between the second batch and the third, and before and after the run.
        await test.UserEditAsync("slide:257", "Before the run");
        Action<string> next = test.Host.Runs.Hook!;
        int models = 0;
        test.Host.Runs.Hook = point =>
        {
            next(point);
            if (point == "model" && ++models == 3)
            {
                test.UserEditAsync("slide:257", "During the run").GetAwaiter().GetResult();
            }
        };
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        await test.UserEditAsync("slide:257", "After the run");
        CollectionAssert.AreEqual((string[])["A", "After the run", "B"], await test.TitlesAsync());

        string run = ((RunStarted)events[0]).RunId;
        Assert.HasCount(3, hook.Sets);
        foreach (AiChangeSet set in hook.Sets)
        {
            Assert.AreEqual("agentRun:" + run, set.Feature);
            Assert.AreEqual("scripted-model", set.ModelId);
            Assert.AreEqual(test.Kit.Clock.GetUtcNow(), set.Time);
        }

        CollectionAssert.AreEqual((string[])["Edited slide:256/shape:2"], Describe(hook.Sets[0]));
        Assert.Contains("Generated slide:258", Describe(hook.Sets[1]));
        CollectionAssert.AreEqual((string[])["Edited slide:258/shape:2"], Describe(hook.Sets[2]));
        Assert.HasCount(3, (await test.StateAsync()).Run!.Versions);
    }

    [TestMethod]
    public async Task Marks_ComeAndGoWithTheChange()
    {
        await using RunTest test = await StartAsync(new ProvenanceDisclosureHook(), Script());
        RunTest.AssertCompleted(await test.RunAsync());
        Assert.HasCount(1, (await MarksAsync(test)).Select(set => set.Feature).Distinct());
        for (int i = 0; i < 3; i++)
        {
            Assert.IsNotEmpty(await MarksAsync(test));
            using WorkspaceAccess access = await test.Host.Catalog().AcquireAsync(TestHost.Ann, test.Workspace, exclusive: true, CancellationToken.None);
            Assert.IsNotNull(await access.UndoAsync(OriginScope.User(ChangeChannel.Web), CancellationToken.None));
        }

        Assert.IsEmpty(await MarksAsync(test));
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task HookThatFails_TakesTheChangeBack()
    {
        var hook = new RecordingHook { Failure = new InvalidOperationException("The mark cannot be made.") };
        await using RunTest test = await StartAsync(hook, new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "A")))).Respond("Sorry."));
        long version = (await test.StateAsync()).Workspace.Version;
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.IsTrue(events.OfType<ToolCallResult>().Single().IsError);
        AgentUiState state = await test.StateAsync();
        Assert.AreEqual(version, state.Workspace.Version);
        Assert.IsEmpty(state.Run!.Versions);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task WithoutAHook_NothingIsMarked()
    {
        await using RunTest test = await StartAsync(null, Script());
        RunTest.AssertCompleted(await test.RunAsync());
        CollectionAssert.AreEqual((string[])["A", "Two", "B"], await test.TitlesAsync());
        Assert.IsEmpty(await MarksAsync(test));
    }

    private static Task<RunTest> StartAsync(IAiDisclosureHook? hook, ChatScript script)
    {
        return RunTest.CreateAsync(new AgentTestHost(script, options => options with { Disclosure = hook }));
    }

    // Three batches: a text, a new slide, and the text of the new slide.
    private static ChatScript Script()
    {
        return new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "A"))))
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("b", AddSlide)))
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("look", "describe_presentation")))
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("c", RunTest.SetTitle("slide:258", "B"))))
            .Respond("Done.");
    }

    private static string[] Describe(AiChangeSet set)
    {
        return [.. set.Changes.Select(change => change.Kind + " " + change.Ref)];
    }

    private static async Task<IReadOnlyList<AiChangeSet>> MarksAsync(RunTest test)
    {
        using WorkspaceAccess access = await test.Host.Catalog().AcquireAsync(TestHost.Ann, test.Workspace, exclusive: false, CancellationToken.None);
        return await access.ReadAsync(AiContentMarking.GetChangeSets, CancellationToken.None);
    }

    private sealed class RecordingHook : IAiDisclosureHook
    {
        internal List<AiChangeSet> Sets { get; } = [];

        internal Exception? Failure { get; init; }

        public void OnChanged(Presentation presentation, AiChangeSet changeSet)
        {
            // Every element is there when the hook is told of it.
            foreach (AiChange change in changeSet.Changes)
            {
                Assert.IsTrue(RefResolver.Default.TryResolve(presentation, change.Ref, out _, out _), change.Ref.ToString());
            }

            Sets.Add(changeSet);
            if (Failure is not null)
            {
                throw Failure;
            }
        }
    }
}
