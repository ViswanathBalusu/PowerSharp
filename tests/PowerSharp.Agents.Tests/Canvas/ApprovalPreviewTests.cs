// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Imaging;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Canvas;

/// <summary>The pictures of a change that waits for an approval, and that drawing them leaves no trace.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-AGT-005")]
[Requirement("FR-AGT-136")]
public sealed class ApprovalPreviewTests
{
    [TestMethod]
    public async Task DeletedChangedAndCreatedSlide_HaveTheirPictures()
    {
        await using RunTest test = await RunTest.CreateAsync(
            Script(
                InteractionSteps.DeleteFirst,
                """{"op":"addShape","parent":"slide:257","kind":"autoShape","preset":"rect","bounds":{"x":"600pt","y":"300pt","width":"100pt","height":"100pt"}}""",
                """{"op":"addSlide","layout":{"type":"titleOnly"}}"""),
            "One",
            "Two");
        SlideImage before = await ImageAsync(test, 257);
        (_, Interaction question) = await test.AskAsync();
        var payload = (ApprovalPayload)question.Payload;
        Assert.IsNotNull(payload.Previews);
        Assert.AreEqual(0, payload.MoreSlidesWithoutPreview);
        CollectionAssert.AreEqual(payload.Slides.Select(slide => slide.Slide).ToArray(), payload.Previews.Select(preview => preview.Slide).ToArray());
        SlidePreview deleted = payload.Previews[0];
        SlidePreview changed = payload.Previews[1];
        SlidePreview created = payload.Previews[2];
        Assert.IsTrue(deleted is { Before: not null, After: null });
        Assert.IsTrue(changed is { Before: not null, After: not null });
        Assert.IsTrue(created is { Before: null, After: not null });

        SlideImage old = await PreviewAsync(test, question, changed.Before!.Value);
        Assert.IsTrue(old.Data.Span.SequenceEqual(before.Data.Span), "The picture before is the slide as it is.");
        SlideImage proposed = await PreviewAsync(test, question, changed.After!.Value);
        Assert.AreEqual(payload.DeckVersion, proposed.DeckVersion);
        Assert.IsTrue(HasOutline(proposed));
        Assert.IsFalse(HasOutline(old));
        using RasterImage pixels = CanvasDeck.Decode(proposed);
        Assert.AreNotEqual((255, 255, 255), CanvasDeck.Pixel(pixels, 650, 350), "The new shape is there.");
    }

    [TestMethod]
    [Requirement("FR-AIX-140")]
    public async Task Drawing_LeavesDeckVersionHistoryLogAndFeedAsTheyWere()
    {
        await using RunTest test = await RunTest.CreateAsync(Script(InteractionSteps.DeleteFirst), "One", "Two", "Three");
        _ = await test.Host.LogAsync(TestHost.Ann, test.Workspace);
        AgentUiState before = await test.StateAsync();
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        AgentUiState waiting = await test.StateAsync();
        Assert.AreEqual(before.Workspace.Version, waiting.Workspace.Version);
        Assert.AreEqual(before.Workspace.Etag, waiting.Workspace.Etag);
        Assert.IsFalse(waiting.Workspace.CanUndo);
        CollectionAssert.AreEqual(before.Slides.ToArray(), waiting.Slides.ToArray());
        Assert.IsEmpty(await test.Host.LogAsync(TestHost.Ann, test.Workspace));
        CollectionAssert.AreEqual((string[])["One", "Two", "Three"], await test.TitlesAsync());

        // What the approval counts for is what the pictures show, at the version that they show.
        Assert.AreEqual(waiting.Workspace.Version, ((ApprovalPayload)question.Payload).DeckVersion);
        InteractionSteps.AssertCompleted(await test.AnswerAsync(asked, InteractionSteps.Yes));
        CollectionAssert.AreEqual((string[])["Two", "Three"], await test.TitlesAsync());
        Assert.HasCount(1, await test.Host.LogAsync(TestHost.Ann, test.Workspace));
    }

    [TestMethod]
    public async Task ChangeOfTheTheme_ShowsSlidesUpToTheLimitAndCountsTheRest()
    {
        ApprovalPolicy policy = ApprovalPolicy.Default with { MaxPreviewSlides = 2 };
        await using RunTest test = await RunTest.CreateAsync(
            new AgentTestHost(Script("""{"op":"setThemeColors","colors":{"accent1":"#FF0000"}}"""), options => options with { Approval = policy }), "One", "Two", "Three");
        (_, Interaction question) = await test.AskAsync();
        var payload = (ApprovalPayload)question.Payload;
        Assert.HasCount(2, payload.Previews!);
        Assert.AreEqual(1, payload.MoreSlidesWithoutPreview);
        Assert.AreEqual(CanvasDeck.Slide(), payload.Previews![0].Slide);
        Assert.IsTrue(payload.Previews.All(preview => preview is { Before: not null, After: not null }));
    }

