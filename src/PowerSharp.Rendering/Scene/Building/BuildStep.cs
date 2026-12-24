// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Rendering.Scene;

/// <summary>One of the pages that show a slide after each of its clicks (FR-ANI-589, FR-PDF-406).</summary>
/// <param name="Timeline">The animations of the slide.</param>
/// <param name="Index">The number of clicks.</param>
internal sealed record BuildStep(SlideTimeline Timeline, int Index)
{
    /// <summary>Gets a value indicating whether the slide looks as it does before the first click.</summary>
    internal bool IsFirst => Index == 0;

    /// <summary>Gets a value indicating whether no click is left.</summary>
    internal bool IsLast => Index == Timeline.ClickCount;

    /// <summary>Gets what the slide looks like when everything that the click started has settled.</summary>
    internal SlideAnimationState GetState()
    {
        return Timeline.GetStepStates()[Index];
    }
}
