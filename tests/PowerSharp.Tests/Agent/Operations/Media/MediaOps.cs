// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.Operations.Media;

/// <summary>The deck and the doubles that the tests of the media operations share.</summary>
internal static class MediaOps
{
    public const string Mp4 = "data:video/mp4;base64,AQID";
    public const string Vtt = "WEBVTT\n\n00:00.000 --> 00:01.000\nHello\n";

    public static OperationTestKit Kit { get; } = new(new OperationEngine(OperationRegistry.Core));

    public static string PictureUri => "data:image/png;base64," + Convert.ToBase64String(ObjectDecks.Png);

    /// <summary>One slide with a sound of one second and a video.</summary>
    public static Presentation Deck()
    {
        Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(2), Length.FromInches(1));
        presentation.Slides[0].Shapes.Shapes.AddAudio(Wave(), bounds, "audio/wav").Name = "Sound";
        presentation.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 1, 2, 3 }, bounds, "video/mp4").Name = "Film";
        _ = presentation.Slides[0].Comments;

        // Filled on first use; an operation that reads them must not count as a change.
        _ = Film(presentation).Captions;
        foreach (MediaAsset asset in presentation.Media)
        {
            _ = asset.Probe;
        }

        foreach (PowerSharp.Pictures.PresentationImage image in presentation.Images)
        {
            _ = image.Info;
            _ = image.NaturalSize;
        }

        return presentation;
    }

    public static AudioFrame Sound(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<AudioFrame>().Single();
    }

    public static VideoFrame Film(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<VideoFrame>().First();
    }

    public static string Ref(Shape shape)
    {
        return ElementRef.Of(shape).ToString();
    }

    public static string SlideRef(Presentation presentation)
    {
        return ElementRef.Of(presentation.Slides[0]).ToString();
    }

    public static string TextUri(string text)
    {
        return "data:text/vtt;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text));
    }

    /// <summary>Applies an operation that fails with one error, which it returns.</summary>
    public static OpError Error(Presentation presentation, DeckOperation operation, ApplyOptions? options = null)
    {
        long version = presentation.Version;
        ApplyResult result = presentation.Apply([operation], options ?? ApplyOptions.Default);
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual(1, result.Errors.Count, string.Join("; ", result.Errors));
        Assert.AreEqual(version, presentation.Version);
        return result.Errors[0];
    }

    // One second of silence: 8000 samples a second, one channel, 8 bits.
    public static byte[] Wave()
    {
        byte[] data = new byte[44 + 8000];
        "RIFF"u8.CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), data.Length - 8);
        "WAVEfmt "u8.CopyTo(data.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(24), 8000);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(28), 8000);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(32), 1);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(34), 8);
        "data"u8.CopyTo(data.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(40), 8000);
        data.AsSpan(44).Fill(128);
        return data;
    }

    internal sealed class Files(Dictionary<string, byte[]> files) : IResourceResolver
    {
        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult<ResourceResolution>(files.TryGetValue(request.Target, out byte[]? content)
                ? new ResourceResolution.Provided(ResourceContent.FromBytes(content, null))
                : new ResourceResolution.NotFound());
        }
    }

    internal sealed class Timing : IMediaTimingService
    {
        private readonly Dictionary<MediaFrame, MediaPlayback> _playback = [];

        public MediaPlayback GetPlayback(MediaFrame frame)
        {
            return _playback.GetValueOrDefault(frame, MediaPlayback.Default);
        }

        public void SetPlayback(MediaFrame frame, MediaPlayback playback)
        {
            _playback[frame] = playback;
        }

        public bool IsNarration(MediaFrame frame)
        {
            return false;
        }
    }
}
