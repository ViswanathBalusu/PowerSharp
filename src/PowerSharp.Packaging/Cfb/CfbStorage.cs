// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// A storage of a compound file: a container of storages and streams, and the root of a <see cref="CompoundFile"/> (spec 06 section
/// 3.5, FR-PKG-336, FR-PKG-341 and FR-PKG-364).
/// </summary>
/// <remarks>
/// <para>
/// The entries of a storage are listed in the name order of [MS-CFB] section 2.6.4 (spec 06 section 6.11): shorter names first, then
/// by code unit after the simple uppercase mapping. The same comparison decides whether two names are the same name, so a lookup is
/// case-insensitive in the way of the format, and <c>stream</c> and <c>STREAM</c> cannot both be added. <see cref="Entries"/> is a
/// snapshot: it does not change when entries are added or removed afterwards.
/// </para>
/// <para>
/// A name that is added has 1 to 31 UTF-16 code units, none of '/', '\', ':' and '!' (FR-PKG-364) and no NUL, which would end the name
/// in the file. Control characters are allowed; the names of the property-set streams start with U+0005. Names that were read from a
/// file are not checked: they are exposed as stored and can be looked up, whatever characters they have.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class CfbStorage : CfbEntry
{
    private ImmutableArray<CfbEntry> _entries = [];
    private IReadOnlyList<CfbEntry> _snapshot = Array.Empty<CfbEntry>();

    internal CfbStorage(CompoundFile owner, string name)
        : base(owner, name)
    {
    }

    /// <summary>Gets the entries of the storage, storages and streams, in the name order of spec 06 section 6.11; a snapshot of the moment of the call.</summary>
    public IReadOnlyList<CfbEntry> Entries => _snapshot;

    /// <summary>Gets the storage with a name.</summary>
    /// <param name="name">The name, compared as the format compares names (case-insensitive by the simple uppercase mapping).</param>
    /// <returns>The storage, or <see langword="null"/> when there is no entry of that name or it is a stream.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public CfbStorage? GetStorage(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Find(name) as CfbStorage;
    }

    /// <summary>Gets the stream with a name.</summary>
    /// <param name="name">The name, compared as the format compares names.</param>
    /// <returns>The stream, or <see langword="null"/> when there is no entry of that name or it is a storage.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public CfbStreamEntry? GetStream(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Find(name) as CfbStreamEntry;
    }

    /// <summary>Adds an empty storage.</summary>
    /// <param name="name">The name, 1 to 31 UTF-16 code units, none of '/', '\', ':' and '!'.</param>
    /// <returns>The new storage.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name is not valid, or an entry with the same name (under the format's comparison) exists.</exception>
    /// <exception cref="ObjectDisposedException">The file was disposed.</exception>
    public CfbStorage AddStorage(string name)
    {
        Owner.ThrowIfDisposed();
        ValidateName(name, nameof(name));
        int index = RequireFree(name);
        var storage = new CfbStorage(Owner, name);
        Insert(index, storage);
        return storage;
    }

    /// <summary>Adds an empty stream.</summary>
    /// <param name="name">The name, 1 to 31 UTF-16 code units, none of '/', '\', ':' and '!'.</param>
    /// <returns>The new stream; set its content with <see cref="CfbStreamEntry.SetContent(ReadOnlyMemory{byte})"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name is not valid, or an entry with the same name (under the format's comparison) exists.</exception>
    /// <exception cref="ObjectDisposedException">The file was disposed.</exception>
    public CfbStreamEntry AddStream(string name)
    {
        Owner.ThrowIfDisposed();
        ValidateName(name, nameof(name));
        int index = RequireFree(name);
        var stream = new CfbStreamEntry(Owner, name);
        Insert(index, stream);
        return stream;
    }

    /// <summary>Removes an entry, and everything below it when it is a storage.</summary>
    /// <param name="name">The name, compared as the format compares names.</param>
    /// <returns><see langword="true"/> when an entry was removed; <see langword="false"/> when there was none of that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The file was disposed.</exception>
    public bool Remove(string name)
    {
        Owner.ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(name);
        int index = IndexOf(name);
        if (index < 0)
        {
            return false;
        }

        _entries = _entries.RemoveAt(index);
        _snapshot = _entries;
        return true;
    }

    /// <summary>Sets the entries that were read from a file; they are in name order and without duplicates, which the directory reader guarantees.</summary>
    /// <param name="entries">The entries.</param>
    internal void SetLoadedEntries(ImmutableArray<CfbEntry> entries)
    {
        _entries = entries;
        _snapshot = entries;
    }

    private CfbEntry? Find(string name)
    {
        int index = IndexOf(name);
        return index < 0 ? null : _entries[index];
    }

    // The position of the entry with a name, or the bitwise complement of the position where it would go.
    private int IndexOf(string name)
    {
        int low = 0;
        int high = _entries.Length - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) >> 1);
            int order = CfbNameComparer.CompareNames(_entries[middle].Name, name);
            if (order == 0)
            {
                return middle;
            }

            if (order < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return ~low;
    }

    private int RequireFree(string name)
    {
        int index = IndexOf(name);
        if (index >= 0)
        {
            throw new ArgumentException(
                "The storage already has an entry with this name; names are compared as the compound file format compares them (spec 06 section 6.11).",
                nameof(name));
        }

        return ~index;
    }

    private void Insert(int index, CfbEntry entry)
    {
        _entries = _entries.Insert(index, entry);
        _snapshot = _entries;
    }
}
