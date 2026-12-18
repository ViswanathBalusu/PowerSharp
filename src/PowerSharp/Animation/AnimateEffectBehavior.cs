// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>
/// Whether an effect behavior reveals or hides its target (<c>p:animEffect@transition</c>, <c>ST_TLAnimateEffectTransition</c>, spec 20
/// section 3.5, FR-ANI-066, SR-ANI-066, FR-ANI-419).
/// </summary>
public enum FilterTransition
{
    /// <summary>The effect reveals the target; its progress runs from 0 to 1 (<c>in</c>).</summary>
    In,

    /// <summary>The effect hides the target; its progress is 1 minus the time progress (<c>out</c>).</summary>
    Out,

    /// <summary>The effect neither reveals nor hides the target (<c>none</c>).</summary>
    None,

    /// <summary>A token that the schema does not define; <see cref="AnimateEffectBehavior.TransitionToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>The token table of the enumeration of the effect behavior (SR-ANI-066).</summary>
internal static class EffectTokens
{
    /// <summary>The tokens of <see cref="FilterTransition"/> (<c>ST_TLAnimateEffectTransition</c>).</summary>
    internal static readonly TimingTokenTable<FilterTransition> Transitions =
        new(["in", "out", "none"]);
}

/// <summary>
/// A behavior that applies a filter such as a wipe, a fade or a dissolve to its target while the node runs (<c>p:animEffect</c>, spec
/// 20 section 3.5, FR-ANI-066, SR-ANI-066): the effects of most entrance and exit presets are of this kind.
/// </summary>
/// <remarks>
/// <para>
/// The attributes are declared values (spec 01 section 6.2): <see langword="null"/> means that the attribute is absent and is not
/// written. <see cref="Filter"/> is the parsed text of <c>@filter</c> (FR-ANI-067); a filter text that is not well formed is not a
/// <see cref="FilterSpec"/>, and the reader of a file keeps it as preserved raw text with PS2003.
/// </para>
/// <para>
/// <see cref="Transition"/> ends with <c>Unknown</c>, for a token that the schema does not define; the token itself is available from
/// <see cref="TransitionToken"/>. An unknown value only comes from a file: assigning <c>Unknown</c> throws, except when it is already the
/// value.
/// </para>
/// </remarks>
public sealed class AnimateEffectBehavior : BehaviorNode
{
    private TimingEnumSlot<FilterTransition>? _transition;
    private FilterSpec? _filter;
    private string? _propertyList;
    private AnimVariant? _progress;

    /// <summary>Initializes a detached effect behavior without declared attributes.</summary>
    public AnimateEffectBehavior()
    {
    }

    /// <summary>
    /// Gets or sets whether the effect reveals or hides its target (<c>transition</c>), or <see langword="null"/> when the attribute is
    /// absent. A token that the schema does not define is <see cref="FilterTransition.Unknown"/> and <see cref="TransitionToken"/>
    /// keeps it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="FilterTransition"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="FilterTransition.Unknown"/> and the behavior does not have an unknown value.</exception>
    public FilterTransition? Transition
    {
        get => _transition?.Value;
        set => SetEnum(ref _transition, EffectTokens.Transitions, value);
    }

    /// <summary>Gets the <c>transition</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? TransitionToken => TokenOf(_transition, EffectTokens.Transitions);

    /// <summary>
    /// Gets or sets the filter (<c>filter</c>), or <see langword="null"/> when the attribute is absent. A filter that was parsed is
    /// written with its own text, and a replacement that only spells an equal filter differently replaces that text too.
    /// </summary>
    public FilterSpec? Filter
    {
        get => _filter;
        set
        {
            if (ReferenceEquals(_filter, value))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _filter);
            _filter = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Gets or sets the property list of the effect (<c>prLst</c>), kept as the file has it; <see langword="null"/> when the attribute is absent.</summary>
    public string? PropertyList
    {
        get => _propertyList;
        set => ModelProperty.Set(this, ref _propertyList, value);
    }

    /// <summary>
    /// Gets or sets the progress of the effect (<c>p:progress</c>), which overrides the progress that the time of the node gives
    /// (FR-ANI-419), or <see langword="null"/> when the element is absent.
    /// </summary>
    public AnimVariant? Progress
    {
        get => _progress;
        set => ModelProperty.Set(this, ref _progress, value);
    }

    /// <summary>Sets the transition from the <c>transition</c> attribute of a file; any token that is not in the schema is kept as <see cref="FilterTransition.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetTransitionFromToken(string token)
    {
        SetEnumFromToken(ref _transition, EffectTokens.Transitions, token);
    }
}
