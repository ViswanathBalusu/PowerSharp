// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;
using static PowerSharp.Tests.Agent.Operations.Media.MediaOps;

namespace PowerSharp.Tests.Agent.Operations.Media;

/// <summary>addMedia, replaceMedia and setPosterFrame (T15.17.02, FR-MED-410).</summary>
[TestClass]
public sealed class MediaOperationTests
{
    [TestMethod]
    public void AddMedia_MakesTheFrameWithItsSettings()
    {
        using Presentation presentation = Deck();
        presentation.MediaTimingService = new MediaOps.Timing();
        AddMediaOperation operation = Add(presentation) with
        {
            Name = "Intro",
            AltText = "A tour",
            Poster = new MediaSourceSpecJson { DataUri = PictureUri },
            Playback = new MediaPlaybackJson { Loop = true },
            Trim = new MediaTrimJson { Start = 100, End = 200 },
            Fade = new MediaFadeJson { In = 50 },
        };

        _ = Kit.Apply(presentation, operation).Applied();

        VideoFrame added = presentation.Slides[0].Shapes.Shapes.OfType<VideoFrame>().Last();
        Assert.AreEqual(("Intro", "A tour"), (added.Name, added.AltText));
        Assert.IsFalse(added.RendersPlaceholder);
        Assert.IsTrue(added.Playback.Loop);
        Assert.AreEqual(100, added.Trim.Start.TotalMilliseconds);
        Assert.AreEqual(200, added.Trim.End.TotalMilliseconds);
        Assert.AreEqual(50, added.Fade.In.TotalMilliseconds);
    }

    [TestMethod]
    public void AddMedia_DryRunAndRollback()
    {
        // The media collection counts its changes and keeps what a rollback leaves unused; what a save writes is what counts.
        OperationTestKit kit = Kit.WithSnapshot(static deck => Convert.ToBase64String(ObjectDecks.Save(deck)));
        using Presentation dry = Deck();
        using Presentation real = Deck();
        _ = kit.DryRunEqualsRealRun(dry, real, ApplyOptions.Default, Add(real));

        using Presentation rejected = Deck();
        _ = kit.RollsBack(rejected, Add(rejected), new SetPosterFrameOperation { Target = "slide:999/shape:1", Image = new MediaSourceSpecJson { DataUri = PictureUri } });
    }

    [TestMethod]
    public void WrongData_IsRefused()
    {
        using Presentation presentation = Deck();

        Assert.AreEqual("PSA1501", Error(presentation, Add(presentation) with { Source = new MediaSourceSpecJson { DataUri = "data:;base64,AQID" } }).Code);
        Assert.AreEqual("PSA1501", Error(presentation, Add(presentation) with { Kind = AddMediaKind.Audio }).Code);
        Assert.AreEqual("PSA1503", Error(presentation, Add(presentation) with { Trim = new MediaTrimJson { Start = -1 } }).Code);
        presentation.MediaTimingService = null;
        Assert.AreEqual("PSA3806", Error(presentation, Add(presentation) with { Playback = new MediaPlaybackJson { Loop = true } }).Code);
    }

    [TestMethod]
    public void SetPosterFrame_GivesThePicture_AndRefusesOtherData()
    {
        using Presentation presentation = Deck();
        string target = Ref(Film(presentation));

        Assert.AreEqual("PSA1501", Error(presentation, new SetPosterFrameOperation { Target = target, Image = new MediaSourceSpecJson { DataUri = Mp4 } }).Code);
        _ = Kit.Apply(presentation, new SetPosterFrameOperation { Target = target, Image = new MediaSourceSpecJson { DataUri = PictureUri } }).Applied();

        Assert.IsFalse(Film(presentation).RendersPlaceholder);
    }

    private static AddMediaOperation Add(Presentation presentation)
    {
        var bounds = new BoundsJson { X = LengthJson.FromEmu(0), Y = LengthJson.FromEmu(0), Width = LengthJson.FromEmu(914400), Height = LengthJson.FromEmu(914400) };
        return new AddMediaOperation { Parent = SlideRef(presentation), Kind = AddMediaKind.Video, Source = new MediaSourceSpecJson { DataUri = Mp4 }, Bounds = bounds };
    }
}
