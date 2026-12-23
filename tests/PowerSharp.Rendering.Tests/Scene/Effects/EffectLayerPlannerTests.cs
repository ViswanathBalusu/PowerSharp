// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Effects;

/// <summary>What the layers of effects hold and how they nest (T10.10.05). Everything here was measured in PowerPoint 16.0 build 20625.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-132")]
[Requirement("FR-FMT-133")]
[Requirement("RR-FMT-031")]
public sealed class EffectLayerPlannerTests
{
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0, 0, 0);
    private static readonly SoftEdge s_softEdge = new(Length.FromPoints(5));
    private static readonly Glow s_glow = new(s_black, Length.FromPoints(12));
    private static readonly OuterShadow s_shadow = new(s_black, default, Length.FromPoints(10), default, Ratio.One, Ratio.One, default, default, RectAlignment.Bottom, false);
    private static readonly Reflection s_mirror = Reflection.Default with { ScaleY = new Ratio(-100_000), Alignment = RectAlignment.BottomLeft, StartOpacity = new Ratio(50_000), EndOpacity = default, Direction = Angle.FromDegrees(90), RotateWithShape = false };

    /// <summary>The glow casts a shadow, and both are reflected; an effect that changes the content itself needs no layer of its own.</summary>
    [TestMethod]
    [DataRow(false, false, false, "SoftEdge")]
    [DataRow(true, false, false, "SoftEdge Glow")]
    [DataRow(false, true, false, "SoftEdge OuterShadow")]
    [DataRow(false, false, true, "SoftEdge Reflection")]
    [DataRow(true, true, false, "SoftEdge Glow | OuterShadow")]
    [DataRow(true, false, true, "SoftEdge Glow | Reflection")]
    [DataRow(false, true, true, "SoftEdge OuterShadow | Reflection")]
    [DataRow(true, true, true, "SoftEdge Glow | OuterShadow | Reflection")]
    public void Layers_NestWhereAnEffectNeedsAnother(bool glow, bool shadow, bool mirror, string expected)
    {
        var effects = new EffectList(SoftEdge: s_softEdge, Glow: glow ? s_glow : null, OuterShadow: shadow ? s_shadow : null, Reflection: mirror ? s_mirror : null);

        EffectLayers layers = EffectLayerPlanner.Plan(effects);

        Assert.AreEqual(expected, string.Join(" | ", layers.Outer.Prepend(layers.Inner).Select(Names)));
    }

    /// <summary>The soft edge, the blur and the glow leave the text alone; the shadow and the reflection hold it.</summary>
    [TestMethod]
    public void Text_IsOutsideOfTheEffectsOfTheShape()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = NewBuilder() };
        AutoShape shape = AddBox(scene, Fill.Solid(s_black));
        shape.Format.Effects = new EffectList(SoftEdge: s_softEdge, OuterShadow: s_shadow);

        ScenePage page = scene.BuildSlide(0);

        // The last path is what the test draws for the text.
        Assert.AreEqual("PushLayer PushLayer FillPath PopLayer FillPath PopLayer", PictureScene.Order(page));
        CollectionAssert.AreEqual(new[] { typeof(OuterShadowEffect), typeof(SoftEdgeEffect) }, Layers(page).Select(static layer => layer.Effects![0].GetType()).ToArray());
        scene.Sink.AssertNone();
    }

    /// <summary>Without a fill and a line the text has the outer shadow and the reflection, and no other effect; a scaled shadow is not drawn.</summary>
    [TestMethod]
    public void TextAlone_HasTheOuterEffects()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = NewBuilder(), Fonts = TestFonts.Provider };
        AutoShape shape = AddBox(scene, Fill.None);
        shape.Format.Effects = new EffectList(SoftEdge: s_softEdge, Glow: s_glow, OuterShadow: s_shadow, Reflection: s_mirror);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("PushLayer PushLayer FillPath PopLayer PopLayer", PictureScene.Order(page));
        CollectionAssert.AreEqual(new[] { typeof(ReflectionEffect), typeof(OuterShadowEffect) }, Layers(page).Select(static layer => layer.Effects![0].GetType()).ToArray());

        shape.Format.Effects = new EffectList(OuterShadow: s_shadow with { ScaleY = new Ratio(50_000) });
        Assert.AreEqual("FillPath", PictureScene.Order(scene.BuildSlide(0)));
    }

    /// <summary>The line keeps its color above an inner shadow, and a shape without a fill has none.</summary>
    [TestMethod]
    public void InnerShadow_IsAroundTheFillAlone()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddBox(scene, Fill.Solid(s_black));
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        shape.Format.Line = new LineProperties(Length.FromPoints(4), fill: Fill.Solid(s_black));
        shape.Format.Effects = new EffectList(InnerShadow: new InnerShadow(s_black, default, Length.FromPoints(5), default));

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("PushLayer FillPath PopLayer StrokePath", PictureScene.Order(page));
        Assert.AreEqual(new RectangleF(100, 100, 200, 100), Layers(page).Single().Bounds);

        shape.Format.Fill = Fill.None;
        Assert.AreEqual("StrokePath", PictureScene.Order(scene.BuildSlide(0)));
    }

    /// <summary>
    /// The reflection of a shape with a glow of 12 points mirrors about the bottom of the shape, not of the glow, and fades from the edge of the glow: on
    /// a shape 100 points high its opacity is 12 ÷ 124 of the way down where the mirrored shape starts.
    /// </summary>
    [TestMethod]
    public void Reflection_OfAGlow_IsAnchoredToTheShape_AndFadesOverTheGlow()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = new SceneBuilder(SceneComponents.Default with { Text = null }) };
        AutoShape shape = AddBox(scene, Fill.Solid(s_black));
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        shape.Format.Effects = new EffectList(Glow: s_glow, Reflection: s_mirror);

        LayerParams layer = Layers(scene.BuildSlide(0))[0];
        var mirror = (ReflectionEffect)layer.Effects![0];
        RectangleF bounds = layer.Bounds!.Value;

        GradientScene.AssertBox(88, 88, 224, 124, bounds);
        Assert.AreEqual((EffectAlignment.Center, -1f), (mirror.Alignment, mirror.ScaleY));

        // The bottom of the shape is at 200 and stays there: the middle of 150 moves by 100.
        Assert.AreEqual(100f, mirror.Distance * MathF.Sin(mirror.Direction), 0.01f);
        Assert.AreEqual((0f, 1f), (mirror.StartPosition, mirror.EndPosition));
    }

    [TestMethod]
    [Requirement("FR-FMT-134")]
    public void Bounds_HoldTheShadowOfTheGlow()
    {
        RectangleF bounds = EffectLayerPlanner.GetBounds(
            new RectangleF(100, 100, 200, 100),
            new EffectList(Glow: s_glow, OuterShadow: s_shadow, Reflection: s_mirror),
            GradientScene.NewTheme(),
            new EffectPlacement(System.Numerics.Matrix3x2.CreateTranslation(100, 100), new SizeF(200, 100), 0));

        // The glow reaches 12 to all sides, its shadow 10 more to the right, and the mirrored glow from 188 to 312.
        GradientScene.AssertBox(88, 88, 234, 224, bounds);
    }

    private static SceneBuilder NewBuilder()
    {
        return new SceneBuilder(SceneComponents.Default with { Text = TestPart.Box });
    }

    private static AutoShape AddBox(TestSceneEnvironment scene, Fill fill)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 100, 200, 100), "Text");
        shape.Format.Fill = fill;
        shape.Format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    private static string Names(EffectList list)
    {
        (string Name, object? Value)[] effects = [("SoftEdge", list.SoftEdge), ("Glow", list.Glow), ("OuterShadow", list.OuterShadow), ("Reflection", list.Reflection)];
        return string.Join(' ', effects.Where(static effect => effect.Value is not null).Select(static effect => effect.Name));
    }

    private static LayerParams[] Layers(ScenePage page)
    {
        return [.. page.Commands(Opcode.PushLayer).Select(command => command.AsPushLayer(page.DisplayList.Payloads).Parameters)];
    }
}
