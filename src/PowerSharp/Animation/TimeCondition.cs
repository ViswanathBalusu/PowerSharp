// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Diagnostics;

namespace PowerSharp.Animation;

/// <summary>
/// A condition under which a time node starts or ends (<c>p:cond</c>, and <c>p:endSync</c>, <c>CT_TLTimeCondition</c>, spec 20
/// section 3.4, FR-ANI-040, SR-ANI-040, SR-ANI-043): an optional trigger event, an optional delay and at most one target.
/// </summary>
/// <remarks>
/// <para>
/// A condition is an immutable value with value equality; a <see cref="ConditionList"/> holds them and replaces one to change it.
/// <see langword="null"/> means that the part is absent from the file and is not written; <see cref="Delay"/> of zero is declared
/// and written. A delay of <see cref="TimeValue.Indefinite"/> marks a click group (spec 20 section 6.2). <see cref="EffectiveDelay"/>
/// applies the default of 0 (section 6.1).
/// </para>
/// <para>
/// A target that is a <see cref="TimeNodeReference"/> is resolved with <see cref="Resolve"/>. A reference to a node that the timing
/// does not have is kept and reported with PS2011; nothing throws (FR-ANI-043, FR-ANI-812).
/// </para>
/// <para>
/// <see cref="TriggerEvent.Unknown"/> only comes from a file: the constructor and <see cref="Event"/> refuse it, and
/// <see cref="EventToken"/> keeps the raw token so that the condition is written as it was read.
/// </para>
/// </remarks>
public sealed record TimeCondition
{
    private readonly TriggerEvent? _event;
    private readonly string? _unknownEventToken;

    /// <summary>Initializes a condition.</summary>
    /// <param name="triggerEvent">The event, or <see langword="null"/> when the condition has none.</param>
    /// <param name="delay">The delay, or <see langword="null"/> when the condition has none.</param>
    /// <param name="target">The target, or <see langword="null"/> when the condition has none.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="triggerEvent"/> is not a member of <see cref="TriggerEvent"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="triggerEvent"/> is <see cref="TriggerEvent.Unknown"/>, which only a file reader sets.</exception>
    public TimeCondition(TriggerEvent? triggerEvent = null, TimeValue? delay = null, ConditionTarget? target = null)
    {
        Event = triggerEvent;
        Delay = delay;
        Target = target;
    }

    private TimeCondition(string unknownEventToken, TimeValue? delay, ConditionTarget? target)
    {
        _event = TriggerEvent.Unknown;
        _unknownEventToken = unknownEventToken;
        Delay = delay;
        Target = target;
    }

    /// <summary>Gets the event, or <see langword="null"/> when the <c>evt</c> attribute is absent. An event that the schema does not define is <see cref="TriggerEvent.Unknown"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TriggerEvent"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TriggerEvent.Unknown"/>.</exception>
    public TriggerEvent? Event
    {
        get => _event;
        init
        {
            if (value is { } member)
            {
                ModelProperty.ThrowIfUndefined(member, nameof(value));
                if (member == TriggerEvent.Unknown)
                {
                    throw new ArgumentException(
                        "The Unknown member cannot be assigned: it only arises from a token that is not in the schema, which a file reader sets.",
                        nameof(value));
                }
            }

            _event = value;
            _unknownEventToken = null;
        }
    }

    /// <summary>Gets the delay (<c>delay</c>), or <see langword="null"/> when the attribute is absent.</summary>
    public TimeValue? Delay { get; init; }

    /// <summary>Gets the target, or <see langword="null"/> when the condition has none.</summary>
    public ConditionTarget? Target { get; init; }

    /// <summary>Gets the delay with the default of 0 applied (spec 20 section 6.1).</summary>
    public TimeValue EffectiveDelay => Delay ?? TimeValue.Zero;

    /// <summary>
    /// Gets the <c>evt</c> token that is written: the schema token, or the raw token of an unknown event; <see langword="null"/> when
    /// the event is absent or has no token of its own (<see cref="TriggerEvent.OnMediaBookmark"/>).
    /// </summary>
    public string? EventToken => _unknownEventToken ?? (_event is { } member ? ConditionTokens.EventToken(member) : null);

    /// <summary>
    /// Finds the time node that the condition refers to in <paramref name="timing"/> (FR-ANI-043). A reference to an ID that no node of
    /// the timing has is reported to the editing diagnostics of the presentation as PS2011, once per ID, and returned as
    /// <see cref="ConditionResolutionStatus.MissingTimeNode"/>.
    /// </summary>
    /// <param name="timing">The timing that holds the condition.</param>
    /// <returns>The result: the node, or why there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="timing"/> is <see langword="null"/>.</exception>
    public ConditionResolution Resolve(SlideTiming timing)
    {
        ArgumentNullException.ThrowIfNull(timing);
        if (Target is not TimeNodeReference reference)
        {
            return new ConditionResolution(ConditionResolutionStatus.NoTimeNodeTarget, null, null);
        }

        if (timing.FindNode(reference.TimeNodeId) is { } node)
        {
            return new ConditionResolution(ConditionResolutionStatus.Resolved, node, reference.TimeNodeId);
        }

        timing.Presentation?.EditDiagnostics?.Report(
            DiagnosticDescriptors.ConditionReferencesMissingTimeNode,
            deduplicationKey: "conditionMissingTimeNode:" + reference.TimeNodeId.ToString(CultureInfo.InvariantCulture));
        return new ConditionResolution(ConditionResolutionStatus.MissingTimeNode, null, reference.TimeNodeId);
    }

    /// <summary>Creates the condition of a file whose <c>evt</c> attribute is <paramref name="eventToken"/>; a token that is not in the schema is kept as <see cref="TriggerEvent.Unknown"/>.</summary>
    /// <param name="eventToken">The attribute value, or <see langword="null"/> when the attribute is absent.</param>
    /// <param name="delay">The delay, or <see langword="null"/>.</param>
    /// <param name="target">The target, or <see langword="null"/>.</param>
    /// <returns>The condition.</returns>
    internal static TimeCondition FromFile(string? eventToken, TimeValue? delay, ConditionTarget? target)
    {
        if (eventToken is null)
        {
            return new TimeCondition((TriggerEvent?)null, delay, target);
        }

        TriggerEvent parsed = ConditionTokens.ParseEvent(eventToken);
        return parsed == TriggerEvent.Unknown
            ? new TimeCondition(eventToken, delay, target)
            : new TimeCondition(parsed, delay, target);
    }
}
