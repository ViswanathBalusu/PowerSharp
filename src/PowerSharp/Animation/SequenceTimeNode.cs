// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp.Animation;

/// <summary>
/// A time container whose children run one after another (<c>p:seq</c>, spec 20 sections 3.1 and 3.4, FR-ANI-003, FR-ANI-007,
/// SR-ANI-011). The main sequence and the interactive sequences of a slide are of this kind.
/// </summary>
/// <remarks>
/// <para>
/// The attributes are declared values (spec 01 section 6.2, FR-ANI-031): <see langword="null"/> means that the attribute is
/// absent and is not written; a value equal to the schema default is still declared and is written as set. The effective values
/// come from <c>GetEffective()</c> (T20.04.06).
/// </para>
/// <para>
/// <see cref="PreviousConditions"/> and <see cref="NextConditions"/> (<c>p:prevCondLst</c>, <c>p:nextCondLst</c>, FR-ANI-042) are
/// children of <c>p:seq</c> that follow its <c>p:cTn</c>; the preserved-content anchors of a time node count the children of its
/// <c>p:cTn</c> (see <see cref="CommonTimeNode"/>), so these two lists do not take part in them.
/// </para>
/// </remarks>
public sealed class SequenceTimeNode : TimeNode
{
    private bool? _concurrent;
    private PreviousAction? _previousAction;
    private NextAction? _nextAction;

    // Allocated on first use: only the main sequence and the interactive sequences have them.
    private ConditionList? _previousConditions;
    private ConditionList? _nextConditions;

    /// <summary>Initializes a detached sequence without children and without declared attributes.</summary>
    public SequenceTimeNode()
    {
    }

    /// <inheritdoc />
    internal override bool IsContainer => true;

    /// <summary>
    /// Gets the conditions that move the sequence back to the previous step (<c>p:prevCondLst</c>, FR-ANI-042). The list is never
    /// <see langword="null"/>; a sequence that has none has an empty list, which is not written.
    /// </summary>
    public ConditionList PreviousConditions => GetList(ref _previousConditions, ConditionListKind.Previous);

    /// <summary>
    /// Gets the conditions that move the sequence on to the next step (<c>p:nextCondLst</c>, FR-ANI-042). The list is never
    /// <see langword="null"/>; a sequence that has none has an empty list, which is not written.
    /// </summary>
    public ConditionList NextConditions => GetList(ref _nextConditions, ConditionListKind.Next);

    /// <summary>Gets the previous conditions if they were allocated, without allocating them.</summary>
    internal ConditionList? PreviousConditionsOrNull => Volatile.Read(ref _previousConditions);

    /// <summary>Gets the next conditions if they were allocated, without allocating them.</summary>
    internal ConditionList? NextConditionsOrNull => Volatile.Read(ref _nextConditions);

    /// <summary>
    /// Gets or sets whether a click during the current step starts the next step while the current one is still running
    /// (<c>concurrent</c>), or <see langword="null"/> when the attribute is absent.
    /// </summary>
    public bool? Concurrent
    {
        get => _concurrent;
        set => ModelProperty.Set(this, ref _concurrent, value);
    }

    /// <summary>
    /// Gets or sets what the sequence does with the timed content of the current step when the user goes back
    /// (<c>prevAc</c>), or <see langword="null"/> when the attribute is absent.
    /// </summary>
    /// <exception cref="System.ArgumentOutOfRangeException">The value is not a member of <see cref="Animation.PreviousAction"/>.</exception>
    public PreviousAction? PreviousAction
    {
        get => _previousAction;
        set
        {
            if (value is { } action)
            {
                ModelProperty.ThrowIfUndefined(action, nameof(value));
            }

            ModelProperty.Set(this, ref _previousAction, value);
        }
    }

    /// <summary>
    /// Gets or sets what the sequence does with the timed content of the current step when the user advances (<c>nextAc</c>), or
    /// <see langword="null"/> when the attribute is absent.
    /// </summary>
    /// <exception cref="System.ArgumentOutOfRangeException">The value is not a member of <see cref="Animation.NextAction"/>.</exception>
    public NextAction? NextAction
    {
        get => _nextAction;
        set
        {
            if (value is { } action)
            {
                ModelProperty.ThrowIfUndefined(action, nameof(value));
            }

            ModelProperty.Set(this, ref _nextAction, value);
        }
    }

    private ConditionList GetList(ref ConditionList? field, ConditionListKind kind)
    {
        ConditionList? existing = Volatile.Read(ref field);
        if (existing is not null)
        {
            return existing;
        }

        var created = new ConditionList(kind);
        created.AttachTo(this);
        return Interlocked.CompareExchange(ref field, created, null) ?? created;
    }
}
