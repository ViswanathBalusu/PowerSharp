// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Approvals;

/// <summary>A deck from an outline that a person has seen.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-138")]
public sealed class OutlineReviewTests
{
    private const string Outline = """{"slides":[{"kind":"title","title":"Plan"},{"kind":"bullets","title":"Goals","bullets":[{"text":"Grow"}]}]}""";
    private const string Edited = """{"approved":true,"editedArgs":{"outline":{"slides":[{"kind":"title","title":"Mine"}]}}}""";

    [TestMethod]
    public async Task Approved_ReplacesTheSlidesInOneChange()
    {
        await using RunTest test = await RunTest.CreateAsync(Script());
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        Assert.AreEqual(InteractionKind.OutlineReview, question.Kind);
        var payload = (OutlineReviewPayload)question.Payload;
        Assert.AreEqual(Outline, payload.Outline.GetRawText());
        Assert.AreEqual(2, payload.ReplacedSlides);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());

        List<AgentEvent> events = await test.AnswerAsync(asked, InteractionSteps.Yes);
        InteractionSteps.AssertCompleted(events);
        Assert.IsFalse(events.ResultOf("a").IsError, events.ResultOf("a").Result);
        string[] titles = await test.TitlesAsync();
        Assert.HasCount(2, titles);
        Assert.StartsWith("Plan", titles[0]);
        Assert.Contains("Grow", titles[1]);

        // One undo of the person brings the deck back.
        using WorkspaceAccess access = await test.Host.Catalog().AcquireAsync(TestHost.Ann, test.Workspace, exclusive: true, CancellationToken.None);
        Assert.IsNotNull(await access.UndoAsync(OriginScope.User(ChangeChannel.Web), CancellationToken.None));
        CollectionAssert.AreEqual((string[])["One", "Two"], await access.ReadAsync(TestHost.Titles, CancellationToken.None));
    }

    [TestMethod]
    public async Task Approved_ModelMayChangeWhatItBuilt()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("a", "build_from_outline", "{\"outline\":" + Outline + "}")))
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("b", """{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"More"}}""")))
            .Respond("Done."));
        (List<AgentEvent> asked, _) = await test.AskAsync();
        List<AgentEvent> events = await test.AnswerAsync(asked, InteractionSteps.Yes);
        Assert.IsFalse(events.ResultOf("b").IsError, events.ResultOf("b").Result);
        Assert.HasCount(3, await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Approved_WithEdits_BuildsTheEditedOutline()
    {
        await using RunTest test = await RunTest.CreateAsync(Script());
        (List<AgentEvent> asked, _) = await test.AskAsync();
        InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, Edited));
        Assert.AreEqual("Mine", (await test.TitlesAsync()).Single());
    }

    [TestMethod]
    [DataRow("""{"approved":true,"editedArgs":{"outline":{"slides":[{"kind":"nonsense"}]}}}""")]
    [DataRow("""{"approved":true,"editedArgs":{"outline":{"theme":"no such theme","slides":[{"kind":"title","title":"x"}]}}}""")]
    [DataRow("""{"approved":true,"editedArgs":{"outline":{"template":"other","slides":[{"kind":"title","title":"x"}]}}}""")]
    [DataRow("""{"approved":true,"editedArgs":{"outline":{"slides":[{"kind":"picture","title":"x","image":{"source":"/etc/passwd"}}]}}}""")]
    [DataRow("""{"approved":true,"editedArgs":{"outline":{"slides":[{"kind":"title","title":"x"}]},"dryRun":true}}""")]
    [DataRow("""{"approved":true,"editedArgs":{}}""")]
    public async Task Edits_ThatAreNotValid_AreRefusedAndTheRunWaitsOn(string payload)
    {
        await using RunTest test = await RunTest.CreateAsync(Script());
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        AgentHostException exception = await TestHost.FailsAsync("PSA4106", () => test.ResumeAsync(asked[0].RunId, InteractionSteps.Answer(question.Id, payload)));
        Assert.StartsWith("/responses/0/payload", exception.RequestPointer);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
        InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, Edited));
    }

    [TestMethod]
    public async Task Declined_LeavesTheDeck()
    {
        await using RunTest test = await RunTest.CreateAsync(Script());
        (List<AgentEvent> asked, _) = await test.AskAsync();
        List<AgentEvent> events = await test.AnswerAsync(asked, """{"approved":false,"comment":"Shorter, please."}""");
        InteractionSteps.AssertCompleted(events);
        Assert.Contains("Shorter, please.", events.ResultOf("a").Result);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    [Requirement("FR-AGT-135")]
    public async Task Approved_AfterTheDeckChanged_BuildsNothing()
    {
        await using RunTest test = await RunTest.CreateAsync(Script());
        (List<AgentEvent> asked, _) = await test.AskAsync();
        await test.UserEditAsync("slide:256", "Mine");
        List<AgentEvent> events = await test.AnswerAsync(asked, InteractionSteps.Yes);
        Assert.Contains("PSA4107", events.ResultOf("a").Result);
        CollectionAssert.AreEqual((string[])["Mine", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Outline_ThatCannotBeBuilt_IsNotReviewed()
    {
        await using RunTest test = await RunTest.CreateAsync(Script("""{"slides":[{"kind":"picture","title":"x","image":{"source":"missing"}}]}"""));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.IsTrue(events.ResultOf("a").IsError);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    [DataRow(ApprovalMode.None, false)]
    [DataRow(ApprovalMode.Impact, true)]
    [DataRow(ApprovalMode.Always, true)]
    public async Task ReviewSwitchedOff_IsAChangeLikeOthers(ApprovalMode mode, bool isAsked)
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(Script(), options => options with { Approval = new ApprovalPolicy { Mode = mode, ReviewOutline = false } }));
        List<AgentEvent> events = await test.RunAsync();
        if (isAsked)
        {
            Interaction question = InteractionSteps.GetQuestion(events);
            Assert.AreEqual(InteractionKind.Approval, question.Kind);

            // What is an approval takes no edits.
            _ = await TestHost.FailsAsync("PSA4106", () => test.ResumeAsync(events[0].RunId, InteractionSteps.Answer(question.Id, Edited)));
            events = await test.AnswerAsync(events, InteractionSteps.Yes);
        }

        InteractionSteps.AssertCompleted(events);
        Assert.StartsWith("Plan", (await test.TitlesAsync())[0]);
    }

    [TestMethod]
    public async Task DryRun_IsNotReviewedAndChangesNothing()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("a", "build_from_outline", "{\"dryRun\":true,\"outline\":" + Outline + "}"))).Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.IsFalse(events.ResultOf("a").IsError, events.ResultOf("a").Result);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    private static ChatScript Script(string outline = Outline)
    {
        return new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("a", "build_from_outline", "{\"outline\":" + outline + "}"))).Respond("Done.");
    }
}
