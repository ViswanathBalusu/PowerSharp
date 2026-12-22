// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Scene.Effects;

/// <summary>The layers of groups, tables and backgrounds (T24.04.04, FR-SCN-184).</summary>
[TestClass]
public sealed class EffectScopeTests
{
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0, 0, 0);
    private static readonly OuterShadow s_shadow = new(s_black, Length.FromPoints(4), Length.FromPoints(3), default, Ratio.One, Ratio.One, default, default, RectAlignment.Bottom, true);

    [TestMethod]
    public void Group_IsOneLayerAroundItsChildren()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        GroupShape group = AddGroup(scene.Presentation.Slides[0]);
        group.Format.Effects = new EffectList(OuterShadow: s_shadow);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("PushLayer FillPath FillPath PopLayer", Order(page));
        LayerParams layer = Layers(page).Single();
        Assert.AreEqual(1, layer.Effects!.Count);
        _ = Assert.IsInstanceOfType<OuterShadowEffect>(layer.Effects[0]);
        Assert.IsTrue(layer.Isolated);
        Assert.IsNull(layer.Bounds, "A child can leave the box of its group.");
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void EffectsOfAChild_AreInsideTheLayerOfTheGroup()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        GroupShape inner = AddGroup(slide);
        inner.Format.Effects = new EffectList(Glow: new Glow(s_black, Length.FromPoints(5)));
        ((AutoShape)inner.Shapes[1]).Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(2)));
        GroupShape outer = slide.Shapes.Group([inner, Filled(slide, 300)]);
        outer.Format.Effects = new EffectList(OuterShadow: s_shadow);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("PushLayer PushLayer FillPath PushLayer FillPath PopLayer PopLayer FillPath PopLayer", Order(page));
        CollectionAssert.AreEqual(
            new[] { typeof(OuterShadowEffect), typeof(GlowEffect), typeof(SoftEdgeEffect) },
            Layers(page).Select(static layer => layer.Effects![0].GetType()).ToArray());
    }

    /// <summary>Measured: PowerPoint draws these three for a shape and ignores them for a group.</summary>
    [TestMethod]
    public void Group_WithEffectsOfItsInside_HasNoLayer()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        GroupShape group = AddGroup(scene.Presentation.Slides[0]);
        var ignored = new EffectList(
            FillOverlay: new FillOverlay(Fill.Solid(s_black), Formatting.BlendMode.Multiply),
            InnerShadow: new InnerShadow(s_black, default, Length.FromPoints(5), default),
            PresetShadow: new PresetShadow(PresetShadowKind.Shadow13, s_black, Length.FromPoints(5), default));
        group.Format.Effects = ignored;
        Assert.IsEmpty(Layers(scene.BuildSlide(0)));

        group.Format.Effects = ignored with { OuterShadow = s_shadow };
        Assert.AreEqual(1, Layers(scene.BuildSlide(0)).Single().Effects!.Count);

        ((AutoShape)group.Shapes[0]).Format.Effects = ignored;
        Assert.AreEqual(3, Layers(scene.BuildSlide(0))[1].Effects!.Count, "Shapes have all of them; the preset is two shadows, and the overlay is drawn with the fill.");
    }

    [TestMethod]
    public void Background_KeepsItsLayerInsideTheArtifact()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        slide.Background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(255, 0, 0)), new EffectList(Glow: new Glow(s_black, Length.FromPoints(5))));
        _ = Filled(slide, 0);

        ScenePage page = scene.BuildSlide(0);

        Opcode[] order = [.. page.DisplayList.Commands.ToArray().Select(static command => command.Opcode)
            .Where(static opcode => opcode is Opcode.BeginArtifact or Opcode.PushLayer or Opcode.FillPath or Opcode.PopLayer or Opcode.EndArtifact)];
        Assert.AreEqual("BeginArtifact PushLayer FillPath PopLayer EndArtifact FillPath", string.Join(' ', order));
        Assert.AreEqual(new RectangleF(0, 0, 960, 540), Layers(page).Single().Bounds);
        Assert.AreEqual(new ColorF(1, 1, 1, 1), page.DisplayList.Background);
    }

    /// <summary>Measured: the text of cells casts no shadow and keeps its edges, so only the part of the table knows what the layer is around.</summary>
    [TestMethod]
    public void Table_OpensItsScopeAroundItsCells()
    {
        var part = new TestPart(static element =>
        {
            using (EmissionScope.Open(element.Builder))
            {
                _ = EffectScope.Open(element, ((Table)element.Shape).GetEffectiveTableFormat().Effects.Value, staysInside: true);
                TestPart.Box.Emit(element);
            }

            TestPart.Box.Emit(element);
        });
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = new SceneBuilder(SceneComponents.Default with { Table = part }) };
        var table = new Table { Transform = Filled(scene.Presentation.Slides[0], 10).Transform };
        scene.Presentation.Slides[0].Shapes.Shapes.Add(table);
        table.Effects = new EffectList(OuterShadow: s_shadow);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("FillPath PushLayer FillPath PopLayer FillPath", Order(page));
        Assert.AreEqual(10f, Layers(page).Single().Bounds!.Value.X);
    }

    [TestMethod]
    public void EffectGraph_IsReportedOnce()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AddGroup(scene.Presentation.Slides[0]).Format.Effects = new EffectDag(new EffectContainer(), new EffectDagSource("<a:effectDag/>", []), isComplete: true);

        Assert.IsEmpty(Layers(scene.BuildSlide(0)).Where(static layer => layer.Effects is { IsEmpty: false }));

        scene.Sink.AssertCount("PS2404", 1);
    }

    private static GroupShape AddGroup(Slide slide)
    {
        return slide.Shapes.Group([Filled(slide, 0), Filled(slide, 120)]);
    }

    private static AutoShape Filled(Slide slide, double x)
    {
        AutoShape shape = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "box", x, 10);
        shape.Format.Fill = Fill.Solid(s_black);
        shape.Format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    private static LayerParams[] Layers(ScenePage page)
    {
        return [.. page.Commands(Opcode.PushLayer).Select(command => command.AsPushLayer(page.DisplayList.Payloads).Parameters)];
    }

    private static string Order(ScenePage page)
    {
        return string.Join(' ', page.DisplayList.Commands.ToArray().Select(static command => command.Opcode)
            .Where(static opcode => opcode is Opcode.PushLayer or Opcode.FillPath or Opcode.PopLayer));
    }
}