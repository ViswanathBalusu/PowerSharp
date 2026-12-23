// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Rendering.Vision;

/// <content>The moment of an animated slide that is shown (FR-ANI-953).</content>
public sealed partial record VisionRenderOptions
{
    /// <summary>
    /// Gets the moment of the animations to show: how many clicks there were, and the time since the last one. <see langword="null"/>, the default, shows the slide as it is declared, or in the state of <see cref="RenderOptions.AnimationState"/>, which a
    /// position replaces. With marks, the <see cref="MarkMap"/> names the effects that run on a marked element (RR-ANI-014).
    /// </summary>
    public TimelinePosition? AnimationPosition { get; init; }
}
