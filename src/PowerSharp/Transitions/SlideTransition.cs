// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Animation;

namespace PowerSharp.Transitions;

/// <summary>
/// The transition of a slide, a layout or a master (<c>p:transition</c>, spec 20 section 3.7, FR-ANI-300): the effect with which the slide appears, its speed or duration, when the show goes on, and a sound.
/// </summary>
/// <remarks>
/// The properties are declared values: <see langword="null"/> means that the file does not give the value. <see cref="GetEffective"/> gives the values that apply. A transition of the kind <see cref="TransitionKind.None"/>
/// without any declared value is not written, so <c>Set(TransitionKind.None)</c> and clearing the other properties removes it from the file.
/// </remarks>
public sealed class SlideTransition : ModelNode
{
    /// <summary>The longest <see cref="Duration"/>: 59.99 seconds.</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromMilliseconds(59_990);

    /// <summary>The longest <see cref="AdvanceAfter"/>: 86,399.99 seconds.</summary>
    public static readonly TimeSpan MaxAdvanceAfter = TimeSpan.FromMilliseconds(86_399_990);

    // One immutable value, so that a transaction can take a change back and the writer can tell whether anything differs from the file.
    private TransitionState _state = TransitionState.Empty;

    internal SlideTransition()
    {
    }

    /// <summary>Gets the kind of the transition. <see cref="Set"/> changes it together with its options.</summary>
    public TransitionKind Kind => _state.Kind;

    /// <summary>Gets the options, of the record that belongs to <see cref="Kind"/>.</summary>
    public TransitionOptions Options => _state.Options;

    /// <summary>Gets or sets the speed (<c>spd</c>), or <see langword="null"/> when it is not declared, which means fast.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TransitionSpeed"/>.</exception>
    public TransitionSpeed? Speed
    {
        get => _state.Speed;
        set
        {
            if (value is { } speed)
            {
                ModelProperty.ThrowIfUndefined(speed, nameof(value));
            }

            SetState(_state with { Speed = value });
        }
    }

    /// <summary>
    /// Gets or sets the duration (<c>p14:dur</c>), from 0 to <see cref="MaxDuration"/>, or <see langword="null"/> to take it from <see cref="Speed"/>. It is rounded to a millisecond and goes before the speed (FR-ANI-304).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is out of range.</exception>
    public TimeSpan? Duration
    {
        get => _state.Duration;
        set => SetState(_state with { Duration = Checked(value, MaxDuration) });
    }

    /// <summary>Gets or sets whether a click goes on to the next slide (<c>advClick</c>), or <see langword="null"/> when it is not declared, which means that it does.</summary>
    public bool? AdvanceOnClick
    {
        get => _state.AdvanceOnClick;
        set => SetState(_state with { AdvanceOnClick = value });
    }

    /// <summary>
    /// Gets or sets the time after which the show goes on by itself (<c>advTm</c>), from 0 to <see cref="MaxAdvanceAfter"/>, or <see langword="null"/> when it does not. With <see cref="AdvanceOnClick"/> as well, the first of
    /// both counts (FR-ANI-306).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is out of range.</exception>
    public TimeSpan? AdvanceAfter
    {
        get => _state.AdvanceAfter;
        set => SetState(_state with { AdvanceAfter = Checked(value, MaxAdvanceAfter) });
    }

    /// <summary>Gets or sets what the transition does with sound, or <see langword="null"/> for nothing.</summary>
    /// <exception cref="ArgumentException">The audio of a <see cref="StartTransitionSound"/> is not in the media of the presentation.</exception>
    public TransitionSound? Sound
    {
        get => _state.Sound;
        set
        {
            if (value is StartTransitionSound start)
            {
                ArgumentNullException.ThrowIfNull(start.Name, nameof(value));
                if (Presentation is { } presentation && !presentation.Blobs.Contains(start.Audio))
                {
                    throw new ArgumentException("The audio is not in the presentation. Add it with Presentation.Media.Add and use the Data of the asset.", nameof(value));
                }
            }

            SetState(_state with { Sound = value });
        }
    }

