// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;

namespace PowerSharp.AgentInterface;

/// <summary>
/// A point inside an open <see cref="DeckTransaction"/> that the transaction can roll back to without ending (spec 38 section 6.2,
/// FR-AIX-140). Savepoints nest: one created after another lies inside it, and rolling back to or releasing the outer one also
/// ends the inner ones. The operations engine takes one per operation when <c>Atomic</c> is false.
/// </summary>
internal sealed class Savepoint
{
    internal Savepoint(DeckTransaction transaction, int position, int allocatorPosition, SourcePartTracker.Point parts, int depth, string? name)
    {
        Transaction = transaction;
        Position = position;
        AllocatorPosition = allocatorPosition;
        Parts = parts;
        Depth = depth;
        Name = name;
    }

    /// <summary>Gets the transaction the savepoint belongs to.</summary>
    public DeckTransaction Transaction { get; }

    /// <summary>Gets the optional name given when the savepoint was created, for diagnostics.</summary>
    public string? Name { get; }

    /// <summary>Gets the number of savepoints that enclose this one: 0 for the outermost.</summary>
    public int Depth { get; }

    /// <summary>
    /// Gets a value indicating whether the savepoint can still be rolled back to: it was not released, no enclosing savepoint was
    /// rolled back to or released, and the transaction is open.
    /// </summary>
    public bool IsActive => !IsEnded && Transaction.IsOpen;

    /// <summary>Gets the number of change records the transaction held when the savepoint was created.</summary>
    internal int Position { get; }

    /// <summary>Gets the position of the allocator journal of the transaction (<see cref="AllocatorJournal.Position"/>) when the savepoint was created.</summary>
    internal int AllocatorPosition { get; }

    /// <summary>Gets what edits had dirtied of the loaded package when the savepoint was created.</summary>
    internal SourcePartTracker.Point Parts { get; }

    /// <summary>Gets or sets a value indicating whether the savepoint was released or ended with an enclosing one.</summary>
    internal bool IsEnded { get; set; }
}
