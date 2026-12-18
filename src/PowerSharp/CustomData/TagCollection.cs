// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp;

/// <summary>
/// The programmable tags of one owner, in file order (<see cref="CustomData.Tags"/>; <c>p:tagLst</c> of the tags part, ECMA-376
/// Part 1 section 19.6; spec 07 section 4.11, FR-DOM-205, INV-DOM-8, SR-DOM-071, SR-DOM-072).
/// </summary>
/// <remarks>
/// <para>
/// Names are compared ordinally, ignoring case, so <c>Project</c> and <c>PROJECT</c> are one tag. A tag keeps the spelling of its
/// name as it was first written, also when a later write uses another case, and keeps its place until it is removed; removing a tag
/// leaves the order of the others as it is (spec 07 section 13, open question 3: the spelling given is kept, not upper-cased as the
/// object model of PowerPoint does). A name must not be empty and must not be longer than <see cref="MaxNameLength"/> UTF-16 code
/// units; a value may be empty but not <see langword="null"/>.
/// </para>
/// <para>
/// The tags are immutable <see cref="Tag"/> values; the collection changes through its members, and each call that changes it records
/// one mutation of the presentation. A call that leaves the collection as it was, such as setting the value a tag has already, records
/// none. An empty collection is not written (SR-DOM-072).
/// </para>
/// <para>
/// The number of tags is limited by <c>MaxTagsPerOwner</c> (10,000 unless the reader of a file was given another limit); adding a tag
/// beyond it throws <see cref="ResourceLimitExceededException"/>.
/// </para>
/// </remarks>
public sealed class TagCollection : ModelNode, IReadOnlyList<Tag>
{
    /// <summary>The longest tag name that <see cref="Add(string, string)"/> and the string indexer accept, in UTF-16 code units.</summary>
    public const int MaxNameLength = 255;

    private static readonly long s_defaultMaxCount = new ResourceLimits().MaxTagsPerOwner;

    private readonly List<Tag> _items = [];

    // The names of the tags, so that a duplicate is found without scanning the list: files with very many tags stay linear.
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Initializes an empty collection.</summary>
    internal TagCollection()
    {
        MaxCount = s_defaultMaxCount;
    }

    /// <summary>Gets the number of tags.</summary>
    public int Count => _items.Count;

    /// <summary>Gets or sets the most tags the collection may hold (<c>MaxTagsPerOwner</c>); the readers set it from the limits of the load.</summary>
    internal long MaxCount { get; set; }

    /// <inheritdoc/>
    internal override string DiagnosticName => "the tags of " + (Parent is CustomData data ? data.OwnerName : "an owner");

    /// <summary>Gets the tag at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public Tag this[int index] => _items[index];

