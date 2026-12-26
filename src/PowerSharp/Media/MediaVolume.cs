// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Media;

/// <summary>The volumes that PowerPoint names (FR-MED-043).</summary>
/// <remarks>Maps to <c>p:cMediaNode@vol</c> and <c>p:cMediaNode@mute</c> (ECMA-376 Part 1, PresentationML).</remarks>
public enum MediaVolumePreset
{
    /// <summary>No sound.</summary>
    /// <remarks>Maps to <c>p:cMediaNode@mute</c> (ECMA-376 Part 1, PresentationML).</remarks>
    Mute = 0,

    /// <summary>25%.</summary>
    /// <remarks>Maps to <c>p:cMediaNode@vol</c> (ECMA-376 Part 1, PresentationML).</remarks>
    Low = 1,

    /// <summary>50%.</summary>
    /// <remarks>Maps to <c>p:cMediaNode@vol</c> (ECMA-376 Part 1, PresentationML).</remarks>
    Medium = 2,

    /// <summary>100%.</summary>
    /// <remarks>Maps to <c>p:cMediaNode@vol</c> (ECMA-376 Part 1, PresentationML).</remarks>
    Loud = 3,
}

/// <summary>The volume of media in a slide show (<c>p:cMediaNode/@vol</c> and <c>@mute</c>, FR-MED-043).</summary>
/// <param name="Level">The level, from 0 to 1. It is kept while the media is muted.</param>
/// <param name="Muted">Whether the media is silent.</param>
public readonly record struct MediaVolume(Ratio Level, bool Muted)
{
    private const int LowUnits = 25_000;
    private const int MediumUnits = 50_000;

    /// <summary>Gets silence.</summary>
    /// <remarks>Maps to <c>p:cMediaNode@mute</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public static MediaVolume Mute => new(Ratio.Zero, true);

    /// <summary>Gets 25%.</summary>
    /// <remarks>Maps to <c>p:cMediaNode@vol</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public static MediaVolume Low => new(new Ratio(LowUnits), false);

    /// <summary>Gets 50%.</summary>
    /// <remarks>Maps to <c>p:cMediaNode@vol</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public static MediaVolume Medium => new(new Ratio(MediumUnits), false);

    /// <summary>Gets 100%.</summary>
    /// <remarks>Maps to <c>p:cMediaNode@vol</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public static MediaVolume Loud => new(Ratio.One, false);

    /// <summary>Gets the preset that is nearest to the volume, for display only: nothing rounds the level to it. A level in the middle of two presets counts as the louder one.</summary>
    /// <remarks>Maps to <c>p:cMediaNode@vol</c> and <c>p:cMediaNode@mute</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public MediaVolumePreset NearestPreset => Muted || Level.Units < LowUnits / 2 ? MediaVolumePreset.Mute
        : Level.Units < (LowUnits + MediumUnits) / 2 ? MediaVolumePreset.Low
        : Level.Units < (MediumUnits + Ratio.UnitsPerWhole) / 2 ? MediaVolumePreset.Medium
        : MediaVolumePreset.Loud;
}
