// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;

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

    /// <summary>Initializes a diff with the slides that its changes are about.</summary>
    /// <param name="changes">The changes, in document order.</param>
    /// <param name="slides">The slides, which <see cref="ToMarkdown"/> uses for its headings.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A change or a slide is <see langword="null"/>.</exception>
    public DeckDiff(IEnumerable<DiffChange> changes, IEnumerable<DiffSlide> slides)
        : this(changes)
    {
        ArgumentNullException.ThrowIfNull(slides);
        DiffSlide[] list = [.. slides];
        if (Array.IndexOf(list, null) >= 0)
        {
            throw new ArgumentException("A slide is null.", nameof(slides));
        }

        Slides = new ReadOnlyCollection<DiffSlide>(list);
    }

    /// <summary>Gets the diff without changes: the two decks are equal in the compared scopes.</summary>
    public static DeckDiff Empty { get; } = new([]);

    /// <summary>Gets the changes in the order the diff reports them.</summary>
    public IReadOnlyList<DiffChange> Changes => _view ??= new ReadOnlyCollection<DiffChange>(_changes);

    /// <summary>Gets the slides that the changes are about, in the order of the after deck and then the removed ones; empty when nobody named them.</summary>
    public IReadOnlyList<DiffSlide> Slides { get; } = [];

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

        return _changes.AsSpan().SequenceEqual(other._changes) && Slides.SequenceEqual(other.Slides);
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

        foreach (DiffSlide slide in Slides)
        {
            hash.Add(slide);
        }

        return hash.ToHashCode();
    }

    /// <summary>Reads a diff that <see cref="ToJson"/> wrote.</summary>
    /// <param name="json">The JSON text; its schema is published as <c>deck-diff</c>.</param>
    /// <returns>A diff that equals the one that was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The text is not a deck diff.</exception>
    public static DeckDiff FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return DeckDiffContract.FromJson(json);
    }

    /// <summary>Returns the diff as compact JSON (spec 40 FR-ENH-004); the same diff gives the same text.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return DeckDiffContract.ToJson(this);
    }

    /// <summary>
    /// Returns the RFC 6902 JSON Patch that turns the JSON of the view of the before deck into that of the after deck (spec 40 FR-ENH-004). The operations are valid when they
    /// are applied one after the other.
    /// </summary>
    /// <param name="beforeView">The view of the before deck with <see cref="DetailLevel.Full"/>.</param>
    /// <param name="afterView">The view of the after deck with <see cref="DetailLevel.Full"/>.</param>
    /// <returns>The patch, a JSON array.</returns>
    /// <remarks>The diff says which elements are the same when their refs differ in the two decks; the patch covers all of the views, whatever the scopes of the diff were.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A view has another detail level.</exception>
    public string ToJsonPatch(DeckView beforeView, DeckView afterView)
    {
        return DeckViewPatch.Create(this, beforeView, afterView);
    }

    /// <summary>
    /// Returns a summary for people in Markdown (spec 40 FR-ENH-009): the number of changes of each kind, the changes of each slide under its title, and what is not about a
    /// slide last. Text of the decks is shortened and escaped, so it cannot change the structure of the summary.
    /// </summary>
    /// <returns>The Markdown; lines end with LF.</returns>
    public string ToMarkdown()
    {
        return DiffSummaryWriter.Write(this);
    }

    /// <summary>Returns a short description, for example <c>DeckDiff: 3 changes</c>.</summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"DeckDiff: {_changes.Length} change{(_changes.Length == 1 ? string.Empty : "s")}");
    }
}
