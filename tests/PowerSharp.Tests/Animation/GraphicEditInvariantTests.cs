// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class GraphicEditInvariantTests
{
    private static readonly EffectPresetKey s_fade = EffectPresets.Resolve(EffectType.Fade);

    [TestMethod]
    [Requirement("FR-ANI-255")]
    public void EditsOfTheTree_KeepTheEffectsOnTheirNodes()
    {
        using Presentation presentation = SmartArtBuildTests.Create(out Slide slide, out SmartArtFrame frame);
        IReadOnlyList<AnimationEffect> effects = slide.GetOrCreateTiming().MainSequence.AddEffects(frame, DiagramBuildKind.One, s_fade, EffectTrigger.OnClick);

        frame.Diagram.Nodes[1].Text.SetText("E");
        _ = frame.Diagram.Nodes[1].AddChild("F");
        frame.Diagram.Nodes[0].Children[1].Promote();

        Assert.AreEqual("A B C E", string.Join(' ', effects.Select(effect => SmartArtBuildTests.Name(slide, effect))));
        Assert.HasCount(4, slide.Timing!.MainSequence.Effects);
    }

    [TestMethod]
    [Requirement("FR-ANI-255")]
    public void ARemovedNode_TakesItsEffectWithIt_AndTheOthersKeepTheirTriggers()
    {
        using Presentation presentation = SmartArtBuildTests.Create(out Slide slide, out SmartArtFrame frame);
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;
        _ = sequence.AddEffects(frame, DiagramBuildKind.LevelAtOnce, s_fade, EffectTrigger.OnClick);

        frame.Diagram.Nodes[0].Children[0].Remove();

        // A c, D w, B c, C w: the effect of C came with the one that is gone, and now comes with the ones before.
        Assert.AreEqual("A OnClick, D WithPrevious, C WithPrevious", string.Join(", ", sequence.Effects.Select(effect => SmartArtBuildTests.Name(slide, effect) + " " + effect.Trigger)));
        Assert.IsTrue(slide.Timing!.IsCanonical);
        Assert.HasCount(1, slide.Timing.Builds);
    }
}
