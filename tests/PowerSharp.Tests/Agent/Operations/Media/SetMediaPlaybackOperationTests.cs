// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.Media;
using PowerSharp.Primitives;
using static PowerSharp.Tests.Agent.Operations.Media.MediaOps;

namespace PowerSharp.Tests.Agent.Operations.Media;

/// <summary>setMediaPlayback through a timing service (T15.17.03, FR-MED-411).</summary>
[TestClass]
public sealed class SetMediaPlaybackOperationTests
{
    [TestMethod]
    public void TheParameters_ReachTheTimingService()
    {
        using Presentation presentation = Deck();
        presentation.MediaTimingService = new MediaOps.Timing();

        _ = Kit.Apply(presentation, new SetMediaPlaybackOperation
        {
            Target = Ref(Film(presentation)),
            Start = MediaStartJson.Automatically,
            Volume = new MediaVolumeJson(JsonElement.Parse("0.25")),
            PlayAcrossSlides = new SlideCountJson(JsonElement.Parse("\"all\"")),
            FullScreen = true,
        }).Applied();

        MediaPlayback playback = Film(presentation).Playback;
        Assert.AreEqual(MediaStart.Automatically, playback.Start);
        Assert.AreEqual(Ratio.FromFraction(0.25), playback.Volume.Level);
        Assert.AreEqual(int.MaxValue, playback.PlayAcrossSlides);
        Assert.IsTrue(playback.FullScreen);
        Assert.IsFalse(playback.Loop);
    }

    [TestMethod]
    public void ASoundCannotFillTheScreen_AndBadValuesAreRefused()
    {
        using Presentation presentation = Deck();
        presentation.MediaTimingService = new MediaOps.Timing();
        string target = Ref(Sound(presentation));

        Assert.AreEqual("PSA1514", Error(presentation, new SetMediaPlaybackOperation { Target = target, FullScreen = true }).Code);
        Assert.AreEqual("PSA3806", Error(presentation, new SetMediaPlaybackOperation { Target = target, Volume = new MediaVolumeJson(JsonElement.Parse("2")) }).Code);
    }

    [TestMethod]
    public void WithoutATimingService_TheErrorSaysSo()
    {
        using Presentation presentation = Deck();
        presentation.MediaTimingService = null;

        OpError error = Error(presentation, new SetMediaPlaybackOperation { Target = Ref(Film(presentation)), Loop = true });

        Assert.AreEqual("PSA3806", error.Code);
        StringAssert.Contains(error.Message, "IMediaTimingService");
    }

    [TestMethod]
    public void TheTimingOfTheSlide_HasThePlayback()
    {
        using Presentation presentation = Deck();

        _ = Kit.Apply(presentation, new SetMediaPlaybackOperation { Target = Ref(Film(presentation)), Start = MediaStartJson.Automatically, Loop = true, Volume = new MediaVolumeJson(JsonElement.Parse("\"mute\"")) }).Applied();

        MediaPlayback playback = Film(presentation).Playback;
        Assert.AreEqual((MediaStart.Automatically, true, true), (playback.Start, playback.Loop, playback.Volume.Muted));
        Assert.IsNotNull(Film(presentation).FindAncestor<Slide>()!.Timing);
    }

    [TestMethod]
    public void ATiming_BeyondALimit_IsLeftAlone()
    {
        using Presentation presentation = Deck();
        Film(presentation).FindAncestor<Slide>()!.SetTiming(new PowerSharp.Animation.SlideTiming { IsReadOnly = true });

        Assert.AreEqual("PSA3806", Error(presentation, new SetMediaPlaybackOperation { Target = Ref(Film(presentation)), Loop = true }).Code);
    }
}
