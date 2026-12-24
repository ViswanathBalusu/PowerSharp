// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Frames;

/// <summary>Ink content parts, their contributor and their options (T24.07.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-234")]
[Requirement("FR-SCN-362")]
public sealed class InkEmitterTests
{
    private static InkShape AddInk(TestSceneEnvironment scene, bool highlighter = false)
    {
        InkBrush brush = ObjectTestScene.Brush(8, highlighter) with { Transparency = PowerSharp.Primitives.Ratio.FromPercent(50) };
        return scene.Presentation.Slides[0].Shapes.Shapes.AddInk([ObjectTestScene.Trace(brush, (10, 10, null), (90, 10, null))]);
    }

    private static InkActionsShape AddActions(TestSceneEnvironment scene)
    {
        var target = new PartReference("rId9", "urn:example:ink", "/ppt/ink/ink9.xml", "application/inkml+xml");
        var content = PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.PartLevel, "http://www.w3.org/2003/InkML", "ink", "<ink xmlns=\"http://www.w3.org/2003/InkML\"/>");
        return FrameScene.Add(scene.Presentation.Slides[0], new InkActionsShape(target, content));
    }

    [TestMethod]
    public void TheContributor_DrawsInTheBoxOfTheInk()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        InkShape ink = AddInk(scene);
        var renderer = new Renderer();

        ScenePage page = scene.BuildSlide(0, new RenderOptions { Contributors = SceneContributors.Default with { Ink = renderer } });

        Assert.AreSame(ink, renderer.Drawn);
        Assert.AreEqual((float)ink.GetEffectiveFrame().Value!.Bounds.Width.ToPoints(), renderer.Size.Width, 0.01f);
        Assert.AreEqual(0, ObjectTestScene.Count(page, Opcode.StrokePath));
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void HideInk_LeavesOutEveryKindOfInk()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddInk(scene);
        _ = AddActions(scene);
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        var renderer = new Renderer();

        ScenePage page = scene.BuildSlide(0, new RenderOptions { Ink = new InkRenderOptions(HideInk: true), Contributors = SceneContributors.Default with { Ink = renderer } });

        Assert.IsNull(renderer.Drawn);
        Assert.HasCount(1, page.Metrics.Elements);
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void AHighlighter_MultipliesWhatIsBelow()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddInk(scene, highlighter: true);

        ScenePage page = scene.BuildSlide(0);

        LayerParams layer = page.Commands(Opcode.PushLayer).Single().AsPushLayer(page.DisplayList.Payloads).Parameters;
        Assert.AreEqual(BlendMode.Multiply, layer.Blend);
        Assert.AreEqual(0.5f, layer.Opacity, 0.001f);
    }

    [TestMethod]
    public void AHighlighterAsOpacity_IsDrawnOverWhatIsBelow()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddInk(scene, highlighter: true);

        ScenePage page = scene.BuildSlide(0, new RenderOptions { Ink = new InkRenderOptions(InterpretMaskAsOpacity: true) });

        Assert.AreEqual(0, ObjectTestScene.Count(page, Opcode.PushLayer));
        var paint = (SolidPaint)page.DisplayList.Resources.Paints[page.Commands(Opcode.StrokePath).Single().AsStrokePath().Paint];
        Assert.AreEqual(0.5f, paint.Color.A, 0.001f);
    }

    /// <summary>The library draws ink itself; what has neither a renderer nor a picture are ink actions.</summary>
    [TestMethod]
    public void InkThatNothingDraws_IsReported()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddActions(scene);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(string.Empty, FrameScene.Order(page));
        scene.Sink.AssertCodes("PS2413");
    }

    [TestMethod]
    public void TheOptions_AreNeverNull()
    {
        Assert.AreEqual(new InkRenderOptions(false, false), new RenderOptions().Ink);
        Assert.ThrowsExactly<ArgumentNullException>(static () => new RenderOptions { Ink = null! });
    }

    private sealed class Renderer : IInkRenderer
    {
        public InkShape? Drawn { get; private set; }

        public SizeF Size { get; private set; }

        public bool CanRender(InkShape ink)
        {
            return true;
        }

        public void Render(InkShape ink, SceneContext context, DisplayListBuilder builder)
        {
            Drawn = ink;
            Size = context.FrameSize;
        }
    }
}
