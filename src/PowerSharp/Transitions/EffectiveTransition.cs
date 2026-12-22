// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Transitions;

/// <summary>The transition values that apply to a page (FR-ANI-305, FR-ANI-308). It is a snapshot: later changes of the presentation do not show in it.</summary>
public sealed record EffectiveTransition
{
    private EffectiveTransition(SlideTransition? transition, SourceLevel source)
    {
        Kind = transition?.Kind ?? TransitionKind.None;
        Options = transition?.Options ?? TransitionFamilies.None;
        Speed = transition?.Speed ?? TransitionSpeed.Fast;
        Duration = Kind == TransitionKind.None ? TimeSpan.Zero : transition!.Duration ?? DurationOf(Speed);
        AdvanceOnClick = transition?.AdvanceOnClick ?? true;
        AdvanceAfter = transition?.AdvanceAfter;
        Sound = transition?.Sound;
        Source = source;
    }

    /// <summary>Gets the kind.</summary>
    public TransitionKind Kind { get; }

    /// <summary>Gets the options, of the record that belongs to <see cref="Kind"/>.</summary>
    public TransitionOptions Options { get; }

    /// <summary>Gets the speed; fast when none is declared.</summary>
    public TransitionSpeed Speed { get; }

    /// <summary>Gets how long the effect takes: the declared duration, or else 1 second for slow, 0.75 for medium and 0.5 for fast. It is zero for <see cref="TransitionKind.None"/>.</summary>
    public TimeSpan Duration { get; }

    /// <summary>Gets whether a click goes on to the next slide.</summary>
    public bool AdvanceOnClick { get; }

    /// <summary>Gets the time after which the show goes on by itself, or <see langword="null"/> when it does not.</summary>
    public TimeSpan? AdvanceAfter { get; }

    /// <summary>Gets what the transition does with sound, or <see langword="null"/>.</summary>
    public TransitionSound? Sound { get; }

    /// <summary>
    /// Gets where the values come from: <see cref="SourceLevel.Declared"/> for the page itself, <see cref="SourceLevel.Layout"/>, <see cref="SourceLevel.Master"/>, or <see cref="SourceLevel.BuiltInDefault"/> when no page declares a
    /// transition.
    /// </summary>
    public SourceLevel Source { get; }

    /// <summary>Gets the duration that PowerPoint gives a speed, the same for every kind.</summary>
    /// <param name="speed">The speed.</param>
    /// <returns>The duration.</returns>
    internal static TimeSpan DurationOf(TransitionSpeed speed)
    {
        return speed switch
        {
            TransitionSpeed.Slow => TimeSpan.FromMilliseconds(1000),
            TransitionSpeed.Medium => TimeSpan.FromMilliseconds(750),
            _ => TimeSpan.FromMilliseconds(500),
        };
    }

    internal static EffectiveTransition Of(SlideTransition? transition, SourceLevel source)
    {
        return new EffectiveTransition(transition, transition is null ? SourceLevel.BuiltInDefault : source);
    }

    // The first of the page, its layout and its master that declares a transition, as PowerPoint does it.
    internal static EffectiveTransition Resolve(SlideTransition? own, SlideTransition? layout, SlideTransition? master)
    {
        return own is not null ? Of(own, SourceLevel.Declared) : layout is not null ? Of(layout, SourceLevel.Layout) : Of(master, SourceLevel.Master);
    }
}
