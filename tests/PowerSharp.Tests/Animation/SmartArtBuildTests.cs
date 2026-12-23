// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class SmartArtBuildTests
{
    private static readonly EffectPresetKey s_fade = EffectPresets.Resolve(EffectType.Fade);

    [TestMethod]
    [Requirement("FR-ANI-146")]
    [Requirement("SR-ANI-212")]
    [DataRow(DiagramBuildKind.One, false, "A c, B c, C c, D c")]
    [DataRow(DiagramBuildKind.One, true, "D c, C c, B c, A c")]
    [DataRow(DiagramBuildKind.AllAtOnce, false, "A c, B w, C w, D w")]
    [DataRow(DiagramBuildKind.LevelOne, false, "A c, D c, B c, C c")]
    [DataRow(DiagramBuildKind.LevelAtOnce, false, "A c, D w, B c, C w")]
    [DataRow(DiagramBuildKind.LevelAtOnce, true, "C c, B w, D c, A w")]
    public void EachNode_HasAnEffect_InTheOrderOfTheBuild(DiagramBuildKind kind, bool reverse, string expected)
    {
        using Presentation presentation = Create(out Slide slide, out SmartArtFrame frame);
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;

        IReadOnlyList<AnimationEffect> effects = sequence.AddEffects(frame, kind, s_fade, EffectTrigger.OnClick, reverse: reverse);

        Assert.AreEqual(expected, string.Join(", ", effects.Select(effect => Name(slide, effect) + (effect.Trigger == EffectTrigger.OnClick ? " c" : " w"))));
        var entry = (GraphicBuild)slide.Timing!.Builds.Single();
        Assert.AreEqual((kind, reverse ? true : (bool?)null), (entry.Diagram!.Build, entry.Diagram.Reverse));
        Assert.IsTrue(effects.All(effect => effect.Node.Timing.GroupId == entry.GroupId));
    }

    [TestMethod]
    [Requirement("FR-ANI-146")]
    public void NodesOneByOne_ShareABuild()
    {
        using Presentation presentation = Create(out Slide slide, out SmartArtFrame frame);
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;

        AnimationEffect first = sequence.AddEffect(frame.Diagram.Nodes[1], s_fade, EffectTrigger.OnClick);
        AnimationEffect second = sequence.AddEffect(frame.Diagram.Nodes[0], s_fade, EffectTrigger.AfterPrevious);
        AnimationEffect whole = sequence.AddEffect(frame, s_fade, EffectTrigger.OnClick);

        Assert.AreEqual("D A", Name(slide, first) + " " + Name(slide, second));
        Assert.AreEqual(first.Node.Timing.GroupId, second.Node.Timing.GroupId);
        Assert.AreNotEqual(first.Node.Timing.GroupId, whole.Node.Timing.GroupId);
        Assert.HasCount(2, slide.Timing!.Builds);
    }

    [TestMethod]
    public void ANodeWithoutAPlace_IsRefused()
    {
        using Presentation presentation = Create(out Slide slide, out SmartArtFrame frame);
        SmartArtNode node = frame.Diagram.Nodes[1];
        node.Remove();

        _ = Assert.ThrowsExactly<ArgumentException>(() => slide.GetOrCreateTiming().MainSequence.AddEffect(node, s_fade, EffectTrigger.OnClick));
    }

    internal static Presentation Create(out Slide slide, out SmartArtFrame frame)
    {
        var presentation = Presentation.Create();
        slide = presentation.Slides.Add(presentation.Layouts[0]);
        frame = slide.Shapes.Shapes.AddSmartArt(
            new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(400), Length.FromPoints(200)),
            SmartArtLayout.BasicProcess,
            new SmartArtCreateOptions { Nodes = [new("A") { Children = [new("B"), new("C")] }, new("D")] });
        return presentation;
    }

    internal static string Name(Slide slide, AnimationEffect effect)
    {
        return ((ShapeTarget)effect.Target!).Resolve(slide).Node?.Text.Paragraphs[0].Text ?? "?";
    }
}