    /// <summary>
    /// Gets or sets the value of the tag that has <paramref name="name"/>, compared ordinally and ignoring case (FR-DOM-205). Setting a
    /// name that is not yet in the collection appends a tag; setting one that is replaces its value in place, keeping its position and
    /// the spelling of its name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or the value that is set is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">Getting a name that the collection does not have. <see cref="TryGetValue"/> does not throw.</exception>
    /// <exception cref="ArgumentException">Setting an empty name, or one longer than <see cref="MaxNameLength"/> code units. Nothing changes.</exception>
    /// <exception cref="ResourceLimitExceededException">Setting a new name when the collection already holds the most tags it may.</exception>
    public string this[string name]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(name);
            int index = IndexOf(name);
            return index >= 0
                ? _items[index].Value
                : throw new KeyNotFoundException("There is no tag named '" + name + "'.");
        }

        set
        {
            ValidateName(name, nameof(name));
            ArgumentNullException.ThrowIfNull(value);
            int index = IndexOf(name);
            if (index < 0)
            {
                Append(name, value);
                return;
            }

            Tag existing = _items[index];
            if (string.Equals(existing.Value, value, StringComparison.Ordinal))
            {
                return;
            }

            ModelJournal.ListChanging(this, _items);
            _items[index] = new Tag(existing.Name, value);
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Finds the value of the tag that has <paramref name="name"/>, compared ordinally and ignoring case.</summary>
    /// <param name="name">The name.</param>
    /// <param name="value">The value, or <see langword="null"/> when the collection has no such tag.</param>
    /// <returns><see langword="true"/> when the collection has the tag.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool TryGetValue(string name, [NotNullWhen(true)] out string? value)
    {
        ArgumentNullException.ThrowIfNull(name);
        int index = IndexOf(name);
        value = index >= 0 ? _items[index].Value : null;
        return index >= 0;
    }

    /// <summary>
    /// Appends a tag. Unlike the string indexer it does not replace: a name that the collection has already is refused, so that a
    /// caller who means to add a new tag learns that one exists (INV-DOM-8).
    /// </summary>
    /// <param name="name">The name; compared ordinally and ignoring case.</param>
    /// <param name="value">The value, which may be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is empty, longer than <see cref="MaxNameLength"/> code units, or already the name of a tag. Nothing changes.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The collection already holds the most tags it may.</exception>
    public void Add(string name, string value)
    {
        ValidateName(name, nameof(name));
        ArgumentNullException.ThrowIfNull(value);
        if (_names.Contains(name))
        {
            throw DuplicateName(name, nameof(name));
        }

        Append(name, value);
    }

    /// <summary>Appends <paramref name="tag"/>; otherwise the same as <see cref="Add(string, string)"/>.</summary>
    /// <param name="tag">The tag. The default value has no name and is refused.</param>
    /// <exception cref="ArgumentNullException">The name or the value of <paramref name="tag"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name is empty, too long or already the name of a tag. Nothing changes.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection already holds the most tags it may.</exception>
    public void Add(Tag tag)
    {
        Add(tag.Name, tag.Value);
    }

    /// <summary>Returns the position of the tag that has <paramref name="name"/>, compared ordinally and ignoring case.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The position, or -1 when the collection has no such tag.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public int IndexOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_names.Contains(name))
        {
            return -1;
        }

        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Returns whether the collection has a tag named <paramref name="name"/>, compared ordinally and ignoring case.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool Contains(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _names.Contains(name);
    }

    /// <summary>Removes the tag that has <paramref name="name"/>, compared ordinally and ignoring case.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the tag was removed; <see langword="false"/> when there is none with the name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool Remove(string name)
    {
        int index = IndexOf(name);
        if (index < 0)
        {
            return false;
        }

        RemoveAt(index);
        return true;
    }

    /// <summary>Removes the tag at <paramref name="index"/>; the tags after it move one step forward.</summary>
    /// <param name="index">The position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _items.Count);
        ModelJournal.ListChanging(this, _items);
        ModelJournal.SetChanging(this, _names);
        _ = _names.Remove(_items[index].Name);
        _items.RemoveAt(index);
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Removes every tag. Clearing an empty collection changes nothing.</summary>
    public void Clear()
    {
        if (_items.Count == 0)
        {
            return;
        }

        ModelJournal.ListChanging(this, _items);
        ModelJournal.SetChanging(this, _names);
        _items.Clear();
        _names.Clear();
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Returns an enumerator over the tags in order.</summary>
    /// <returns>The enumerator, which throws <see cref="InvalidOperationException"/> when the collection changes while it is in use.</returns>
    public IEnumerator<Tag> GetEnumerator()
    {
        return _items.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>
    /// Appends a tag read from a file (SR-DOM-071). A tag whose name is empty or is the name of an earlier tag is dropped, the first
    /// of a name wins, and <c>PS0720</c> is reported once per file; the name length is not checked, because a file may hold what
    /// PowerPoint wrote. The format readers call it.
    /// </summary>
    /// <param name="name">The <c>name</c> attribute as read, or <see langword="null"/> when the file has none.</param>
    /// <param name="value">The <c>val</c> attribute as read, or <see langword="null"/> for an empty value.</param>
    /// <param name="reporter">The reporter of the load, or <see langword="null"/> to report nothing.</param>
    /// <returns><see langword="true"/> when the tag was added; <see langword="false"/> when it was dropped.</returns>
    /// <exception cref="ResourceLimitExceededException">The collection already holds the most tags it may.</exception>
    internal bool AddLoaded(string? name, string? value, DiagnosticsReporter? reporter)
    {
        if (string.IsNullOrEmpty(name) || _names.Contains(name))
        {
            reporter?.Report(DiagnosticDescriptors.TagRepaired, deduplicationKey: "tagRepaired");
            return false;
        }

        Append(name, value ?? string.Empty);
        return true;
    }

    private void Append(string name, string value)
    {
        EnsureRoom();
        ModelJournal.ListChanging(this, _items);
        ModelJournal.SetChanging(this, _names);
        _items.Add(new Tag(name, value));
        _ = _names.Add(name);
        OnChanged(ChangeKind.Property);
    }

    private static void ValidateName(string name, string paramName)
    {
        ArgumentNullException.ThrowIfNull(name, paramName);
        if (name.Length == 0)
        {
            throw new ArgumentException("A tag name must not be empty (FR-DOM-205).", paramName);
        }

        if (name.Length > MaxNameLength)
        {
            throw new ArgumentException(
                "A tag name must not be longer than 255 UTF-16 code units, but this one has "
                + name.Length.ToString(CultureInfo.InvariantCulture) + ".",
                paramName);
        }
    }

    private static ArgumentException DuplicateName(string name, string paramName)
    {
        return new ArgumentException(
            "There is already a tag named '" + name + "'; names are compared ignoring case (FR-DOM-205). Use the indexer to replace its value.",
            paramName);
    }

    // The limit is checked before the tag exists, so a refused call changes nothing. A collection that belongs to no presentation
    // reports to nobody; the exception is what the caller gets either way.
    private void EnsureRoom()
    {
        if (_items.Count < MaxCount)
        {
            return;
        }

        Presentation? presentation = (Parent as CustomData)?.HomePresentation ?? Presentation;
        DiagnosticsReporter reporter = presentation?.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
        reporter.ThrowLimitExceeded(LimitIds.MaxTagsPerOwner, MaxCount, (long)_items.Count + 1);
    }
}
