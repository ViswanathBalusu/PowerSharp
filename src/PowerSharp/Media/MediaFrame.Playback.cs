// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Media;

/// <content>The playback, which is in the timing of the slide (T15.03.02, T15.03.03, SR-MED-014).</content>
public abstract partial class MediaFrame
{
    /// <summary>
    /// Gets or sets how the media plays in a slide show, through <see cref="PowerSharp.Presentation.MediaTimingService"/>. Without the service it is <see cref="MediaPlayback.Default"/> whatever the
    /// timing of the slide says, which is kept as it is (FR-MED-040, FR-MED-041).
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is not valid, or a sound is to fill the screen.</exception>
    /// <exception cref="InvalidOperationException">The presentation has no timing service, or the frame is in no presentation.</exception>
    /// <remarks>Maps to <c>p:cMediaNode</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public MediaPlayback Playback
    {
        get => Presentation?.MediaTimingService is { } service ? service.GetPlayback(this) : MediaPlayback.Default;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Check(MediaKind, nameof(value));
            IMediaTimingService service = Presentation?.MediaTimingService
                ?? throw new InvalidOperationException("The playback of media is in the timing of the slide, which needs an IMediaTimingService. Set Presentation.MediaTimingService first.");
            service.SetPlayback(this, value);
        }
    }
}
