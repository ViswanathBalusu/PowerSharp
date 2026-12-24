// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Scene.ThreeD;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Options;

/// <summary><see cref="RenderOptions.DisableText3D"/> (T24.12.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-366")]
public sealed class Text3DSwitchTests
{
    private static readonly RenderOptions s_flat = new() { DisableText3D = true };

    private static readonly Scene3D s_scene = new(new Camera3D(PresetCamera.IsometricTopUp, null, null, null), ThreeDScene.Front.LightRig, null);

    private static readonly Shape3D s_body = ThreeDScene.Format(BevelPreset.Circle, 2, 2, 1) with { ExtrusionHeight = Length.FromPoints(12) };

    private static TestSceneEnvironment New(out AutoShape shape)
    {
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        shape = TextFixtures.AddBox(scene.Presentation.Slides[0], "text", 100, 100, 200, 100);
        RunProperties properties = TextFixtures.Format(0x336699);
        properties.Outline = new LineProperties(Length.FromPoints(1), fill: Fill.Solid(ColorSpec.FromSrgb(255, 0, 0)));
        properties.Effects = new EffectList(Glow: new Glow(ColorSpec.FromSrgb(0, 255, 0), Length.FromPoints(4)));
        _ = shape.TextBody!.Paragraphs[0].AppendRun("ABC", properties);
        shape.TextBody.Properties.Scene3D = s_scene;
        shape.TextBody.Properties.Text3D = new Text3DSpec.Extruded(s_body);
        return scene;
    }

    [TestMethod]
    public void Off_IsTheDefault()
    {
        Assert.IsFalse(new RenderOptions().DisableText3D);
        using TestSceneEnvironment scene = New(out _);

        Assert.IsNotEmpty(scene.BuildSlide(0).Commands(Opcode.FillPath));
        Assert.Contains("PS2403", scene.Sink.Codes);
    }

    [TestMethod]
    public void On_DrawsTheTextAsWithout3D()
    {
        using TestSceneEnvironment scene = New(out AutoShape shape);
        ScenePage switched = scene.BuildSlide(0, s_flat);
        scene.Sink.AssertNone();
        shape.TextBody!.Properties.Scene3D = null;
        shape.TextBody.Properties.Text3D = null;
        ScenePage flat = scene.BuildSlide(0);

        Assert.AreEqual(TestSceneEnvironment.Text(flat), TestSceneEnvironment.Text(switched));

        // Glyphs with their fill, outline and glow, not outlines.
        Assert.IsEmpty(switched.Commands(Opcode.FillPath));
        Assert.IsNotEmpty(switched.Commands(Opcode.DrawGlyphRun));
        Assert.IsNotEmpty(switched.Commands(Opcode.PushLayer));
    }

    [TestMethod]
    public void On_KeepsTheExtrusionOfTheShape()
    {
        using TestSceneEnvironment scene = New(out AutoShape shape);
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(128, 128, 128));
        shape.Format.Scene3D = s_scene;
        shape.Format.Shape3D = s_body;
        ScenePage switched = scene.BuildSlide(0, s_flat);
        Assert.Contains("PS2403", scene.Sink.Codes);
        shape.TextBody!.Properties.Scene3D = null;
        shape.TextBody.Properties.Text3D = null;
        ScenePage flat = scene.BuildSlide(0);

        Assert.AreEqual(TestSceneEnvironment.Text(flat), TestSceneEnvironment.Text(switched));
        Assert.IsNotEmpty(switched.Commands(Opcode.FillPath));
        Assert.HasCount(1, switched.Commands(Opcode.DrawGlyphRun));
    }
}
