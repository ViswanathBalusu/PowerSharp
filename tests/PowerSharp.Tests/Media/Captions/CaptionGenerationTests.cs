// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Media.Captions;

/// <summary>Generating captions (T15.05.02, T15.05.03, FR-MED-065).</summary>
[TestClass]
public sealed class CaptionGenerationTests
{
    private const string Vtt = "WEBVTT\n\n00:00.000 --> 00:02.000\nSpoken words\n";

    [TestMethod]
    public async Task TheMediaGoesToTheGenerator_AndTheResultBecomesATrack()
    {
        using Presentation presentation = Deck(out VideoFrame video);
        var generator = new FakeCaptionGenerator(static _ => Vtt);
        var request = new CaptionGenerationRequest { Label = "Auto", Language = "de", MaxCueLength = 40 };

        CaptionTrack track = await video.Captions.GenerateAsync(generator, request);

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, generator.Media);
        Assert.AreEqual("video/mp4", generator.ContentType);
        Assert.AreSame(request, generator.Request);
        Assert.AreSame(track, video.Captions.Single());
        Assert.AreEqual("Auto", track.Label);
        Assert.AreEqual("de", track.Language);
        Assert.AreEqual("Spoken words", track.GetPlainText());
    }

    [TestMethod]
    public async Task InvalidOutput_IsRefused_AndNothingIsAdded()
    {
        using Presentation presentation = Deck(out VideoFrame video);
        long revision = video.Captions.Count;

        _ = await Assert.ThrowsExactlyAsync<ArgumentException>(
            async () => await video.Captions.GenerateAsync(new FakeCaptionGenerator(static _ => "no captions"), new CaptionGenerationRequest { Label = "Auto" }));

        Assert.AreEqual(revision, video.Captions.Count);
    }

    [TestMethod]
    public async Task CancellationAndFailures_Propagate_AndNothingIsAdded()
    {
        using Presentation presentation = Deck(out VideoFrame video);
        using var source = new CancellationTokenSource();
        var cancelled = new FakeCaptionGenerator(token =>
        {
            source.Cancel();
            token.ThrowIfCancellationRequested();
            return Vtt;
        });
        var request = new CaptionGenerationRequest { Label = "Auto" };

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await video.Captions.GenerateAsync(cancelled, request, source.Token));
        _ = await Assert.ThrowsExactlyAsync<NotSupportedException>(
            async () => await video.Captions.GenerateAsync(new FakeCaptionGenerator(static _ => throw new NotSupportedException()), request));
        Assert.IsEmpty(video.Captions);
    }

    private static Presentation Deck(out VideoFrame video)
    {
        Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(2));
        video = presentation.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 1, 2, 3 }, bounds, "video/mp4");
        return presentation;
    }
}
