// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>Effects that a click on a shape or a bookmark starts (T20.11.06).</summary>
[TestClass]
[Requirement("FR-ANI-044")]
[Requirement("FR-ANI-152")]
[Requirement("FR-ANI-264")]
public sealed class InteractiveSequenceTests
{
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("remove", 3)]
    [DataRow("move", 1)]
    [DataRow("trigger", 2)]
    [DataRow("add", 1)]
    [DataRow("triggershape", 1)]
    public void AnEdit_GivesWhatPowerPointWrote(string command, int atLeast)
    {
        EditDeck.Compare(command, atLeast, isInteractive: true);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void EffectsAddedForAShape_GiveWhatPowerPointWrote()
    {
        using Presentation presentation = EditDeck.Load();
        Slide slide = presentation.Slides.Single(static slide => slide.Name == "before 302: interactive");
        System.Xml.Linq.XElement? expected = EditDeck.Write(slide.Timing);
        slide.Timing!.RemoveInteractiveSequence(slide.Timing.InteractiveSequences.Single());
        Assert.IsEmpty(slide.Timing.Builds);

        InteractiveSequence sequence = slide.Timing.AddInteractiveSequence(slide.Shapes.Shapes[3]);
        _ = sequence.AddEffect(slide.Shapes.Shapes[0], EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        _ = sequence.AddEffect(slide.Shapes.Shapes[1], EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);

        Assert.AreEqual(string.Empty, EditDeck.Difference(expected, slide.Timing));
    }

    [TestMethod]
    public void ATrigger_HasOneSequence()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        SlideTiming timing = slide.GetOrCreateTiming();
        InteractiveSequence sequence = timing.AddInteractiveSequence(slide.Shapes.FindById(4)!);
        long version = presentation.Version;

        Assert.AreEqual(sequence, timing.AddInteractiveSequence(slide.Shapes.FindById(4)!));
        Assert.AreEqual(version, presentation.Version);
        Assert.AreSame(slide.Shapes.FindById(4), sequence.TriggerShape);
        Assert.IsNull(sequence.TriggerBookmark);

        InteractiveSequence other = timing.AddInteractiveSequence(slide.Shapes.FindById(6)!);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => other.TriggerShape = slide.Shapes.FindById(4)!);
        _ = Assert.ThrowsExactly<ArgumentException>(() => other.TriggerShape = null);
        _ = Assert.ThrowsExactly<ArgumentException>(() => other.TriggerShape = presentation.Slides[1].Shapes.FindById(4)!);
        other.TriggerShape = slide.Shapes.FindById(7)!;
        Assert.AreEqual(7u, other.TriggerShape.Id);
        Assert.AreEqual(other.Node.Timing.StartConditions.Single(), other.Node.NextConditions.Single());
        Assert.IsTrue(timing.IsCanonical);

        timing.RemoveInteractiveSequence(other);
        Assert.AreEqual(sequence, timing.InteractiveSequences.Single());
        _ = Assert.ThrowsExactly<ArgumentException>(() => timing.RemoveInteractiveSequence(other));
    }

    [TestMethod]
    public void ABookmark_StartsASequence_ThatComesBackFromTheFile()
    {
        using Presentation presentation = MediaOps.Deck();
        VideoFrame film = MediaOps.Film(presentation);
        Slide slide = presentation.Slides[0];
        _ = film.AddBookmark("Here", TimeSpan.FromMilliseconds(100));
        SlideTiming timing = slide.GetOrCreateTiming();

        InteractiveSequence sequence = timing.AddBookmarkSequence(film, film.Bookmarks[0]);
        Assert.AreEqual(sequence, timing.AddBookmarkSequence(film, film.Bookmarks[0]));
        Assert.AreNotEqual(sequence, timing.AddInteractiveSequence(film), "A click on the film is another trigger.");
        _ = Assert.ThrowsExactly<ArgumentException>(() => timing.AddBookmarkSequence(film, new MediaBookmark("There", TimeSpan.Zero)));
        _ = sequence.AddEffect(film, EffectPresets.Resolve(EffectType.Spin), EffectTrigger.AfterPrevious);

        using Presentation loaded = AnimationDeck.Load(AnimationDeck.Save(presentation));
        InteractiveSequence read = loaded.Slides[0].Timing!.InteractiveSequences.Single(static sequence => sequence.TriggerBookmark is not null);
        Assert.AreEqual("Here", read.TriggerBookmark);
        Assert.AreEqual(film.Id, read.TriggerShape!.Id);
        Assert.HasCount(1, read.Effects);
    }

    [TestMethod]
    public void ASequenceThatLostItsLastEffect_GetsANewOne()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        SlideTiming timing = slide.GetOrCreateTiming();
        InteractiveSequence sequence = timing.AddInteractiveSequence(slide.Shapes.FindById(4)!);
        _ = sequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        sequence.Clear();
        Assert.IsEmpty(timing.InteractiveSequences);
        Assert.IsEmpty(sequence.Effects);

        AnimationEffect effect = sequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Wipe), EffectTrigger.OnClick);
        Assert.AreEqual(sequence, timing.InteractiveSequences.Single());
        Assert.AreEqual(sequence, effect.Sequence);
        Assert.HasCount(1, timing.Builds);
    }
}
