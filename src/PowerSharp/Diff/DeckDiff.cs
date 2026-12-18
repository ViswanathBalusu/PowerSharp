// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Diffing;

/// <summary>
/// The structural difference between two decks (spec 40 FR-ENH-001): an ordered list of <see cref="DiffChange"/> entries with refs into both
/// decks. The diff engine (T40.01.06) orders the list by the document order of the after deck, then of the before deck, so the same two
/// decks and options always give the same list (FR-ENH-008).
/// </summary>
/// <remarks>
/// A diff is immutable: it copies the changes it is given and exposes them as a read-only list. Two diffs are equal when their lists have
/// the same changes in the same order. A diff of equal decks is <see cref="Empty"/>.
/// </remarks>
public sealed class DeckDiff : IEquatable<DeckDiff>
{
    private readonly DiffChange[] _changes;

    private ReadOnlyCollection<DiffChange>? _view;

    /// <summary>Creates a diff from its changes.</summary>
    /// <param name="changes">The changes, in the order the diff reports them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="changes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="changes"/> has a <see langword="null"/> entry.</exception>
    public DeckDiff(IEnumerable<DiffChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);

        _changes = [.. changes];
        for (int i = 0; i < _changes.Length; i++)
        {
            if (_changes[i] is null)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The change at index {i} is null."),
                    nameof(changes));
            }
        }
    }

    /// <summary>Gets the diff without changes: the two decks are equal in the compared scopes.</summary>
    public static DeckDiff Empty { get; } = new([]);

    /// <summary>Gets the changes in the order the diff reports them.</summary>
    public IReadOnlyList<DiffChange> Changes => _view ??= new ReadOnlyCollection<DiffChange>(_changes);

    /// <summary>Gets the number of changes.</summary>
    public int Count => _changes.Length;

    /// <summary>Gets whether the diff has no change.</summary>
    public bool IsEmpty => _changes.Length == 0;

    /// <summary>Tells whether two diffs are equal.</summary>
    /// <param name="left">The left diff, or <see langword="null"/>.</param>
    /// <param name="right">The right diff, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or they have the same changes in the same order.</returns>
    public static bool operator ==(DeckDiff? left, DeckDiff? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two diffs differ.</summary>
    /// <param name="left">The left diff, or <see langword="null"/>.</param>
    /// <param name="right">The right diff, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they are not equal.</returns>
    public static bool operator !=(DeckDiff? left, DeckDiff? right)
    {
        return !(left == right);
    }

    /// <summary>Tells whether this diff equals another: the same changes in the same order.</summary>
    /// <param name="other">The other diff, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals([NotNullWhen(true)] DeckDiff? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return _changes.AsSpan().SequenceEqual(other._changes);
    }

    /// <inheritdoc/>
    public override bool Equals([NotNullWhen(true)] object? obj)
    {
        return Equals(obj as DeckDiff);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(_changes.Length);
        foreach (DiffChange change in _changes)
        {
            hash.Add(change);
        }

        return hash.ToHashCode();
    }

    /// <summary>Returns a short description, for example <c>DeckDiff: 3 changes</c>.</summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"DeckDiff: {_changes.Length} change{(_changes.Length == 1 ? string.Empty : "s")}");
    }
}
