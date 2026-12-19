// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// Receives a reversible description of every ID, GUID and ref number that the allocators of a presentation hand out or reserve while a
/// transaction is open on it, so that a rollback gives them back (spec 38 FR-AIX-034, spec 01 section 8). The agent layer implements it
/// (<c>PowerSharp.AgentInterface.AllocatorJournal</c>, whose remarks hold the rule); <see cref="ModelJournal.FindAllocators"/> finds it.
/// </summary>
/// <remarks>
/// It is separate from <see cref="IChangeJournal"/> because handing out an ID is not a change of the deck: it must not make a batch count as
/// one that changed something, and history, which undoes and redoes changes that stay, must never give an ID back. An implementation must not
/// throw and must not mutate the model. Without a transaction there is no journal, and nothing is allocated to describe an allocation.
/// </remarks>
internal interface IAllocatorJournal
{
    /// <summary>Adds the description of a change that was just made, or is about to be made, to an allocator or to a field that holds an ID.</summary>
    /// <param name="change">The change.</param>
    void Add(AllocatorChange change);
}

/// <summary>One reversible change of an allocator, or of a field that holds an ID it issued. The changes are undone newest first.</summary>
internal abstract class AllocatorChange
{
    /// <summary>Undoes the change. It writes the fields directly, so it records nothing and changes no version.</summary>
    internal abstract void Undo();
}

/// <summary>Describes the steps that every allocator is made of to an <see cref="IAllocatorJournal"/>.</summary>
internal static class AllocatorJournalExtensions
{
    /// <summary>Reports that <paramref name="id"/> was just added to the set of used IDs <paramref name="used"/>.</summary>
    /// <typeparam name="T">The type of the ID.</typeparam>
    /// <param name="journal">The journal.</param>
    /// <param name="used">The set, which did not hold the ID before.</param>
    /// <param name="id">The ID.</param>
    internal static void Reserved<T>(this IAllocatorJournal journal, HashSet<T> used, T id)
    {
        journal.Add(new ReservedId<T>(used, id));
    }

    /// <summary>Reports that the counter <paramref name="counter"/> of <paramref name="owner"/> was just advanced.</summary>
    /// <typeparam name="T">The type of the counter.</typeparam>
    /// <param name="journal">The journal.</param>
    /// <param name="owner">The object whose instance field <paramref name="counter"/> is.</param>
    /// <param name="counter">The counter, already holding the new value.</param>
    /// <param name="previous">The value before.</param>
    internal static void CounterAdvanced<T>(this IAllocatorJournal journal, object owner, ref T counter, T previous)
        where T : struct, IEquatable<T>
    {
        journal.Add(new AdvancedCounter<T>(owner, OffsetOf(owner, ref counter), counter, previous));
    }

    /// <summary>
    /// Reports that a field that holds an issued ID, or what says who issued it, is about to be overwritten. Undoing writes the old value
    /// back, so that a node that a caller still holds after the rollback does not carry an ID that is free again.
    /// </summary>
    /// <typeparam name="T">The type of the field.</typeparam>
    /// <param name="journal">The journal.</param>
    /// <param name="owner">The object whose instance field <paramref name="field"/> is.</param>
    /// <param name="field">The field, still holding the old value.</param>
    internal static void IdAssigning<T>(this IAllocatorJournal journal, object owner, ref T field)
    {
        journal.Add(new AssignedId<T>(owner, OffsetOf(owner, ref field), field));
    }

    private static nint OffsetOf<T>(object owner, ref T field)
    {
        return FieldAddress.TryGetOffset(owner, ref field, out nint offset)
            ? offset
            : throw new ArgumentException("The field is not an instance field of its owner.", nameof(field));
    }

    private sealed class ReservedId<T>(HashSet<T> used, T id) : AllocatorChange
    {
        internal override void Undo()
        {
            _ = used.Remove(id);
        }
    }

    private sealed class AdvancedCounter<T>(object owner, nint offset, T issued, T previous) : AllocatorChange
        where T : struct, IEquatable<T>
    {
        internal override void Undo()
        {
            // A counter that went on without the journal (an ID given by a read that a rollback does not undo) keeps its value.
            ref T counter = ref FieldAddress.At<T>(owner, offset);
            if (counter.Equals(issued))
            {
                counter = previous;
            }
        }
    }

    private sealed class AssignedId<T>(object owner, nint offset, T previous) : AllocatorChange
    {
        internal override void Undo()
        {
            FieldAddress.At<T>(owner, offset) = previous;
        }
    }
}
