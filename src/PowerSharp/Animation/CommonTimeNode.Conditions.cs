// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp.Animation;

// The conditions and the iteration of the common time node: the children of p:cTn that come before p:childTnLst in the schema order of
// SR-ANI-018 (p:stCondLst, p:endCondLst, p:endSync, p:iterate), T20.04.05 and T20.04.06.
public sealed partial class CommonTimeNode
{
    /// <summary>The position of <c>p:stCondLst</c> among the children of <c>p:cTn</c> that come before the child nodes.</summary>
    internal const int StartConditionsSlot = 0;

    /// <summary>The position of <c>p:endCondLst</c> among the children of <c>p:cTn</c> that come before the child nodes.</summary>
    internal const int EndConditionsSlot = 1;

    /// <summary>The position of <c>p:endSync</c> among the children of <c>p:cTn</c> that come before the child nodes.</summary>
    internal const int EndSyncSlot = 2;

    /// <summary>The position of <c>p:iterate</c> among the children of <c>p:cTn</c> that come before the child nodes.</summary>
    internal const int IterateSlot = 3;

    private const int LeadingSlotCount = 4;

    // Allocated on first use: most nodes have no conditions.
    // The start conditions are a condition instead of a list while the node still has the only one that a file gave it.
    private object? _startConditions;

    /// <summary>
    /// Gets the conditions that start the node (<c>p:stCondLst</c>, FR-ANI-041): the node starts when any of them holds. The list is
    /// never <see langword="null"/>; a node that has no conditions has an empty list, which is not written.
    /// </summary>
    public ConditionList StartConditions => GetStartConditions();

    /// <summary>
    /// Gets the conditions that end the node (<c>p:endCondLst</c>, FR-ANI-041). The list is never <see langword="null"/>; a node
    /// that has no conditions has an empty list, which is not written.
    /// </summary>
    public ConditionList EndConditions => GetEndConditions();

    /// <summary>
    /// Gets or sets the condition that ends the node when its children end (<c>p:endSync</c>, FR-ANI-041), or <see langword="null"/>
    /// when the node has none.
    /// </summary>
    public TimeCondition? EndSync
    {
        get => _rare?.EndSync;
        set
        {
            bool wasPresent = _rare?.EndSync is not null;
            if (SetRare(static rare => ref rare.EndSync, value) && wasPresent != (value is not null))
            {
                OnLeadingChildPresenceChanged(EndSyncSlot, value is not null);
            }
        }
    }

    /// <summary>
    /// Gets or sets how the node repeats over the parts of its target text (<c>p:iterate</c>, FR-ANI-046), or <see langword="null"/>
    /// when the node does not iterate.
    /// </summary>
    public TextIteration? Iterate
    {
        get => _rare?.Iterate;
        set
        {
            bool wasPresent = _rare?.Iterate is not null;
            if (SetRare(static rare => ref rare.Iterate, value) && wasPresent != (value is not null))
            {
                OnLeadingChildPresenceChanged(IterateSlot, value is not null);
            }
        }
    }

    /// <summary>Gets the start conditions if they were allocated, without allocating them.</summary>
    internal ConditionList? StartConditionsOrNull => Volatile.Read(ref _startConditions) is null ? null : GetStartConditions();

    /// <summary>Gets the end conditions if they were allocated, without allocating them.</summary>
    internal ConditionList? EndConditionsOrNull => _rare is { } rare ? Volatile.Read(ref rare.EndConditions) : null;

    /// <summary>
    /// Gets the number of children of <c>p:cTn</c> in front of the child nodes that the node has: the declared condition lists, the
    /// end synchronization and the iteration. The anchors of the preserved content of the node count them as known children.
    /// </summary>
    internal int LeadingChildCount => PresentBefore(LeadingSlotCount);

    /// <summary>Replaces the end synchronization without recording a mutation, for a change that is part of a larger mutation.</summary>
    /// <param name="value">The new condition.</param>
    internal void RewriteEndSync(TimeCondition? value)
    {
        if (_rare is { } rare)
        {
            MarkChanged();
            ModelJournal.UnversionedFieldChanging(this, rare, ref rare.EndSync);
            rare.EndSync = value;
        }
    }

    /// <summary>
    /// Shifts the anchors of the preserved content of the node when one of the children in front of its child nodes appears or
    /// disappears, so that every payload keeps its place between the same known children.
    /// </summary>
    /// <param name="slot">The position of the child among those in front of the child nodes.</param>
    /// <param name="present">Whether the child is present now.</param>
    internal void OnLeadingChildPresenceChanged(int slot, bool present)
    {
        PreservedContent? preserved = Node.PreservedOrNull;
        if (preserved is null)
        {
            return;
        }

        int position = PresentBefore(slot);
        if (present)
        {
            preserved.OnChildInserted(position);
        }
        else
        {
            preserved.OnChildrenRemoved(position, 1);
        }
    }

    // The number of the leading children in front of slot that are present.
    private int PresentBefore(int slot)
    {
        int count = 0;
        if (slot > StartConditionsSlot && _startConditions is TimeCondition or ConditionList { IsDeclared: true })
        {
            count++;
        }

        if (slot > EndConditionsSlot && _rare?.EndConditions is { IsDeclared: true })
        {
            count++;
        }

        if (slot > EndSyncSlot && _rare?.EndSync is not null)
        {
            count++;
        }

        if (slot > IterateSlot && _rare?.Iterate is not null)
        {
            count++;
        }

        return count;
    }

    /// <summary>Sets the only start condition of a node that a file reader makes.</summary>
    /// <param name="condition">The condition.</param>
    internal void SetReadStartCondition(TimeCondition condition)
    {
        _startConditions = condition;
    }

    private ConditionList GetStartConditions()
    {
        object? existing = Volatile.Read(ref _startConditions);
        if (existing is ConditionList list)
        {
            return list;
        }

        var created = new ConditionList(ConditionListKind.Start, existing as TimeCondition);
        created.AttachTo(this);
        return Interlocked.CompareExchange(ref _startConditions, created, existing) as ConditionList ?? created;
    }

    private ConditionList GetEndConditions()
    {
        Rare rare = GetRare();
        ConditionList? existing = Volatile.Read(ref rare.EndConditions);
        if (existing is not null)
        {
            return existing;
        }

        var created = new ConditionList(ConditionListKind.End);
        created.AttachTo(this);
        return Interlocked.CompareExchange(ref rare.EndConditions, created, null) ?? created;
    }

    private Rare GetRare()
    {
        return Volatile.Read(ref _rare) ?? Interlocked.CompareExchange(ref _rare, new Rare(), null) ?? _rare;
    }
}
