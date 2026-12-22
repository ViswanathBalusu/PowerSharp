// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;

namespace PowerSharp;

/// <content>The services of media (spec 15 section 4.4).</content>
public sealed partial class Presentation
{
    /// <summary>
    /// Gets or sets what reads and writes the playback of media in the timing of the slides, or <see langword="null"/>: <see cref="MediaFrame.Playback"/> is then the default and cannot be set
    /// (FR-MED-041). It is not saved.
    /// </summary>
    public IMediaTimingService? MediaTimingService { get; set; }
}