    [TestMethod]
    [TestCategory(TestCategories.Visual)]
    public async Task BeforeAndAfter_LookAsInTheirBaselines()
    {
        await using var kit = new AgentTestHost(Script(
            """{"op":"addShape","parent":"slide:256","kind":"autoShape","preset":"ellipse","bounds":{"x":"700pt","y":"300pt","width":"150pt","height":"150pt"}}"""), options => options with { Approval = ApprovalPolicy.Default with { Mode = ApprovalMode.Always } });
        string workspace = await kit.Host.CreateWorkspaceAsync(CanvasDeck.Create());
        ThreadInfo thread = await kit.Host.Threads.CreateAsync(TestHost.Ann, workspace);
        List<AgentEvent> events = await RunTest.ReadAsync(kit.Host.StartRunAsync(new RunRequest(TestHost.Ann, workspace, thread.Id, [new TextInput("Add a sun.")])));
        Interaction question = InteractionSteps.GetQuestion(events);
        SlidePreview preview = Assert.ContainsSingle(((ApprovalPayload)question.Payload).Previews!);
        ImageBaseline.Match(await kit.Host.Canvas.GetApprovalPreviewAsync(TestHost.Ann, workspace, question.Id, preview.Before!.Value), "before-an-approval");
        ImageBaseline.Match(await kit.Host.Canvas.GetApprovalPreviewAsync(TestHost.Ann, workspace, question.Id, preview.After!.Value), "after-an-approval");
    }

    [TestMethod]
    public async Task ReaderAtTheSameTime_NeverSeesTheProposedState()
    {
        await using RunTest test = await RunTest.CreateAsync(Script(InteractionSteps.DeleteFirst), "One", "Two", "Three");
        using var stop = new CancellationTokenSource();
        Task<int> reader = Task.Run(async () =>
        {
            int count = 0;
            do
            {
                CollectionAssert.AreEqual((string[])["One", "Two", "Three"], await test.TitlesAsync());
                Assert.HasCount(3, (await test.StateAsync()).Slides);
                count++;
            }
            while (!stop.IsCancellationRequested);
            return count;
        });
        _ = await test.AskAsync();
        await stop.CancelAsync();
        Assert.IsGreaterThan(0, await reader);
    }

    [TestMethod]
    public async Task NoPreviewsWanted_AsksWithTheSummaryAlone()
    {
        ApprovalPolicy policy = ApprovalPolicy.Default with { MaxPreviewSlides = 0 };
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(Script(InteractionSteps.DeleteFirst), options => options with { Approval = policy }), "One", "Two");
        (_, Interaction question) = await test.AskAsync();
        Assert.IsNull(((ApprovalPayload)question.Payload).Previews);
        _ = await TestHost.FailsAsync("PSA4104", async () => await PreviewAsync(test, question, 0));
    }

    [TestMethod]
    public async Task Pictures_AreForTheOwnerWhileTheQuestionIsOpen()
    {
        await using RunTest test = await RunTest.CreateAsync(Script(InteractionSteps.DeleteFirst), "One", "Two");
        string other = await test.Host.CreateAsync(TestHost.Ann, "Other");
        (List<AgentEvent> asked, Interaction question) = await test.AskAsync();
        ICanvasService canvas = test.Host.Canvas;
        _ = await PreviewAsync(test, question, 0);
        _ = await TestHost.FailsAsync("PSA4101", async () => await canvas.GetApprovalPreviewAsync(TestHost.Bob, test.Workspace, question.Id, 0));
        _ = await TestHost.FailsAsync("PSA4104", async () => await canvas.GetApprovalPreviewAsync(TestHost.Ann, other, question.Id, 0));
        _ = await TestHost.FailsAsync("PSA4104", async () => await PreviewAsync(test, question, 1));
        _ = await TestHost.FailsAsync("PSA4104", async () => await PreviewAsync(test, question, -1));
        _ = await test.AnswerAsync(asked, InteractionSteps.No);
        _ = await TestHost.FailsAsync("PSA4104", async () => await PreviewAsync(test, question, 0));
    }

    [TestMethod]
    public void Policy_ChecksTheNumberOfSlides()
    {
        Assert.AreEqual(6, ApprovalPolicy.Default.MaxPreviewSlides);
        foreach (int count in (int[])[-1, ApprovalPolicy.LargestMaxPreviewSlides + 1])
        {
            _ = Assert.Throws<ArgumentException>(() => (ApprovalPolicy.Default with { MaxPreviewSlides = count }).Validate());
        }
    }

    private static ChatScript Script(params string[] operations)
    {
        return new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", operations))).Respond("Done.");
    }

    private static ValueTask<SlideImage> PreviewAsync(RunTest test, Interaction question, int number)
    {
        return test.Host.Canvas.GetApprovalPreviewAsync(TestHost.Ann, test.Workspace, question.Id, number);
    }

    private static ValueTask<SlideImage> ImageAsync(RunTest test, uint slide)
    {
        return test.Host.Canvas.GetSlideImageAsync(TestHost.Ann, test.Workspace, CanvasDeck.Slide(slide), new SlideImageOptions(960, 960));
    }

    // The color of the outline that RenderDiff draws.
    private static bool HasOutline(SlideImage image)
    {
        using RasterImage pixels = CanvasDeck.Decode(image);
        for (int y = 0; y < pixels.Height; y++)
        {
            for (int x = 0; x < pixels.Width; x++)
            {
                if (CanvasDeck.Pixel(pixels, x, y) == (0xE6, 0x00, 0x7E))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
