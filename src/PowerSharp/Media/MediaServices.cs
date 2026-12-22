// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;

namespace PowerSharp;

/// <content>The services of media (spec 15 section 4.4).</content>
public sealed partial class Presentation
{
    /// <summary>
    /// Gets or sets what reads and writes the playback of media in the timing of the slides. A presentation has the service of the library; with <see langword="null"/>,
    /// <see cref="MediaFrame.Playback"/> is the default and cannot be set (FR-MED-041). It is not saved.
    /// </summary>
    public IMediaTimingService? MediaTimingService { get; set; } = PowerSharp.Animation.MediaPlaybackTiming.Instance;

    /// <summary>
    /// Gets or sets what writes captions for the operation <c>generateCaptions</c>, or <see langword="null"/>: the operation then fails with PSA1512. The library has no generator of its own. It is not
    /// saved.
    /// </summary>
    public ICaptionGenerator? CaptionGenerator { get; set; }
}
