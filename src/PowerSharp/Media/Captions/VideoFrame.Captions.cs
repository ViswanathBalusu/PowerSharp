// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Media;

/// <content>Captions (FR-MED-060).</content>
public sealed partial class VideoFrame
{
    private CaptionTrackCollection? _captions;

    /// <summary>Gets the caption tracks. They are not yet written to or read from files (T15.04.03).</summary>
    public CaptionTrackCollection Captions => _captions ??= new CaptionTrackCollection(this);

    /// <summary>Gets the caption tracks without creating the collection.</summary>
    internal CaptionTrackCollection? CaptionsOrNull => _captions;

    private void CopyCaptionsTo(VideoFrame copy)
    {
        if (_captions is null)
        {
            return;
        }

        foreach (CaptionTrack track in _captions)
        {
            _ = copy.Captions.AddContent(track.Label, track.Language, track.Content.ToArray(), track.Id);
        }
    }
}
