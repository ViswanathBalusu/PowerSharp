// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.23.05: the frames as a whole.</summary>
[TestClass]
[TestCategory("req:FR-ANI-575")]
[TestCategory("req:FR-ANI-501")]
public sealed class MorphComposerTests
{
    [TestMethod]
    [DataRow(0.25)]
    [DataRow(0.5)]
    [DataRow(0.8)]
    public void ShapesWithoutAPartner_Fade(double p)
    {
        using var probe = new MorphProbe();
        _ = AnimatedSceneProbe.AddFilled(probe.First, 40, 40, 50, 50);
        AutoShape coming = AnimatedSceneProbe.AddFilled(probe.Second, 400, 40, 50, 50);
        coming.Name = "Other";
        coming.CreationId = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11);
        coming.Geometry = Shapes.Geometry.PresetGeometry.Create(Shapes.Geometry.PresetShape.Ellipse);

        using RasterImage image = probe.Draw(p);

        // Measured: what goes is gone after a third of the way, and what comes begins after two thirds.
        double s = MorphProbe.Ease(p);
        Assert.AreEqual(Math.Max(0, 1 - (3 * s)), image.AlphaOfRed(65, 65), 0.01);
        Assert.AreEqual(Math.Max(0, (3 * s) - 2), image.AlphaOfRed(425, 65), 0.01);
    }

    [TestMethod]
    public void Backgrounds_AreCrossFaded()
    {
        using var probe = new MorphProbe();
        probe.Scene.Presentation.Slides[0].Background.SetFill(Fill.Solid(ColorSpec.FromSrgb(200, 0, 0)));
        probe.Scene.Presentation.Slides[1].Background.SetFill(Fill.Solid(ColorSpec.FromSrgb(0, 0, 100)));
        using RasterImage image = probe.Draw(0.25);
        double s = MorphProbe.Ease(0.25);
        Assert.AreEqual(200 * (1 - s), image.At(300, 300).Red, 1);
        Assert.AreEqual(100 * s, image.At(300, 300).Blue, 1);
    }

    [TestMethod]
    public void Order_IsThatOfTheSlideThatComes()
    {
        using var probe = new MorphProbe();
        Add(probe.First, "!!a", 255, 0, 0);
        Add(probe.First, "!!b", 0, 0, 255);
        Add(probe.First, "!!gone", 0, 255, 0);
        Add(probe.Second, "!!b", 0, 0, 255);
        Add(probe.Second, "!!a", 255, 0, 0);

        // All are at one place: a is on top although b was before, and what goes is under both.
        using RasterImage image = probe.Draw(0.3);
        Assert.AreEqual((255, 0, 0), image.At(150, 150));

        static void Add(ShapeCollection shapes, string name, byte red, byte green, byte blue)
        {
            AnimatedSceneProbe.AddFilled(shapes, 100, 100, 100, 100, red, green, blue).Name = name;
        }
    }

    [TestMethod]
    public void Composer_UsesTheSceneOfItsOptions()
    {
        using var probe = new MorphProbe();
        _ = AnimatedSceneProbe.AddFilled(probe.First, 40, 60, 100, 50);
        _ = AnimatedSceneProbe.AddFilled(probe.Second, 240, 160, 100, 50);
        probe.Scene.Presentation.Slides[1].GetOrCreateTransition().Set(TransitionKind.Morph, new MorphOptions(MorphGranularity.ByObject));
        EffectiveTransition transition = probe.Scene.Presentation.Slides[1].GetEffectiveTransition();
        using RenderSession session = probe.Scene.NewSession();
        Slide[] slides = [.. probe.Scene.Presentation.Slides];
        var morph = MorphScene.Create(session, slides[0], slides[1]);
        DisplayList outgoing = probe.Scene.BuildSlide(0).DisplayList;
        DisplayList incoming = probe.Scene.BuildSlide(1).DisplayList;
        var options = new TransitionComposeOptions { Morph = morph };

        Assert.AreEqual(TransitionFidelity.Approximate, TransitionComposer.GetFidelity(TransitionKind.Morph));
        Assert.AreEqual(DisplayListTextWriter.ToText(morph.Compose(0.4)), DisplayListTextWriter.ToText(TransitionComposer.Compose(transition, 0.4, outgoing, incoming, options)));
        Assert.AreSame(outgoing, TransitionComposer.Compose(transition, 0, outgoing, incoming, options));
        Assert.AreSame(incoming, TransitionComposer.Compose(transition, 1, outgoing, incoming, options));

        // Without the scene, and for people who want no motion, it is a fade.
        string fade = DisplayListTextWriter.ToText(TransitionComposer.Compose(TransitionKind.Fade, new ThroughBlackOptions(false), 0.4, outgoing, incoming));
        Assert.AreEqual(fade, DisplayListTextWriter.ToText(TransitionComposer.Compose(transition, 0.4, outgoing, incoming)));
        Assert.AreEqual(fade, DisplayListTextWriter.ToText(TransitionComposer.Compose(transition, 0.4, outgoing, incoming, options with { ReducedMotion = true })));
    }

    [TestMethod]
    public void AnimationState_HasNoPart()
    {
        using var probe = new MorphProbe { Options = new RenderOptions { AnimationState = new SlideAnimationState(new TimelinePosition(0, TimeSpan.Zero), new Dictionary<uint, TargetAnimationState>(), []) } };
        _ = AnimatedSceneProbe.AddFilled(probe.First, 40, 60, 100, 50);
        _ = AnimatedSceneProbe.AddFilled(probe.Second, 40, 60, 100, 50);
        using RasterImage image = probe.Draw(MorphProbe.Middle);
        Assert.AreEqual(1, image.AlphaOfRed(90, 80), 0.001);
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        using var probe = new MorphProbe();
        using var other = new TestSceneEnvironment(slides: 1);
        using RenderSession session = probe.Scene.NewSession();
        Slide first = probe.Scene.Presentation.Slides[0];
        Slide second = probe.Scene.Presentation.Slides[1];
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => MorphScene.Create(null!, first, second));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => MorphScene.Create(session, null!, second));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => MorphScene.Create(session, first, null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MorphScene.Create(session, first, second, (MorphGranularity)9));
        _ = Assert.ThrowsExactly<ArgumentException>(() => MorphScene.Create(session, first, other.Presentation.Slides[0]));
        var morph = MorphScene.Create(session, first, second);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => morph.Compose(1.1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => morph.Compose(double.NaN));
    }
}