    /// <summary>Gets the values as one immutable record.</summary>
    internal TransitionState State => _state;

    /// <summary>Gets what the transition was read from, or <see langword="null"/> for one that was made in memory.</summary>
    internal LoadedTransition? Loaded { get; set; }

    /// <summary>Changes the kind and the options together, as one change.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="options">The options, of the record that belongs to the kind, or <see langword="null"/> for the defaults of the kind.</param>
    /// <exception cref="ArgumentException"><paramref name="options"/> belongs to another kind, or <paramref name="kind"/> is <see cref="TransitionKind.Unknown"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="TransitionKind"/>.</exception>
    public void Set(TransitionKind kind, TransitionOptions? options = null)
    {
        ModelProperty.ThrowIfUndefined(kind, nameof(kind));
        if (kind == TransitionKind.Unknown)
        {
            throw new ArgumentException("An unknown transition can be kept from a file but not set.", nameof(kind));
        }

        options ??= TransitionFamilies.DefaultOf(kind);
        TransitionFamilies.Check(kind, options);
        SetState(_state with { Kind = kind, Options = options });
    }

    /// <summary>Makes the transition look on a mirrored slide as it did before (<see cref="TransitionOptions.Mirror(Animation.MirrorAxis)"/>). Mirroring it twice gives back what was there.</summary>
    /// <param name="axis">The axis.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="axis"/> is not a member of the enumeration.</exception>
    public void Mirror(Animation.MirrorAxis axis)
    {
        SetState(_state with { Options = Options.Mirror(axis) });
    }

    /// <summary>Gets the values that apply: the defaults for what is not declared, and the duration of the speed when no duration is declared (FR-ANI-305, FR-ANI-308).</summary>
    /// <returns>The values. Their <see cref="EffectiveTransition.Source"/> is <see cref="SourceLevel.Declared"/>, because this transition declares them.</returns>
    public EffectiveTransition GetEffective()
    {
        return EffectiveTransition.Of(this, SourceLevel.Declared);
    }

    /// <summary>Stores what a reader found.</summary>
    /// <param name="state">The values.</param>
    internal void SetState(TransitionState state)
    {
        _ = ModelProperty.Set(this, ref _state, state);
    }

    /// <summary>Takes every value of another transition, with what the file holds of it that the model does not (FR-ANI-309).</summary>
    /// <param name="source">The transition.</param>
    internal void CopyFrom(SlideTransition source)
    {
        TransitionSound? sound = source.Sound;
        if (sound is StartTransitionSound start && Presentation is { } target && source.Presentation is { } origin && !ReferenceEquals(target, origin) && !target.Blobs.Contains(start.Audio))
        {
            using System.IO.Stream audio = origin.Blobs.Get(start.Audio).OpenRead();
            _ = target.Media.Add(audio, "audio/wav");
        }

        SetState(source.State with { Sound = sound is KeptTransitionSound ? null : sound, Kept = source.State.Kept?.ForAnotherPage() });
    }

    private static TimeSpan? Checked(TimeSpan? value, TimeSpan maximum)
    {
        if (value is not { } time)
        {
            return null;
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(time, TimeSpan.Zero, nameof(value));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(time, maximum, nameof(value));
        return new TimeSpan((time.Ticks + (TimeSpan.TicksPerMillisecond / 2)) / TimeSpan.TicksPerMillisecond * TimeSpan.TicksPerMillisecond);
    }
}

/// <summary>The values of a <see cref="SlideTransition"/>.</summary>
internal sealed record TransitionState
{
    public static TransitionState Empty { get; } = new();

    public TransitionKind Kind { get; init; }

    public TransitionOptions Options { get; init; } = TransitionFamilies.None;

    public TransitionSpeed? Speed { get; init; }

    public TimeSpan? Duration { get; init; }

    public bool? AdvanceOnClick { get; init; }

    public TimeSpan? AdvanceAfter { get; init; }

    public TransitionSound? Sound { get; init; }

    /// <summary>Gets the element that the values were read from, which holds what the model does not, or <see langword="null"/>.</summary>
    public KeptTransition? Kept { get; init; }
}
