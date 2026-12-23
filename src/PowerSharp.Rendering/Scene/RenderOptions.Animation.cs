// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Rendering;

/// <content>The moment of an animated slide that is drawn (spec 20 section 6.12).</content>
public sealed partial record RenderOptions
{
    /// <summary>Gets the state of the animations at a moment, as <see cref="SlideTimeline"/> evaluates it, or <see langword="null"/> to draw slides as they are declared (RR-ANI-001).</summary>
    /// <remarks>
    /// A state belongs to one slide and finds its shapes by their IDs, so a session with a state is for that slide only. It changes the shapes of the slide itself; what a slide has from its layout and master, and slides that are shown on notes pages
    /// and handouts, look as declared. Rendering does not change the presentation.
    /// </remarks>
    public SlideAnimationState? AnimationState { get; init; }
}
