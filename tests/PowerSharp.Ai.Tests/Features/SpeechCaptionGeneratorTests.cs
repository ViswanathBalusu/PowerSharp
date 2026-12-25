// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

#pragma warning disable MEAI001, PSEXP001 // The speech clients of Microsoft.Extensions.AI are experimental, and so is what uses them.

namespace PowerSharp.Ai.Tests.Features;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-212")]
public sealed class SpeechCaptionGeneratorTests
{
    private static readonly CaptionGenerationRequest s_request = new() { Label = "English", Language = "en-US" };

    [TestMethod]
    public async Task Cues_HaveTheTimesOfTheClient_InTheirOrder()
    {
        using var client = new Speech(Said("Second.", 3_661.5, 3_662.25), Said("First.", 0.5, 2));

        Assert.AreEqual(
            "WEBVTT\n\n00:00:00.500 --> 00:00:02.000\nFirst.\n\n01:01:01.500 --> 01:01:02.250\nSecond.\n",
            await GenerateAsync(client, s_request));
    }

    [TestMethod]
    public async Task TheLanguage_GoesToTheClient_AndTheOptionsOfTheCallerStay()
    {
        using var client = new Speech(Said("Hallo", 0, 1));
        var options = new SpeechToTextOptions { ModelId = "speech-1", SpeechLanguage = "fr-FR" };

        _ = await new SpeechCaptionGenerator(client, options).GenerateWebVttAsync(new MemoryStream([1]), "video/mp4", s_request with { Language = "de-DE" }, CancellationToken.None);

        Assert.AreEqual("de-DE", client.Options!.SpeechLanguage);
        Assert.AreEqual("speech-1", client.Options.ModelId);
        Assert.AreEqual("fr-FR", options.SpeechLanguage);
    }

    [TestMethod]
    public async Task NothingSpoken_IsAFileWithoutCues()
    {
        using var client = new Speech(Said("  ", 0, 1), new SpeechToTextResponseUpdate { Kind = SpeechToTextResponseUpdateKind.SessionClose });

        Assert.AreEqual("WEBVTT\n", await GenerateAsync(client, s_request));
    }

    [TestMethod]
    public async Task WithoutAClient_TheMessageSaysWhatIsMissing()
    {
        InvalidOperationException failure = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => GenerateAsync(null, s_request));

        Assert.Contains("speech-to-text client", failure.Message);
    }

    [TestMethod]
    public async Task ALongSegment_IsCut_AndItsTimeIsShared()
    {
        using var client = new Speech(Said("one two three four", 0, 18));

        Assert.AreEqual(
            "WEBVTT\n\n00:00:00.000 --> 00:00:08.000\none two\n\n00:00:08.000 --> 00:00:18.000\nthree four\n",
            await GenerateAsync(client, s_request with { MaxCueLength = 10 }));
    }

    [TestMethod]
    public async Task TextOfTheClient_IsNoMarkup_AndCannotStartACue()
    {
        using var client = new Speech(Said("a <b> & c\n\n00:00:00.000 --> 00:00:01.000", 0, 1));

        Assert.AreEqual("WEBVTT\n\n00:00:00.000 --> 00:00:01.000\na &lt;b&gt; &amp; c 00:00:00.000 --&gt; 00:00:01.000\n", await GenerateAsync(client, s_request));
    }

    [TestMethod]
    public async Task TextThatIsStillChanging_IsLeftOut_WhenTheWholeFollows()
    {
        using var client = new Speech(
            new SpeechToTextResponseUpdate("Good mor") { Kind = SpeechToTextResponseUpdateKind.TextUpdating },
            Said("Good morning.", 0, 1));

        Assert.AreEqual("WEBVTT\n\n00:00:00.000 --> 00:00:01.000\nGood morning.\n", await GenerateAsync(client, s_request));
    }

    [TestMethod]
    public async Task TextWithoutTimes_IsAFailure()
    {
        using var client = new Speech(new SpeechToTextResponseUpdate("Hello") { Kind = SpeechToTextResponseUpdateKind.TextUpdated });

        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => GenerateAsync(client, s_request));

        Assert.AreEqual(AiFailureCause.InvalidAnswer, failure.Cause);
    }

    [TestMethod]
    public async Task AClientThatFails_OrSaysSo_IsAFailure()
    {
        using var throwing = new Speech { Failure = new IOException("gone") };
        using var telling = new Speech(new SpeechToTextResponseUpdate { Kind = SpeechToTextResponseUpdateKind.Error });

        PowerSharpAiException thrown = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => GenerateAsync(throwing, s_request));
        PowerSharpAiException told = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => GenerateAsync(telling, s_request));

        Assert.AreEqual(AiFailureCause.Client, thrown.Cause);
        Assert.IsInstanceOfType<IOException>(thrown.InnerException);
        Assert.AreEqual(AiFailureCause.Client, told.Cause);
    }

    [TestMethod]
    public async Task TheFile_BecomesATrackOfTheVideo()
    {
        using Presentation deck = FakeModel.Deck();
        VideoFrame video = deck.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 1, 2, 3 }, new Rect2D(Length.Zero, Length.Zero, Length.FromInches(2), Length.FromInches(1)), "video/mp4");
        using var client = new Speech(Said("Good morning.", 0, 1));

        CaptionTrack track = await video.Captions.GenerateAsync(new SpeechCaptionGenerator(client), s_request);

        Assert.AreEqual("en-US", track.Language);
        Assert.AreEqual("English", track.Label);
        Assert.HasCount(1, video.Captions);
    }

    [TestMethod]
    public async Task Cancellation_IsNoFailure()
    {
        using var client = new Speech(Said("Hello", 0, 1));
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => new SpeechCaptionGenerator(client).GenerateWebVttAsync(new MemoryStream([1]), "video/mp4", s_request, stop.Token).AsTask());
    }

    private static Task<string> GenerateAsync(ISpeechToTextClient? client, CaptionGenerationRequest request)
    {
        return new SpeechCaptionGenerator(client).GenerateWebVttAsync(new MemoryStream([1]), "video/mp4", request, CancellationToken.None).AsTask();
    }

    private static SpeechToTextResponseUpdate Said(string text, double from, double to)
    {
        return new SpeechToTextResponseUpdate(text)
        {
            Kind = SpeechToTextResponseUpdateKind.TextUpdated,
            StartTime = TimeSpan.FromSeconds(from),
            EndTime = TimeSpan.FromSeconds(to),
        };
    }

    private sealed class Speech(params SpeechToTextResponseUpdate[] updates) : ISpeechToTextClient
    {
        public Exception? Failure { get; init; }

        public SpeechToTextOptions? Options { get; private set; }

        public Task<SpeechToTextResponse> GetTextAsync(Stream audioSpeechStream, SpeechToTextOptions? options = null, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public async IAsyncEnumerable<SpeechToTextResponseUpdate> GetStreamingTextAsync(
            Stream audioSpeechStream, SpeechToTextOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Options = options;
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is not null)
            {
                throw Failure;
            }

            foreach (SpeechToTextResponseUpdate update in updates)
            {
                yield return update;
            }
        }

        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            return null;
        }

        public void Dispose()
        {
        }
    }
}
