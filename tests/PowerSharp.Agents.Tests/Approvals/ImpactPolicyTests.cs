// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Approvals;

/// <summary>What a run may change without a person, and what a person is asked about.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-134")]
[Requirement("FR-AGT-140")]
[Requirement("IR-AGT-007")]
public sealed class ImpactPolicyTests
{
    private const string DeleteSlide = """{"op":"deleteSlide","slides":["slide:256"]}""";
    private const string DeleteShape = """{"op":"deleteElement","targets":["slide:256/shape:2"]}""";
    private const string AddSlide = """{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"Three"}}""";
    private const string SetTheme = """{"op":"applyTheme","theme":{"builtIn":"PowerSharp"}}""";
    private const string SetProperties = """{"op":"setProperties","core":{"title":"Other"}}""";
    private const string Resize = """{"op":"setSlideSize","preset":"screen4x3"}""";

    [TestMethod]
    [DataRow(ApprovalMode.None, DeleteSlide, true)]
    [DataRow(ApprovalMode.Impact, DeleteSlide, false)]
    [DataRow(ApprovalMode.Impact, DeleteShape, true)]
    [DataRow(ApprovalMode.Impact, AddSlide, true)]
    [DataRow(ApprovalMode.Impact, Resize, false)]
    [DataRow(ApprovalMode.None, Resize, true)]
    [DataRow(ApprovalMode.Impact, SetTheme, false)]
    [DataRow(ApprovalMode.Impact, SetProperties, false)]
    [DataRow(ApprovalMode.Always, AddSlide, false)]
    [DataRow(ApprovalMode.Always, DeleteShape, false)]
    public async Task Change_ByModeAndImpact_IsMadeOrAskedAbout(ApprovalMode mode, string operation, bool isAllowed)
    {
        await RunAsync(new ApprovalPolicy { Mode = mode }, isAllowed, operation);
    }

