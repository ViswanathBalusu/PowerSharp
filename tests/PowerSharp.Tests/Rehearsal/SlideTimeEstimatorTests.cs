// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rehearsal;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Rehearsal;

/// <summary>The time of a slide (T40.31.02): each part alone, and all together. The sound of the tests takes one second.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-280")]
[Requirement("TR-ENH-017")]
public sealed class SlideTimeEstimatorTests
{
    private static readonly EffectPresetKey s_fade = new(EffectClass.Entrance, 10);

    [TestMethod]
    public void AnEmptySlide_TakesNoTime()
    {
        using Presentation deck = Deck(out Slide slide);

        SlideTimeEstimate estimate = SlideTimeEstimator.Estimate(slide);

        Assert.AreEqual(ElementRef.Of(slide), estimate.Ref);
        Assert.AreEqual(TimeSpan.Zero, estimate.Total);
        Assert.IsEmpty(estimate.Media);
        Assert.IsFalse(estimate.HasUnknownDurations);
        Assert.IsNull(slide.Timing);
    }

    // Two clicks: 500 ms with 700 ms after it, and 1 s with an effect of 2 s that begins 250 ms later.
    [TestMethod]
    public void ClickSteps_AreAddedWithoutAWait()
    {
        using Presentation deck = Deck(out Slide slide);
        Effect(slide, EffectTrigger.OnClick, 500);
        Effect(slide, EffectTrigger.AfterPrevious, 700);
        Effect(slide, EffectTrigger.OnClick, 1000);
        Effect(slide, EffectTrigger.WithPrevious, 2000, 250);

        SlideTimeEstimate estimate = SlideTimeEstimator.Estimate(slide);

        Assert.AreEqual(TimeSpan.FromMilliseconds(500 + 700 + 2250), estimate.AnimationTime);
        Assert.AreEqual(estimate.AnimationTime, estimate.Total);
    }

    [TestMethod]
    public void TheTransition_Counts()
    {
        using Presentation deck = Deck(out Slide slide);
        SlideTransition transition = slide.GetOrCreateTransition();
        transition.Set(TransitionKind.Fade);
        transition.Duration = TimeSpan.FromMilliseconds(1500);

        Assert.AreEqual(TimeSpan.FromMilliseconds(1500), SlideTimeEstimator.Estimate(slide).TransitionTime);
    }

    [TestMethod]
    [DataRow(MediaStart.Automatically, 1000)]
    [DataRow(MediaStart.InClickSequence, 1000)]
    [DataRow(MediaStart.WhenClicked, 0)]
    public void Media_CountWhenTheSlideStartsThem(MediaStart start, int milliseconds)
    {
        using Presentation deck = Deck(out Slide slide);
        MediaFrame sound = Sound(slide, start);

        SlideTimeEstimate estimate = SlideTimeEstimator.Estimate(slide);

        Assert.AreEqual(TimeSpan.FromMilliseconds(milliseconds), estimate.AnimationTime + estimate.MediaTime);
        Assert.AreEqual(milliseconds > 0 ? new SlideMediaTime(ElementRef.Of(sound), TimeSpan.FromSeconds(1)) : null, estimate.Media.SingleOrDefault());
    }

    [TestMethod]
    public void TrimmedMedia_AreShorter_AndMediaOverSlidesHoldNoneUp()
    {
        using Presentation deck = Deck(out Slide slide);
        MediaFrame sound = Sound(slide, MediaStart.Automatically);
        sound.Trim = new MediaTrim(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300));
        Assert.AreEqual(TimeSpan.FromMilliseconds(600), SlideTimeEstimator.Estimate(slide).Total);

