// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Comments;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Overlay;

/// <summary>When and how the overlay is called (T24.17.01, FR-SCN-432, FR-SCN-512).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OverlayInvocationTests
{
    [TestMethod]
    [Requirement("FR-SCN-432")]
    public void TheOverlay_IsCalledOncePerPage_AfterTheMetrics()
    {
        var overlay = new TestOverlay(static builder => Draw(builder));
        SceneMetrics? final = null;
        using var scene = new TestSceneEnvironment(slides: 2)
        {
            Builder = new SceneBuilder(SceneComponents.Default with { Metrics = new Stage(page => final = page.Metrics) }),
        };
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "content");
        _ = CommentsAreaTests.Add(scene.Presentation.Slides[0], scene.Presentation.CommentAuthors.Add("Ada", "A"), "One", 100, 50);
        using RenderSession session = scene.NewSession(CommentsAreaTests.Options(CommentsPlacement.Right) with { Overlay = overlay });
        PageRef[] pages = [.. session.GetPages(PageSelection.AllSlides)];

        ScenePage first = session.BuildPage(pages[0]);

        (PageRef page, SceneMetrics metrics) = overlay.Calls.Single();
        Assert.AreEqual(pages[0], page);
        Assert.AreSame(final, metrics);
        Assert.AreEqual(
            "BeginArtifact PushLayer DrawList PopLayer EndArtifact",
            string.Join(' ', first.DisplayList.Commands.ToArray().TakeLast(5).Select(static command => command.Opcode)));

        _ = session.BuildPage(pages[1]);
        CollectionAssert.AreEqual(pages, overlay.Calls.Select(static call => call.Page).ToArray());
        scene.Sink.AssertNone("PS2405");
    }

    [TestMethod]
    [Requirement("FR-SCN-512")]
    [DataRow(true)]
    [DataRow(false)]
    public void AFailingOverlay_LeavesThePageAsItIs(bool throws)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "content");
        var overlay = new TestOverlay(builder =>
        {
            Draw(builder);
            builder.BeginArtifact(ArtifactKind.Layout);
            if (throws)
            {
                throw new FormatException("test");
            }
        });

        ScenePage without = scene.BuildSlide(0);
        scene.Sink.AssertNone("PS2405");
        ScenePage with = scene.BuildSlide(0, new RenderOptions { Overlay = overlay });

        Assert.AreEqual(TestSceneEnvironment.Text(without), TestSceneEnvironment.Text(with));
        Assert.AreEqual(without.DisplayList.ContentHash, with.DisplayList.ContentHash);
        scene.Sink.AssertCount("PS2405", 1);
        string message = scene.Sink.Diagnostics.Single(static diagnostic => diagnostic.Code.Value == "PS2405").Message;
        Assert.Contains("overlay", message);
        Assert.Contains(throws ? "FormatException" : "UnbalancedScopes", message);
    }

    [TestMethod]
    public void AnOverlayThatDrawsNothing_AddsNothing()
    {
        using var scene = new TestSceneEnvironment(slides: 1);

        Assert.AreEqual(
            TestSceneEnvironment.Text(scene.BuildSlide(0)),
            TestSceneEnvironment.Text(scene.BuildSlide(0, new RenderOptions { Overlay = new TestOverlay(static _ => { }) })));
    }

    private static void Draw(DisplayListBuilder builder)
    {
        var triangle = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new Vector2(10, 0)).LineTo(new Vector2(0, 10)).Close().ToPath();
        builder.FillPath(builder.AddPath(triangle), builder.AddPaint(new SolidPaint(new ColorF(1, 0, 0, 1))));
    }

    private sealed class TestOverlay(Action<DisplayListBuilder> render) : ISceneOverlay
    {
        public ConcurrentQueue<(PageRef Page, SceneMetrics Metrics)> Calls { get; } = new();

        public void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
        {
            Calls.Enqueue((page, metrics));
            render(builder);
        }
    }

    private sealed class Stage(Action<PageBuildState> run) : IPageStage
    {
        public void Run(PageBuildState page)
        {
            run(page);
        }
    }
}
