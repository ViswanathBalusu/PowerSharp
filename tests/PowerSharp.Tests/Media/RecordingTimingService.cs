// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;

namespace PowerSharp.Tests.Media;

/// <summary>A timing service that remembers the playback of each frame and the calls.</summary>
internal sealed class RecordingTimingService : IMediaTimingService
{
    private readonly Dictionary<MediaFrame, MediaPlayback> _playback = new(ReferenceEqualityComparer.Instance);

    public List<string> Calls { get; } = [];

    public MediaPlayback GetPlayback(MediaFrame frame)
    {
        Calls.Add("get " + frame.Name);
        return _playback.GetValueOrDefault(frame, MediaPlayback.Default);
    }

    public void SetPlayback(MediaFrame frame, MediaPlayback playback)
    {
        Calls.Add("set " + frame.Name + " " + playback);
        _playback[frame] = playback;
    }

    public bool IsNarration(MediaFrame frame)
    {
        Calls.Add("narration " + frame.Name);
        return false;
    }

    public static AudioFrame NewSound(Presentation presentation)
    {
        Slide slide = presentation.Slides.Count > 0 ? presentation.Slides[0] : presentation.Slides.Add(presentation.Layouts[^1]);
        return slide.Shapes.Shapes.AddAudio(new LinkedMedia(new Uri("https://example.com/a.mp3")), new(default, default, new(100), new(100)));
    }
}
