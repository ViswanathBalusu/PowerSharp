// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>The effects of a slide as the animation pane shows them (T20.11.01).</summary>
[TestClass]
[Requirement("FR-ANI-140")]
[Requirement("FR-ANI-141")]
[Requirement("FR-ANI-156")]
public sealed class SequenceViewTests
{
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void TheEffectsOfEachDeck_HaveTheOrderAndTheTriggersOfTheAnimationPane()
    {
        // The names of the slides are the effects that PowerPoint was asked for; without one, the shape has the number of the effect.
        using Presentation presentation = EditDeck.Load();
        int count = 0;
        foreach (Slide slide in presentation.Slides)
        {
            if (slide.Name?.StartsWith("before", StringComparison.Ordinal) != true || slide.Name.EndsWith("interactive", StringComparison.Ordinal))
            {
                continue;
            }

            string[] tokens = slide.Name[(slide.Name.IndexOf(": ", StringComparison.Ordinal) + 2)..].Split(' ');
            IReadOnlyList<AnimationEffect> effects = slide.Timing!.MainSequence.Effects;
            Assert.AreEqual(string.Concat(tokens.Select(static token => token[0])), Triggers(effects), slide.Name);
            for (int i = 0; i < tokens.Length; i++)
            {
                int shape = tokens[i].Contains('@', StringComparison.Ordinal) ? tokens[i][^1] - '0' : i + 1;
                Assert.AreEqual(new ShapeTarget(slide.Shapes.Shapes[shape - 1].Id), effects[i].Target, slide.Name);
                Assert.IsTrue(effects[i].MatchesTemplate, slide.Name);
            }

            count++;
        }

        Assert.IsGreaterThan(140, count);
    }

    [TestMethod]
    public void ViewsOfTheSame_AreEqual()
    {
        using Presentation presentation = TargetDeck.WithEffects("", TargetDeck.Paragraphs(0, 1));
        SlideTiming timing = presentation.Slides[0].Timing!;
        MainSequence sequence = timing.MainSequence;

        Assert.AreEqual(sequence, timing.MainSequence);
        Assert.AreEqual(sequence.GetHashCode(), timing.MainSequence.GetHashCode());
        Assert.AreEqual(sequence.Effects[0], timing.MainSequence.Effects[0]);
        Assert.AreEqual(sequence.Effects[0].GetHashCode(), timing.MainSequence.Effects[0].GetHashCode());
        Assert.AreNotEqual(sequence.Effects[0], sequence.Effects[1]);
        Assert.AreEqual(sequence, sequence.Effects[0].Sequence);
        Assert.AreEqual(2, sequence.ClickCount);
    }

    [TestMethod]
    public void ALook_CreatesNothing_AndTheFirstEffectDoes()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        SlideTiming timing = slide.GetOrCreateTiming();
        long version = presentation.Version;

        Assert.IsEmpty(timing.MainSequence.Effects);
        Assert.IsEmpty(timing.InteractiveSequences);
        Assert.IsNull(timing.MainSequence.Node);
        Assert.AreEqual(0, timing.MainSequence.ClickCount);
        Assert.AreEqual(version, presentation.Version);

        MainSequence before = timing.MainSequence;
        AnimationEffect effect = before.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        Assert.AreEqual(effect, before.Effects.Single());
        Assert.AreEqual(version + 1, presentation.Version, "An edit is one change.");
    }

    [TestMethod]
    public void TheEffectsOfAShapeAndOfAParagraph_AreFound()
    {
        using Presentation presentation = TargetDeck.WithEffects("", TargetDeck.Paragraphs(0, 1), TargetDeck.Paragraphs(2, 2));
        Slide slide = presentation.Slides[0];
        MainSequence sequence = slide.Timing!.MainSequence;
        IReadOnlyList<AnimationEffect> all = sequence.Effects;
        IReadOnlyList<PowerSharp.RichText.Paragraph> paragraphs = TargetDeck.Text(presentation).Paragraphs;

        CollectionAssert.AreEqual(all.ToArray(), sequence.GetEffects(slide.Shapes.FindById(2)!).ToArray());
        Assert.AreEqual(3, sequence.GetEffectCount(slide.Shapes.FindById(2)!));
        Assert.IsEmpty(sequence.GetEffects(slide.Shapes.FindById(4)!));
        Assert.AreEqual(all[1], sequence.GetEffects(paragraphs[0]).Single());
        Assert.AreEqual(all[1], sequence.GetEffects(paragraphs[1]).Single());
        Assert.AreEqual(all[2], sequence.GetEffects(paragraphs[2]).Single());
        Assert.IsEmpty(sequence.GetEffects(paragraphs[3]));
        Assert.IsEmpty(sequence.GetEffects(presentation.Slides[1].Shapes.FindById(2)!), "The shape 2 of another slide.");
    }

    [TestMethod]
    public void AnEffectThatWasRemoved_IsInNoSequence()
    {
        using Presentation presentation = TargetDeck.WithEffects("");
        MainSequence sequence = presentation.Slides[0].Timing!.MainSequence;
        AnimationEffect effect = sequence.Effects[0];
        sequence.RemoveEffect(effect);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => effect.Sequence);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => effect.Trigger = EffectTrigger.WithPrevious);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => effect.Timing.Delay = TimeSpan.FromSeconds(1));
        _ = Assert.ThrowsExactly<ArgumentException>(() => sequence.RemoveEffect(effect));
    }

    private static string Triggers(IReadOnlyList<AnimationEffect> effects)
    {
        return string.Concat(effects.Select(static effect => effect.Trigger switch { EffectTrigger.OnClick => 'c', EffectTrigger.WithPrevious => 'w', _ => 'a' }));
    }
}
