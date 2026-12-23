// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Media;

/// <summary>
/// The ten limits of media and objects (spec 15 section 8, FR-MED-300), each with what happens above it. The readers, probes and operations
/// take their defaults from here.
/// </summary>
internal static class MediaLimits
{
    /// <summary><c>MaxMediaProbeBytes</c>: probing stops with partial results.</summary>
    internal const int MaxMediaProbeBytes = 4 * 1024 * 1024;

    /// <summary><c>MaxCaptionBytes</c>: operations reject with <c>PSA1504</c>; files are preserved.</summary>
    internal const int MaxCaptionBytes = 10 * 1024 * 1024;

    /// <summary><c>MaxCaptionCues</c>: as above.</summary>
    internal const int MaxCaptionCues = 100_000;

    /// <summary><c>MaxInkTraces</c> per part: the ink is preserved and drawn from its fallback (<c>PS1509</c>).</summary>
    internal const int MaxInkTraces = 100_000;

    /// <summary><c>MaxInkPointsPerTrace</c>: as above.</summary>
    internal const int MaxInkPointsPerTrace = 1_000_000;

    /// <summary><c>MaxInkPoints</c> per part: as above.</summary>
    internal const int MaxInkPoints = 10_000_000;

    /// <summary><c>MaxGlbJsonBytes</c>: the model is preserved and its information is empty (<c>PS1510</c>).</summary>
    internal const int MaxGlbJsonBytes = 64 * 1024 * 1024;

    /// <summary><c>MaxGlbObjects</c> per array: as above.</summary>
    internal const int MaxGlbObjects = 100_000;

    /// <summary><c>MaxActiveXProperties</c>: the control is preserved and its properties are read-only.</summary>
    internal const int MaxActiveXProperties = 10_000;

    /// <summary><c>MaxSummaryZoomItems</c>: operations reject; files are preserved.</summary>
    internal const int MaxSummaryZoomItems = 1000;
}
