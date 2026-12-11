// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

// The enumerations of the time conditions (p:cond, spec 20 section 3.4, FR-ANI-040, SR-ANI-040, SR-ANI-041).

/// <summary>
/// The event that starts or ends a time node when its condition holds (<c>p:cond@evt</c>, <c>ST_TLTriggerEvent</c>, spec 20 section
/// 3.4, FR-ANI-040, SR-ANI-041). The property that holds one is nullable in the model, where <see langword="null"/> means that the
/// attribute is absent.
/// </summary>
public enum TriggerEvent
{
    /// <summary>The node, or the node the condition refers to, is about to begin (<c>onBegin</c>).</summary>
    OnBegin,

    /// <summary>The node, or the node the condition refers to, is about to end (<c>onEnd</c>).</summary>
    OnEnd,

    /// <summary>The node, or the node the condition refers to, has begun (<c>begin</c>).</summary>
    Begin,

    /// <summary>The node, or the node the condition refers to, has ended (<c>end</c>).</summary>
    End,

    /// <summary>The target is clicked (<c>onClick</c>).</summary>
    OnClick,

    /// <summary>The target is double-clicked (<c>onDblClick</c>).</summary>
    OnDoubleClick,

    /// <summary>The pointer enters the target (<c>onMouseOver</c>).</summary>
    OnMouseOver,

    /// <summary>The pointer leaves the target (<c>onMouseOut</c>).</summary>
    OnMouseOut,

    /// <summary>The user advances to the next step (<c>onNext</c>).</summary>
    OnNext,

    /// <summary>The user goes back to the previous step (<c>onPrev</c>).</summary>
    OnPrevious,

    /// <summary>The audio of the target stops (<c>onStopAudio</c>).</summary>
    OnStopAudio,

    /// <summary>
    /// A media bookmark of the target is reached. The markup of this trigger is not in the base schema and is confirmed by a later task
    /// (FR-ANI-045), so it has no token of its own here: <see cref="TimeCondition.EventToken"/> is <see langword="null"/> for it.
    /// </summary>
    OnMediaBookmark,

    /// <summary>A token that the schema does not define; <see cref="TimeCondition.EventToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// Which of the running instances of the time nodes of an iteration or a sequence a condition refers to (<c>p:rtn@val</c>, spec 20
/// section 3.4, FR-ANI-040, SR-ANI-040).
/// </summary>
public enum RuntimeNode
{
    /// <summary>The first runtime node (<c>first</c>).</summary>
    First,

    /// <summary>The last runtime node (<c>last</c>).</summary>
    Last,

    /// <summary>Every runtime node (<c>all</c>).</summary>
    All,
}

/// <summary>What a condition target that is an element of the slide points at (<c>p:tgtEl</c> of a condition, FR-ANI-040, FR-ANI-044).</summary>
public enum ElementTargetKind
{
    /// <summary>The slide itself (<c>p:sldTgt</c>), as the previous and next conditions of the main sequence use.</summary>
    Slide,

    /// <summary>A shape (<c>p:spTgt</c>), for example the trigger shape of an interactive sequence.</summary>
    Shape,

    /// <summary>An ink shape (<c>p:inkTgt</c>).</summary>
    Ink,
}

/// <summary>Why a time condition does or does not point at a time node of its timing (FR-ANI-043).</summary>
public enum ConditionResolutionStatus
{
    /// <summary>The condition refers to a time node and the timing has it.</summary>
    Resolved,

    /// <summary>The condition refers to a time node that the timing does not have; the reference is kept and reported with PS2011.</summary>
    MissingTimeNode,

    /// <summary>The condition has no target, or its target is not a reference to a time node, so there is no time node to find.</summary>
    NoTimeNodeTarget,
}

/// <summary>The schema tokens of the condition enumerations (SR-ANI-040, SR-ANI-041).</summary>
internal static class ConditionTokens
{
    // Indexed by the value of TriggerEvent; OnMediaBookmark and Unknown have no token.
    private static readonly string?[] s_events =
    [
        "onBegin", "onEnd", "begin", "end", "onClick", "onDblClick", "onMouseOver", "onMouseOut", "onNext", "onPrev", "onStopAudio", null,
    ];

    private static readonly string[] s_runtimeNodes = ["first", "last", "all"];

    /// <summary>Gets the schema token of a trigger event.</summary>
    /// <param name="value">The event.</param>
    /// <returns>The token, or <see langword="null"/> for <see cref="TriggerEvent.OnMediaBookmark"/>, <see cref="TriggerEvent.Unknown"/> and values that are not members.</returns>
    internal static string? EventToken(TriggerEvent value)
    {
        int index = (int)value;
        return (uint)index < (uint)s_events.Length ? s_events[index] : null;
    }

    /// <summary>Maps an <c>evt</c> token to its event; a token that is not in the schema is <see cref="TriggerEvent.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <returns>The event.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static TriggerEvent ParseEvent(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        for (int i = 0; i < s_events.Length; i++)
        {
            if (string.Equals(s_events[i], token, StringComparison.Ordinal))
            {
                return (TriggerEvent)i;
            }
        }

        return TriggerEvent.Unknown;
    }

    /// <summary>Gets the schema token of a runtime node kind.</summary>
    /// <param name="value">The kind.</param>
    /// <returns>The token.</returns>
    internal static string RuntimeNodeToken(RuntimeNode value)
    {
        return s_runtimeNodes[(int)value];
    }

    /// <summary>Maps a <c>val</c> token of <c>p:rtn</c> to its kind.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="value">The kind.</param>
    /// <returns><see langword="true"/> when the token is in the schema.</returns>
    internal static bool TryParseRuntimeNode(string token, out RuntimeNode value)
    {
        int index = ModelProperty.IndexOfToken(s_runtimeNodes, token);
        value = index < 0 ? default : (RuntimeNode)index;
        return index >= 0;
    }
}
