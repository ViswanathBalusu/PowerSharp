// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Transitions;

namespace PowerSharp;

/// <content>Applying one transition to every slide (FR-ANI-309).</content>
public sealed partial class Presentation
{
    /// <summary>Gives every slide the kind, options, speed, duration, advance settings and sound of a transition, in place of the transition it has.</summary>
    /// <param name="source">The transition, of a page of this presentation or of another one.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public void ApplyTransitionToAll(SlideTransition source)
    {
        ArgumentNullException.ThrowIfNull(source);
        foreach (Slide slide in Slides)
        {
            if (!ReferenceEquals(slide.Transition, source))
            {
                slide.GetOrCreateTransition().CopyFrom(source);
            }
        }
    }
}

/// <content>The effective transition of a slide (FR-ANI-308).</content>
public sealed partial class Slide
{
    /// <summary>Gets the transition that applies to the slide: its own, or else that of its layout, or else that of its master, as PowerPoint does it.</summary>
    /// <returns>The values and the page they come from.</returns>
    public EffectiveTransition GetEffectiveTransition()
    {
        return EffectiveTransition.Resolve(Transition, Layout?.Transition, Layout?.Master?.Transition);
    }
}
