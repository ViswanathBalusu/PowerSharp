// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Media;

namespace PowerSharp.Diffing;

/// <summary>Compares the content (by blob hash or link) and the playback of two matched audio or video frames.</summary>
internal sealed class MediaDetector : IChangeDetector<MediaFrame>
{
    public void Detect(MediaFrame before, MediaFrame after, DiffOptions options, ICollection<DiffChange> changes)
    {
        if ((options.Scopes & DiffScopes.Media) == 0)
        {
            return;
        }

        var sink = new ChangeSink(changes, DiffElementKind.Media, ElementRef.Of(before), ElementRef.Of(after));
        sink.Text("content", ContentOf(before.Source), ContentOf(after.Source));
        MediaPlayback was = before.Playback;
        MediaPlayback now = after.Playback;
        sink.Text("playback.start", was.Start.ToString(), now.Start.ToString());
        sink.Text("playback.volume", was.Volume.ToString(), now.Volume.ToString());
        sink.Flag("playback.loop", was.Loop, now.Loop);
        sink.Flag("playback.rewind", was.Rewind, now.Rewind);
        sink.Flag("playback.fullScreen", was.FullScreen, now.FullScreen);
        sink.Flag("playback.hideWhenNotPlaying", was.HideWhenNotPlaying, now.HideWhenNotPlaying);
        sink.Number("playback.playAcrossSlides", was.PlayAcrossSlides, now.PlayAcrossSlides);
        sink.Add(!Equals(before.Trim, after.Trim), "trim", before.Trim.ToString(), after.Trim.ToString());
        sink.Add(!Equals(before.Fade, after.Fade), "fade", before.Fade.ToString(), after.Fade.ToString());
    }

    private static string ContentOf(MediaSource source)
    {
        return source switch
        {
            EmbeddedMedia media => media.Asset.Data.ToString(),
            EmbeddedWave wave => wave.Asset.Data.ToString(),
            LinkedMedia link => link.Target.OriginalString,
            CdAudio disc => disc.Range.ToString()!,
            MissingMedia missing => "missing " + missing.Target,
            _ => source.GetType().Name,
        };
    }
}
