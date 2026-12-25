// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

/// <summary>The model-powered features as tools of a run (T41.14.01). The script answers the agent and its features in the order of their calls.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-105")]
public sealed class FeatureToolTests
{
    private const string Outline = """{"title":"Plan","slides":[{"kind":"title","title":"Plan"},{"kind":"bullets","title":"Goals","bullets":[{"text":"Grow"}]}]}""";
    private const string Generate = """{"prompt":"A plan for the second shop"}""";

    [TestMethod]
    public async Task Tools_AreOffered_UnlessTheHostSwitchesThemOff()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Respond("Done."));
        RunTest.AssertCompleted(await test.RunAsync());
        CollectionAssert.IsSubsetOf(FeatureToolSet.Names.ToArray(), test.Model.Requests[0].ToolNames.ToArray());

        await using RunTest off = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Respond("Done."), static options => options with { Tools = options.Tools with { IncludeFeatureTools = false } }));
        RunTest.AssertCompleted(await off.RunAsync());
        Assert.IsEmpty(off.Model.Requests[0].ToolNames.Intersect(FeatureToolSet.Names).ToArray());

        await using RunTest one = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Respond("Done."), static options => options with { Tools = options.Tools with { Exclude = ["generate_presentation"] } }));
        RunTest.AssertCompleted(await one.RunAsync());
        CollectionAssert.AreEquivalent(
            FeatureToolSet.Names.Where(static name => name != "generate_presentation").ToArray(), one.Model.Requests[0].ToolNames.Intersect(FeatureToolSet.Names).ToArray());
    }

    [TestMethod]
    [Requirement("FR-AGT-107")]
    public void Names_BelongToTheHost_AlsoWhenTheToolsAreOff()
    {
        using ScriptedChatClient client = new ChatScript().CreateClient();
        var options = new AgentHostOptions { ChatClientFactory = _ => client, Tools = new ToolsetOptions { IncludeFeatureTools = false } };
        CollectionAssert.IsSubsetOf(FeatureToolSet.Names.ToArray(), options.GetTakenToolNames().ToArray());
        Assert.IsEmpty(options.GetToolNames().Intersect(FeatureToolSet.Names).ToArray());
    }

    [TestMethod]
    [Requirement("FR-AGT-138")]
    public async Task Generate_ShowsTheOutline_AndBuildsTheEditedOneIntoTheDeck()
    {
        await using RunTest test = await RunTest.CreateAsync(Calling("generate_presentation", Generate).Respond(Outline).Respond("Done."));

        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        Assert.AreEqual(InteractionKind.OutlineReview, question.Kind);
        Assert.AreEqual("Goals", ((OutlineReviewPayload)question.Payload).Outline.GetProperty("slides")[1].GetProperty("title").GetString());
        AssertSteps(asked, "generate_presentation.outline");
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());

        List<AgentEvent> events = await test.AnswerAsync(asked, """{"approved":true,"editedArgs":{"outline":{"slides":[{"kind":"title","title":"Mine"}]}}}""");

        InteractionSteps.AssertCompleted(events);
        AssertSteps(events, "generate_presentation.build");
        Assert.IsFalse(events.ResultOf("a").IsError, events.ResultOf("a").Result);
        Assert.AreEqual("Mine", (await test.TitlesAsync()).Single());
        test.Model.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task Generate_LetsTheAgentGoOnWithTheNewDeck()
    {
        await using RunTest test = await RunTest.CreateAsync(Calling("generate_presentation", Generate).Respond(Outline)
            .Turn(static turn => turn.RespondWithFunctionCalls(RunTest.Apply("b", """{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"More"}}""")))
            .Respond("Done."));
        (List<AgentEvent> asked, _) = await test.AskAsync();
        List<AgentEvent> events = await test.AnswerAsync(asked, InteractionSteps.Yes);
        Assert.IsFalse(events.ResultOf("b").IsError, events.ResultOf("b").Result);
        Assert.HasCount(3, await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Generate_ThatIsDeclined_LeavesTheDeck()
    {
        await using RunTest test = await RunTest.CreateAsync(Calling("generate_presentation", Generate).Respond(Outline).Respond("Done."));
        (List<AgentEvent> asked, _) = await test.AskAsync();
        InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, """{"approved":false,"comment":"Shorter, please."}"""));
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    [Requirement("FR-AGT-135")]
    public async Task Generate_AfterThePersonChangedTheDeck_BuildsNothing()
    {
        await using RunTest test = await RunTest.CreateAsync(Calling("generate_presentation", Generate).Respond(Outline).Respond("Done."));
        (List<AgentEvent> asked, _) = await test.AskAsync();
        await test.UserEditAsync("slide:256", "Mine");
        Assert.Contains("PSA4107", (await test.AnswerAsync(asked, InteractionSteps.Yes)).ResultOf("a").Result);
        CollectionAssert.AreEqual((string[])["Mine", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Notes_AreASmallChange_AndTellTheirStep()
    {
        await using RunTest test = await RunTest.CreateAsync(
            Calling("generate_notes").Respond("""{"notes":"Say hello."}""").Respond("""{"notes":"Say goodbye."}""").Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        AssertSteps(events, "generate_notes.write");
        Assert.Contains("\"written\":[\"slide:256\",\"slide:257\"]", events.ResultOf("a").Result);
        Assert.AreEqual("Say hello.", await NotesAsync(test));
        Assert.HasCount(1, (await test.StateAsync()).Run!.Versions, "All notes are one change.");
        test.Model.VerifyAllConsumed();
    }

    [TestMethod]
    [Requirement("FR-AGT-134")]
    public async Task Notes_WhenEveryChangeNeedsThePerson_AreAskedAboutInsideTheFeature()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            Calling("generate_notes").Respond("""{"notes":"Say hello."}""").Respond("""{"notes":"Say goodbye."}""").Respond("Done."),
            static options => options with { Approval = ApprovalPolicy.Default with { Mode = ApprovalMode.Always } }));
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        Assert.AreEqual(InteractionKind.Approval, question.Kind);
        Assert.HasCount(2, ((ApprovalPayload)question.Payload).Slides);
        Assert.AreEqual(string.Empty, await NotesAsync(test));

        InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, InteractionSteps.Yes));
        Assert.AreEqual("Say hello.", await NotesAsync(test));
        test.Model.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task AltText_IsWrittenForAPicture()
    {
        await using RunTest test = await RunTest.CreateAsync(
            Calling("generate_alt_text").Respond("""{"altText":"A bar chart that grows.","decorative":false,"confidence":0.9}""").Respond("Done."));
        _ = await test.Host.ApplyAsync(
            TestHost.Ann,
            test.Workspace,
            """{"op":"addChart","slide":"slide:256","type":"clusteredColumn","bounds":{"x":"1in","y":"1in","width":"4in","height":"3in"},"data":{"categories":["A","B"],"series":[{"name":"S","values":[1,2]}]}}""");
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        AssertSteps(events, "generate_alt_text.describe");
        Assert.HasCount(1, JsonElement.Parse(events.ResultOf("a").Result).GetProperty("described").EnumerateArray().ToArray());
    }

    [TestMethod]
    public async Task Translate_ChangesTheDeckOfTheRun()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            Calling("translate_presentation", """{"language":"de-DE"}""")
                .Turn(static turn => turn.Respond(static request => new ChatResponse(new ChatMessage(ChatRole.Assistant, FakeModel.Translate(request, static text => "DE " + text))))).Respond("Done."),
            static options => options with { Approval = ApprovalPolicy.Default with { Mode = ApprovalMode.None } }));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.IsFalse(events.ResultOf("a").IsError, events.ResultOf("a").Result);
        AssertSteps(events, "translate_presentation.translate");
        CollectionAssert.AreEqual((string[])["DE One", "DE Two"], await test.TitlesAsync());
        Assert.DoesNotContain("inPlace", test.Model.Requests[0].Options!.Tools!.OfType<AIFunctionDeclaration>().Single(static tool => tool.Name == "translate_presentation").JsonSchema.GetRawText());
    }

    [TestMethod]
    [DataRow("summarize_presentation", "{}", """{"statements":[{"text":"Two slides.","refs":["slide:256"]}]}""", "read")]
    [DataRow("review_presentation", "{}", """{"findings":[]}""", "review")]
    [DataRow("ask_presentation", """{"question":"What is One?"}""", """{"found":true,"statements":[{"text":"The first.","refs":["slide:256"]}]}""", "answer")]
    public async Task ReadingFeatures_AskNobody_AndChangeNothing(string tool, string arguments, string answer, string step)
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            Calling(tool, arguments).Respond(answer).Respond("Done."),
            static options => options with { Approval = ApprovalPolicy.Default with { Mode = ApprovalMode.Always } }));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.IsFalse(events.ResultOf("a").IsError, events.ResultOf("a").Result);
        AssertSteps(events, tool + "." + step);
        Assert.IsEmpty((await test.StateAsync()).Run!.Versions);
        test.Model.VerifyAllConsumed();
    }

    [TestMethod]
    public void Steps_OfTheSameName_AreOpenOnce()
    {
        using var run = new CancellationTokenSource();
        var events = new RunEventLog("run", AgentHostLimits.Default, new TestClock(), run.Cancel);
        var progress = new FeatureProgress(events);
        IDisposable first = progress.Begin("t", "s");
        IDisposable second = progress.Begin("t", "s");
        first.Dispose();
        first.Dispose();
        second.Dispose();
        Assert.AreEqual(4, events.Last, "Each step begins and ends once.");
    }

    private static ChatScript Calling(string tool, string arguments = "{}")
    {
        return new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("a", tool, arguments)));
    }

    // Every step of the segment has ended before anything of the run waits or ends.
    private static void AssertSteps(List<AgentEvent> events, params string[] names)
    {
        CollectionAssert.AreEqual(names, events.OfType<StepStarted>().Select(static item => item.Name).ToArray());
        CollectionAssert.AreEqual(names, events.OfType<StepFinished>().Select(static item => item.Name).ToArray());
        foreach (string name in names)
        {
            Assert.IsLessThan(events.FindIndex(item => item is StepFinished end && end.Name == name), events.FindIndex(item => item is StepStarted start && start.Name == name));
        }
    }

    private static async Task<string> NotesAsync(RunTest test)
    {
        using WorkspaceAccess access = await test.Host.Catalog().AcquireAsync(TestHost.Ann, test.Workspace, exclusive: false, CancellationToken.None);
        return await access.ReadAsync(static deck => deck.Slides[0].Notes?.Text ?? string.Empty, CancellationToken.None);
    }
}
