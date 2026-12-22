// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Web.Html;
using PowerSharp.Media;

namespace PowerSharp.Export.Web.Media;

/// <summary>Writes the captions of a video as WebVTT files with their languages and labels (T30.07.03, FR-WEB-093).</summary>
internal sealed class CaptionTrackWriter
{
    private readonly HtmlExportSession _session;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    public CaptionTrackWriter(HtmlExportSession session)
    {
        _session = session;
    }

    /// <summary>Writes the <c>track</c> elements into a <c>video</c> element.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="video">The video.</param>
    /// <param name="reference">Its ref.</param>
    /// <param name="ct">Cancels the writing of files.</param>
    public void Write(HtmlWriter writer, VideoFrame video, string reference, CancellationToken ct)
    {
        foreach ((CaptionTrack track, string url) in GetTracks(video, reference, ct))
        {
            _ = writer.StartElement("track").Attribute("kind", "captions").Attribute("label", HtmlExportSession.OneLine(track.Label));
            ResourcePolicyEvaluator.WriteUrl(writer, "src", url);
            if (!string.IsNullOrEmpty(track.Language))
            {
                _ = writer.Attribute("srclang", track.Language);
            }

            _ = writer.EndElement();
        }
    }

    /// <summary>Gets the tracks of a video that are written, each with the address of its file.</summary>
    public IEnumerable<(CaptionTrack Track, string Url)> GetTracks(VideoFrame video, string reference, CancellationToken ct)
    {
        if (!_session.Options.Media.Captions)
        {
            yield break;
        }

        _ = ElementRef.TryParse(reference, out ElementRef? source);
        foreach (CaptionTrack track in video.Captions)
        {
            if (GetFile(track) is not { } file)
            {
                continue;
            }

            WebResource resource = _session.Registry.Register(WebResourceKind.CaptionTrack, "text/vtt", file, track.Label, source);
            if (_session.Policy.Resolve(resource, _session.Options.Media.Files == HtmlResourceMode.Embed, HtmlExportSession.PagePath, CspDirective.Media, ct) is not { } url)
            {
                continue;
            }

            yield return (track, url);
        }
    }

    /// <summary>Gets the file of a track: the stored one, or one made from its cues when that has errors.</summary>
    /// <returns>The file, or <see langword="null"/> when the track has no cue.</returns>
    public static byte[]? GetFile(CaptionTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        WebVttDocument document = track.Parse();
        if (document.Cues.Count == 0)
        {
            return null;
        }

        if (document.IsValid)
        {
            using Stream stored = track.OpenRead();
            using var copy = new MemoryStream();
            stored.CopyTo(copy);
            return copy.ToArray();
        }

        var text = new StringBuilder("WEBVTT\n");
        foreach (WebVttCue cue in document.Cues)
        {
            _ = text.Append('\n').Append(Time(cue.Start)).Append(" --> ").Append(Time(cue.End)).Append('\n').Append(cue.Text.ReplaceLineEndings("\n").Trim('\n')).Append('\n');
        }

        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private static string Time(TimeSpan time)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds:000}");
    }
}
