// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Transitions;

/// <summary>
/// The options of a transition kind (spec 20 section 3.7, FR-ANI-301). Each kind takes one record; <see cref="SlideTransition.Set"/> rejects another one. The families are fixed by the schemas, so only this library derives
/// from this type.
/// </summary>
[ModelHierarchy]
public abstract partial record TransitionOptions
{
    private protected TransitionOptions()
    {
    }
}

/// <summary>The options of a kind that has none.</summary>
public sealed record NoTransitionOptions : TransitionOptions;

/// <summary>Horizontal or vertical: Blinds, Checker, Comb, RandomBar, Doors and Window.</summary>
/// <param name="Orientation">The orientation.</param>
public sealed record OrientationOptions(TransitionOrientation Orientation) : TransitionOptions;

/// <summary>One of eight directions: Cover and Pull.</summary>
/// <param name="Direction">The direction.</param>
public sealed record EightDirectionOptions(EightDirection Direction) : TransitionOptions;

/// <summary>One of four sides: Push, Wipe, Vortex, Pan, Cube, Box, Rotate and Orbit.</summary>
/// <param name="Direction">The direction.</param>
public sealed record SideDirectionOptions(SideDirection Direction) : TransitionOptions;

/// <summary>One of four corners: Strips.</summary>
/// <param name="Direction">The direction.</param>
public sealed record CornerDirectionOptions(CornerDirection Direction) : TransitionOptions;

/// <summary>Left or right: Switch, Flip, Ferris, Gallery and Conveyor.</summary>
/// <param name="Direction">The direction.</param>
public sealed record LeftRightOptions(LeftRightDirection Direction) : TransitionOptions;

/// <summary>In or out: Zoom and Warp.</summary>
/// <param name="Direction">The direction.</param>
public sealed record InOutOptions(InOutDirection Direction) : TransitionOptions;

/// <summary>The options of Split.</summary>
/// <param name="Orientation">The orientation of the split.</param>
/// <param name="Direction">Whether the halves close or open.</param>
public sealed record SplitOptions(TransitionOrientation Orientation, InOutDirection Direction) : TransitionOptions;

/// <summary>Whether the transition goes through a black screen: Cut and Fade.</summary>
/// <param name="ThroughBlack">Whether it does.</param>
public sealed record ThroughBlackOptions(bool ThroughBlack) : TransitionOptions;

/// <summary>The options of Wheel and WheelReverse. PowerPoint offers 1, 2, 3, 4 and 8 spokes (FR-ANI-303).</summary>
public sealed record WheelOptions : TransitionOptions
{
    /// <summary>The most spokes of a wheel.</summary>
    public const int MaxSpokes = 32;

    private readonly int _spokes;

    /// <summary>Initializes the options.</summary>
    /// <param name="spokes">The number of spokes, from 1 to <see cref="MaxSpokes"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="spokes"/> is out of range.</exception>
    public WheelOptions(int spokes)
    {
        Spokes = spokes;
    }

    /// <summary>Gets the number of spokes, from 1 to <see cref="MaxSpokes"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is out of range.</exception>
    public int Spokes
    {
        get => _spokes;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(Spokes));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaxSpokes, nameof(Spokes));
            _spokes = value;
        }
    }
}

/// <summary>The options of Reveal.</summary>
/// <param name="Direction">The direction.</param>
/// <param name="ThroughBlack">Whether the transition goes through a black screen.</param>
public sealed record RevealOptions(LeftRightDirection Direction, bool ThroughBlack) : TransitionOptions;

/// <summary>The options of Ripple.</summary>
/// <param name="Origin">Where the ripple starts.</param>
public sealed record RippleOptions(RippleOrigin Origin) : TransitionOptions;

/// <summary>The options of Glitter.</summary>
/// <param name="Direction">The direction.</param>
/// <param name="Pattern">The shape of the pieces.</param>
public sealed record GlitterOptions(SideDirection Direction, GlitterPattern Pattern) : TransitionOptions;

/// <summary>The options of Shred.</summary>
/// <param name="Direction">Whether the pieces come together or fly apart.</param>
/// <param name="Pattern">The shape of the pieces.</param>
public sealed record ShredOptions(InOutDirection Direction, ShredPattern Pattern) : TransitionOptions;

/// <summary>The options of Flythrough.</summary>
/// <param name="Direction">The direction.</param>
/// <param name="Bounce">Whether the slide bounces at the end.</param>
public sealed record FlyThroughOptions(InOutDirection Direction, bool Bounce) : TransitionOptions;

/// <summary>The options of the presets of PowerPoint 2013 (<c>p15:prstTrans</c>), from FallOver to Origami.</summary>
/// <param name="InvertX">Whether the transition is mirrored from left to right.</param>
/// <param name="InvertY">Whether the transition is mirrored from top to bottom.</param>
public sealed record PresetTransitionOptions(bool InvertX, bool InvertY) : TransitionOptions;

/// <summary>The options of Morph.</summary>
/// <param name="Granularity">What moves.</param>
public sealed record MorphOptions(MorphGranularity Granularity) : TransitionOptions;

/// <summary>What is known of a transition of the kind <see cref="TransitionKind.Unknown"/>.</summary>
/// <param name="ElementName">The local name of its element.</param>
/// <param name="NamespaceUri">The namespace of its element.</param>
public sealed record UnknownTransitionOptions(string ElementName, string NamespaceUri) : TransitionOptions;
