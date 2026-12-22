// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Animation;

/// <summary>The playback of media in the timing of the page (T20.06.05). What PowerPoint writes for each setting is in corpus/animation/timing/README.md.</summary>
[TestClass]
[Requirement("FR-ANI-113")]
[Requirement("FR-MED-040")]
public sealed class MediaPlaybackTimingTests
{
    public static IEnumerable<object[]> Settings()
    {
        foreach (bool video in new[] { false, true })
        {
            foreach (MediaStart start in new[] { MediaStart.InClickSequence, MediaStart.Automatically, MediaStart.WhenClicked })
            {
                yield return [video, MediaPlayback.Default with { Start = start }];
            }

            yield return [video, MediaPlayback.Default with { Loop = true, Rewind = true, HideWhenNotPlaying = true, PlayAcrossSlides = int.MaxValue }];
            yield return [video, MediaPlayback.Default with { Volume = new MediaVolume(Ratio.FromPercent(12.5), true), PlayAcrossSlides = 4 }];
        }

        yield return [true, MediaPlayback.Default with { FullScreen = true }];
    }

    [TestMethod]
    [DynamicData(nameof(Settings))]
    public void WhatIsSet_ComesBack_AlsoFromTheFile(bool video, MediaPlayback playback)
    {
        using Presentation presentation = MediaOps.Deck();
        Frame(presentation, video).Playback = playback;
        Assert.AreEqual(playback, Frame(presentation, video).Playback);
        SlideTiming timing = Frame(presentation, video).FindAncestor<Slide>()!.Timing!;
        Assert.IsTrue(timing.IsCanonical);

        byte[] saved = AnimationDeck.Save(presentation);
        var codes = new List<string>();
        using Presentation again = AnimationDeck.Load(saved, codes);
        Assert.AreEqual(playback, Frame(again, video).Playback);
        Assert.IsEmpty(codes.Where(static code => code.StartsWith("PS20", StringComparison.Ordinal)));
        string xml = AnimationDeck.Tail(saved, RepairDeck.Slide1);
        Assert.IsEmpty(TimingSchema.Validate(TimingFixtures.Parse(xml[xml.IndexOf("<p:timing", StringComparison.Ordinal)..])));

        long version = again.Version;
        Frame(again, video).Playback = playback;
        Assert.AreEqual(version, again.Version, "The values are there.");
        Frame(again, video).Playback = playback with { Loop = !playback.Loop };
        Assert.AreEqual(version + 1, again.Version);
    }

    [TestMethod]
    public void TheStart_CanChange_AndLeavesNothingBehind()
    {
        using Presentation presentation = MediaOps.Deck();
        MediaFrame film = MediaOps.Film(presentation);
        SlideTiming? timing = null;
        foreach (MediaStart start in new[] { MediaStart.InClickSequence, MediaStart.Automatically, MediaStart.WhenClicked, MediaStart.InClickSequence, MediaStart.WhenClicked })
        {
            film.Playback = film.Playback with { Start = start };
            timing = film.FindAncestor<Slide>()!.Timing!;

            Assert.AreEqual(start, film.Playback.Start);
            Assert.IsTrue(timing.IsCanonical);
            Assert.HasCount(start == MediaStart.WhenClicked ? 1 : 2, EffectNodes.Of(timing));
        }

        Assert.IsNull(CanonicalNodes.FindMainSequence(timing!));
        Assert.HasCount(1, EffectNodes.NodesOf(timing!.Root).OfType<MediaTimeNode>());
    }

    [TestMethod]
    public void AFrame_WithoutTiming_HasTheDefault()
    {
        using Presentation presentation = MediaOps.Deck();

        Assert.AreEqual(MediaPlayback.Default, MediaOps.Sound(presentation).Playback);
        Assert.IsFalse(MediaOps.Sound(presentation).IsNarration);
        Assert.IsNull(MediaOps.Sound(presentation).FindAncestor<Slide>()!.Timing);
    }

    private static MediaFrame Frame(Presentation presentation, bool video)
    {
        return video ? MediaOps.Film(presentation) : MediaOps.Sound(presentation);
    }
}
