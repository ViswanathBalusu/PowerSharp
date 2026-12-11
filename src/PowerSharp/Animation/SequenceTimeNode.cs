// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
/// <c>PreviousConditions</c> and <c>NextConditions</c> (<c>p:prevCondLst</c>, <c>p:nextCondLst</c>, FR-ANI-042) are added with
/// the condition types by T20.04.05; the common time node (<c>p:cTn</c>) by T20.04.03.
/// </para>
/// </remarks>
public sealed class SequenceTimeNode : TimeNode
{
    private bool? _concurrent;
    private PreviousAction? _previousAction;
    private NextAction? _nextAction;

    /// <summary>Initializes a detached sequence without children and without declared attributes.</summary>
    public SequenceTimeNode()
        : base(isContainer: true)
    {
    }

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
}