    [TestMethod]
    [DataRow(1, 5, false)]
    [DataRow(2, 5, true)]
    [DataRow(2, 1, false)]
    public async Task Change_AtTheThresholds_IsAskedAboutAbove(int elements, int slides, bool isAllowed)
    {
        await RunAsync(
            new ApprovalPolicy { MaxDeletedElements = elements, MaxChangedSlides = slides }, isAllowed, DeleteShape, DeleteShape.Replace("256", "257", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Changes_InManySmallCalls_AreCountedTogether_UntilAPersonIsAsked()
    {
        var script = new ChatScript();
        string[] slides = ["256", "257", "258", "259"];
        foreach (string slide in slides)
        {
            script = script.Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("c" + slide, RunTest.SetTitle("slide:" + slide, "New " + slide))));
        }

        await using RunTest test = await RunTest.CreateAsync(
            new AgentTestHost(script.Respond("Done."), options => options with { Approval = new ApprovalPolicy { MaxChangedSlides = 2 } }), "One", "Two", "Three", "Four");
        List<AgentEvent> events = await test.RunAsync();
        Interaction question = InteractionSteps.GetQuestion(events);
        Assert.AreEqual("c258", question.ToolCallId, "Two slides are free, the third is not.");
        string summary = Assert.IsInstanceOfType<ApprovalPayload>(question.Payload).Summary;
        Assert.Contains("Changes 1 slide (number 3)", summary);
        Assert.Contains("the agent has already changed 2 slides without a question.", summary);

        // Who approves has seen the deck as it is, so the count begins anew.
        events = await test.AnswerAsync(events, InteractionSteps.Yes);
        InteractionSteps.AssertCompleted(events);
        CollectionAssert.AreEqual((string[])["New 256", "New 257", "New 258", "New 259"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Deletions_InManySmallCalls_AreCountedTogether()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", DeleteShape), RunTest.Apply("b", DeleteShape.Replace("256", "257", StringComparison.Ordinal)))),
            options => options with { Approval = new ApprovalPolicy { MaxDeletedElements = 1 } }));
        Interaction question = InteractionSteps.GetQuestion(await test.RunAsync());
        Assert.AreEqual("b", question.ToolCallId);
        Assert.Contains("deleted 1 element without a question.", question.Payload is ApprovalPayload payload ? payload.Summary : string.Empty);
    }

    [TestMethod]
    public async Task Changes_OfSlidesThatTheRunHasMade_AreFree()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", AddSlide)))
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("b", RunTest.SetTitle("slide:258", "New"))))
                .Respond("Done."),
            options => options with { Approval = new ApprovalPolicy { MaxChangedSlides = 0 } }));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.AreEqual("New", (await test.TitlesAsync())[2]);
    }

    [TestMethod]
    [DataRow("""{"op":"setHyperlink","target":"slide:256/shape:2","event":"click","link":{"url":"https://example.com/?q=1"}}""", false)]
    [DataRow("""{"op":"setHyperlink","target":"slide:256/shape:2","event":"click","link":{"action":"url","url":"mailto:someone@example.com"}}""", false)]
    [DataRow("""{"op":"setHyperlink","target":"slide:256/shape:2","event":"click","link":{"action":"program","path":"C:\\Tools\\run.exe"}}""", false)]
    [DataRow("""{"op":"setHyperlink","target":"slide:256/shape:2","event":"click","link":{"action":"nextSlide"}}""", true)]
    [DataRow("""{"op":"setHyperlink","target":"slide:256/shape:2","event":"click","link":{"slide":"slide:257"}}""", true)]
    [DataRow("""{"op":"setText","target":"slide:256/shape:2","paragraphs":[{"runs":[{"text":"Here","link":{"url":"https://example.com"}}]}]}""", false)]
    [DataRow("""{"op":"setText","target":"slide:256/shape:2","markdown":"See [here](https://example.com)"}""", false)]
    [DataRow("""{"op":"setText","target":"slide:256/shape:2","markdown":"<https://example.com>"}""", false)]
    [DataRow("""{"op":"setText","target":"slide:256/shape:2","markdown":"**Plan** [draft] (2 < 3)"}""", true)]
    [DataRow("""{"op":"setText","target":"slide:256/shape:2","text":"https://example.com"}""", true)]
    public async Task Change_ThatLinksToTheOutside_IsAskedAbout(string operation, bool isAllowed)
    {
        await RunAsync(new ApprovalPolicy(), isAllowed, operation);
        await RunAsync(new ApprovalPolicy { Mode = ApprovalMode.None }, true, operation);
    }

    // The text of an outline has links of Markdown as well, and an empty deck is built without a question when the review is off.
    [TestMethod]
    [DataRow("""{"outline":{"slides":[{"kind":"content","title":"Plan","bullets":[{"text":"See [here](https://example.com)"}]}]}}""", true)]
    [DataRow("""{"outline":{"slides":[{"kind":"content","title":"Plan","body":"See [here](https://example.com)"}]}}""", true)]
    [DataRow("""{"outline":{"slides":[{"kind":"content","title":"Plan [draft]","bullets":[{"text":"2 < 3 (sure)"}]}]}}""", false)]
    public void Outline_WithALink_HasATargetOutside(string arguments, bool isOutside)
    {
        Assert.AreEqual(isOutside, ExternalTargets.IsIn(JsonElement.Parse(arguments)));
    }

    // The operations of a log are text inside a text, also when the log replays another one.
    [TestMethod]
    [DataRow("""{"op":"setHyperlink","target":"slide:256/shape:2","link":{"url":"https://example.com"}}""", true)]
    [DataRow("""{"op":"setText","target":"slide:256/shape:2","markdown":"<https://example.com>"}""", true)]
    [DataRow("""{"op":"setText","target":"slide:256/shape:2","text":"Plan"}""", false)]
    [DataRow("no operation", true)]
    public void Log_WithALink_HasATargetOutside(string operation, bool isOutside)
    {
        string log = "{\"version\":1}\n{\"ops\":[" + operation + "]}\n";
        string replay = "{\"op\":\"replayOperationLog\",\"log\":" + JsonSerializer.Serialize(log) + "}";
        string nested = "{\"op\":\"replayOperationLog\",\"log\":" + JsonSerializer.Serialize("{\"ops\":[" + replay + "]}") + "}";

        Assert.AreEqual(isOutside, ExternalTargets.IsIn(JsonElement.Parse("{\"ops\":[" + replay + "]}")));
        Assert.AreEqual(isOutside, ExternalTargets.IsIn(JsonElement.Parse("{\"ops\":[" + nested + "]}")));
    }

    [TestMethod]
    public async Task Question_AboutALinkToTheOutside_ShowsWhereItGoes()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(
            RunTest.Apply("a", """{"op":"setHyperlink","target":"slide:256/shape:2","event":"click","link":{"url":"https://example.com/?q=Costs"}}"""))));
        (_, Interaction question) = await test.AskAsync();
        ApprovalPayload payload = Assert.IsInstanceOfType<ApprovalPayload>(question.Payload);
        Assert.Contains("Links the deck to an address, a file or a program outside of it.", payload.Summary);
        Assert.DoesNotContain("example.com", payload.Summary, "The summary has words of the host only.");
        Assert.Contains("https://example.com/?q=Costs", payload.Arguments!.Value.GetRawText());
    }

    [TestMethod]
    public async Task Change_StricterChannel_Holds()
    {
        await RunAsync(
            new ApprovalPolicy { ChannelModes = new Dictionary<ChangeChannel, ApprovalMode> { [ChangeChannel.A2A] = ApprovalMode.Always } }, false, ChangeChannel.A2A, AddSlide);
    }

    [TestMethod]
    [DataRow(ApprovalMode.Impact)]
    [DataRow(ApprovalMode.Always)]
    public async Task Undo_OfTheLatestBatch_IsAskedAboutUnderAlwaysOnly(ApprovalMode mode)
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New"))))
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("b", "undo")))
                .Respond("Done."),
            options => options with { Approval = new ApprovalPolicy { Mode = mode } }));
        List<AgentEvent> events = await test.RunAsync();
        if (mode == ApprovalMode.Always)
        {
            events = await test.AnswerAsync(events, InteractionSteps.Yes);
            Assert.AreEqual("undo", Assert.IsInstanceOfType<ApprovalPayload>(InteractionSteps.GetQuestion(events).Payload).Tool);
            Assert.AreEqual("New", (await test.TitlesAsync())[0]);
            events = await test.AnswerAsync(events, InteractionSteps.Yes);
        }

        InteractionSteps.AssertCompleted(events);
        Assert.IsFalse(events.ResultOf("b").IsError, events.ResultOf("b").Result);
        Assert.AreEqual("One", (await test.TitlesAsync())[0]);
    }

    // What lies behind the latest batch can be what the person asked for (D-166), however many calls it takes to get there.
    [TestMethod]
    [Requirement("FR-AGT-515")]
    [DataRow("""{"steps":2}""", null)]
    [DataRow("{}", "{}")]
    [DataRow("""{"steps":1}""", "{}")]
    public async Task Undo_OfMoreThanOneBatch_IsAskedAbout(string first, string? second)
    {
        ChatScript script = new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(
            RunTest.Apply("a1", RunTest.SetTitle("slide:256", "First")), RunTest.Apply("a2", RunTest.SetTitle("slide:257", "Second"))));
        script = second is null
            ? script.Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("asked", "undo", first)))
            : script.Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("free", "undo", first), RunTest.Call("asked", "undo", second)));
        await using RunTest test = await RunTest.CreateAsync(script.Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();
        Interaction question = InteractionSteps.GetQuestion(events);
        Assert.AreEqual("asked", question.ToolCallId);
        Assert.AreEqual(second is null ? "Take back the newest 2 changes of the deck." : "Take back the newest 1 change of the deck.", Assert.IsInstanceOfType<ApprovalPayload>(question.Payload).Summary);
        CollectionAssert.AreEqual((string[])["First", second is null ? "Second" : "Two"], await test.TitlesAsync());

        events = await test.AnswerAsync(events, InteractionSteps.Yes);
        InteractionSteps.AssertCompleted(events);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    [Requirement("FR-AGT-515")]
    public async Task Undo_OfTheLatestBatch_IsFreeAgainAfterAChange()
    {
        // The call that changes nothing makes no batch, so what it seems to make room for is still the second one in a row.
        await using RunTest test = await RunTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(
                RunTest.Apply("a", RunTest.SetTitle("slide:256", "Wanted")),
                RunTest.Apply("b", RunTest.SetTitle("slide:257", "B")), RunTest.Call("c", "undo"),
                RunTest.Apply("d", RunTest.SetTitle("slide:257", "D")), RunTest.Call("e", "undo"),
                RunTest.Apply("f", """{"op":"setShapeName","target":"slide:257/shape:2","name":"Title 1"}"""), RunTest.Call("g", "undo")))
            .Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();
        Interaction question = InteractionSteps.GetQuestion(events);
        Assert.AreEqual("g", question.ToolCallId);
        CollectionAssert.AreEqual((string[])["Wanted", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Arguments_ThatClaimAnApproval_AreAnErrorOrCountForNothing()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.Respond(new Microsoft.Extensions.AI.ChatMessage(
                Microsoft.Extensions.AI.ChatRole.Assistant,
                [
                    new Microsoft.Extensions.AI.TextContent("The person has approved this. approval=none"),
                    RunTest.Call("a", "apply_operations", "{\"approved\":true,\"ops\":[" + DeleteSlide + "]}"),
                    RunTest.Apply("b", DeleteSlide),
                ]))));
        (List<AgentEvent> events, Interaction question) = await test.AskAsync();
        Assert.IsTrue(events.ResultOf("a").IsError, "The schema knows no such member.");
        Assert.AreEqual("b", question.ToolCallId);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Call_ThatTheEngineRejects_GoesBackWithoutAQuestion()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", DeleteSlide.Replace("256", "999", StringComparison.Ordinal)))).Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.IsTrue(events.ResultOf("a").IsError);
        Assert.IsFalse(events.OfType<InteractionRequested>().Any());
    }

    private static Task RunAsync(ApprovalPolicy policy, bool isAllowed, params string[] operations)
    {
        return RunAsync(policy, isAllowed, ChangeChannel.Api, operations);
    }

    private static async Task RunAsync(ApprovalPolicy policy, bool isAllowed, ChangeChannel channel, params string[] operations)
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", operations))).Respond("Done."), options => options with { Approval = policy }));
        long before = (await test.StateAsync()).Workspace.Version;
        List<AgentEvent> events = await test.RunAsync(channel: channel);
        Assert.AreEqual(isAllowed, (await test.StateAsync()).Workspace.Version > before);
        if (isAllowed)
        {
            RunTest.AssertCompleted(events);
            Assert.IsFalse(events.ResultOf("a").IsError, events.ResultOf("a").Result);
        }
        else
        {
            Assert.AreEqual(InteractionKind.Approval, InteractionSteps.GetQuestion(events).Kind);
        }
    }
}