        sound.Playback = sound.Playback with { PlayAcrossSlides = 3 };
        Assert.AreEqual(TimeSpan.Zero, SlideTimeEstimator.Estimate(slide).MediaTime);
    }

    // The sound and an effect of 700 ms start together: the effect does not make the slide longer, and nothing is counted twice.
    [TestMethod]
    public void MediaBesideEffects_CountOnlyWhatIsLonger()
    {
        using Presentation deck = Deck(out Slide slide);
        _ = Sound(slide, MediaStart.Automatically);
        Effect(slide, EffectTrigger.WithPrevious, 700);

        SlideTimeEstimate estimate = SlideTimeEstimator.Estimate(slide);

        Assert.AreEqual(TimeSpan.FromMilliseconds(700), estimate.AnimationTime);
        Assert.AreEqual(TimeSpan.FromMilliseconds(300), estimate.MediaTime);
    }

    [TestMethod]
    public void MediaOfUnknownLength_AreReported()
    {
        using Presentation deck = Deck(out Slide slide);
        MediaFrame film = slide.Shapes.Shapes.AddVideo(new byte[] { 1, 2, 3 }, Box, "video/mp4");
        film.Playback = film.Playback with { Start = MediaStart.Automatically };

        SlideTimeEstimate estimate = SlideTimeEstimator.Estimate(slide);

        Assert.AreEqual(new SlideMediaTime(ElementRef.Of(film), null), estimate.Media.Single());
        Assert.IsTrue(estimate.HasUnknownDurations);
    }

    // 65 words at 130 in a minute are 30 s; the transition takes 2 s, the effect 0.5 s and the sound after it 1 s.
    [TestMethod]
    public void ASlideWithEverything_IsTheSum_AndStaysAsItIs()
    {
        using Presentation deck = Deck(out Slide slide);
        slide.EnsureNotes().Text = string.Join(' ', Enumerable.Repeat("word", 65));
        SlideTransition transition = slide.GetOrCreateTransition();
        transition.Set(TransitionKind.Fade);
        transition.Duration = TimeSpan.FromSeconds(2);
        Effect(slide, EffectTrigger.OnClick, 500);
        _ = Sound(slide, MediaStart.InClickSequence);
        long version = deck.Version;

        SlideTimeEstimate estimate = SlideTimeEstimator.Estimate(slide);
        SlideTimeEstimate slow = SlideTimeEstimator.Estimate(slide, new RehearsalOptions { WordsPerMinute = 65 });

        Assert.AreEqual(TimeSpan.FromSeconds(30), estimate.SpeakingTime);
        Assert.AreEqual(TimeSpan.FromSeconds(33.5), estimate.Total);
        Assert.AreEqual(TimeSpan.FromSeconds(63.5), slow.Total);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        using Presentation deck = Deck(out Slide slide);

        _ = Assert.Throws<ArgumentNullException>(() => SlideTimeEstimator.Estimate(null!));
        _ = Assert.Throws<ArgumentException>(() => SlideTimeEstimator.Estimate(slide, new RehearsalOptions { WordsPerMinute = 0 }));
        deck.Slides.Remove(slide);
        _ = Assert.Throws<ArgumentException>(() => SlideTimeEstimator.Estimate(slide));
    }

    private static Rect2D Box => new(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(100), Length.FromPoints(50));

    private static Presentation Deck(out Slide slide)
    {
        var deck = Presentation.Create();
        slide = deck.Slides.Add(deck.Layouts[^1]);
        return deck;
    }

    private static void Effect(Slide slide, EffectTrigger trigger, int milliseconds, int delay = 0)
    {
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(Box, "Text");
        AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(shape, s_fade, trigger, new EffectOptions { Duration = TimeSpan.FromMilliseconds(milliseconds) });
        if (delay > 0)
        {
            effect.Timing.Delay = TimeSpan.FromMilliseconds(delay);
        }
    }

    private static MediaFrame Sound(Slide slide, MediaStart start)
    {
        MediaFrame sound = slide.Shapes.Shapes.AddAudio(MediaOps.Wave(), Box, "audio/wav");
        sound.Playback = sound.Playback with { Start = start };
        return sound;
    }
}
