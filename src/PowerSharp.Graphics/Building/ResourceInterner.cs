// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Graphics.Building;

/// <summary>Hashes the canonical form of a resource; <see cref="StructuralHasher.Hash"/> outside tests.</summary>
/// <param name="canonical">The canonical form written by <see cref="StructuralHasher"/>.</param>
/// <returns>The hash.</returns>
internal delegate ulong CanonicalHashFunction(ReadOnlySpan<byte> canonical);

/// <summary>
/// One resource table of a builder that stores structurally equal resources once (spec 03 section 4, FR-DLS-011, FR-DLS-014): the
/// values in ID order and an index from the hash of their canonical form to the values that have it.
/// </summary>
/// <typeparam name="T">The resource type of the table.</typeparam>
/// <remarks>
/// <para>
/// <see cref="Find"/> writes the canonical form of a value with <see cref="StructuralHasher"/>, hashes it with <see cref="System.IO.Hashing.XxHash3"/> and
/// compares the value with every stored value of the same hash: by reference first, then by their full canonical forms, byte by byte,
/// and by <see cref="StructuralHasher.SameOutsideCanonicalForm"/>. A hash collision therefore never merges two different resources,
/// and floats compare by their bit patterns, so interning cannot change output (FR-DLS-014). A value without a canonical form (a
/// pending resource type of a later story) is never found and is stored each time it is added, as before interning existed.
/// </para>
/// <para>
/// The caller checks its limits between <see cref="Find"/> and <see cref="Add"/>, so a value that is stored already never counts
/// against a limit again. IDs are the positions in the table, assigned in order of first use; the hash only decides which stored
/// values are compared, never an ID, so the same sequence of calls always gives the same IDs and the same table.
/// </para>
/// <para>Not thread-safe; the builders of one page share the instance.</para>
/// </remarks>
internal sealed class ResourceInterner<T>
    where T : class
{
    // A page with more different values than this gives the memory of its index back, which would stay with a reused builder.
    private const int MostKept = 4096;

    private readonly PooledBuffer<T> _values = new();

    // For each stored value, the position of the previous stored value with the same hash, or -1. _heads maps a hash to the last
    // stored value that has it, so the values of one hash form a chain.
    private readonly PooledBuffer<int> _previous = new();
    private Dictionary<ulong, int> _heads = [];
    private readonly CanonicalHashFunction _hash;

    /// <summary>Creates an empty table.</summary>
    /// <param name="hash">The hash of a canonical form, or <see langword="null"/> for <see cref="StructuralHasher.Hash"/>. Tests pass a weak hash to force collisions.</param>
    internal ResourceInterner(CanonicalHashFunction? hash = null)
    {
        _hash = hash ?? StructuralHasher.Hash;
    }

    /// <summary>Gets the number of stored values.</summary>
    internal int Count => _values.Count;

    /// <summary>Gets the stored value at a position.</summary>
    /// <param name="index">The position, which is the index of the resource ID.</param>
    internal T this[int index] => _values[index];

    /// <summary>Gets the stored values in ID order; valid until the next <see cref="Add"/>.</summary>
    /// <returns>The values.</returns>
    internal ReadOnlySpan<T> AsSpan()
    {
        return _values.AsSpan();
    }

    /// <summary>Makes room for a number of values at once.</summary>
    /// <param name="count">The number that is expected; a hint.</param>
    internal void EnsureCapacity(int count)
    {
        _values.EnsureCapacity(count);
        _previous.EnsureCapacity(count);
    }

    /// <summary>Removes the values, for the next page.</summary>
    internal void Clear()
    {
        if (_values.Count > MostKept)
        {
            _heads = [];
        }
        else
        {
            _heads.Clear();
        }

        _values.Clear();
        _previous.Clear();
    }

    /// <summary>Looks for a stored value that is structurally equal to a value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The result, with the position of the stored value when it was found; pass it to <see cref="Add"/> otherwise.</returns>
    internal Lookup Find(T value)
    {
        var probe = new StructuralHasher(stackalloc byte[StructuralHasher.ScratchLength]);
        try
        {
            return probe.TryWrite(value) ? FindEqual(value, probe.Written) : new Lookup(-1, 0, false);
        }
        finally
        {
            probe.Dispose();
        }
    }

    private Lookup FindEqual(T value, ReadOnlySpan<byte> canonical)
    {
        ulong hash = _hash(canonical);
        if (_heads.TryGetValue(hash, out int index))
        {
            // The stored values of a chain are pairwise different, so at most one of them matches.
            for (; index >= 0; index = _previous[index])
            {
                if (Matches(value, canonical, _values[index]))
                {
                    return new Lookup(index, hash, true);
                }
            }
        }

        return new Lookup(-1, hash, true);
    }

    /// <summary>Stores a value that <see cref="Find"/> did not find and returns its position.</summary>
    /// <param name="value">The value passed to <see cref="Find"/>.</param>
    /// <param name="lookup">The result of that call, with no position.</param>
    /// <returns>The position of the value, which is the index of its resource ID.</returns>
    internal int Add(T value, Lookup lookup)
    {
        int index = _values.Count;
        _values.Add(value);
        if (lookup.IsInterned)
        {
            _previous.Add(_heads.TryGetValue(lookup.Hash, out int head) ? head : -1);
            _heads[lookup.Hash] = index;
        }
        else
        {
            _previous.Add(-1);
        }

        return index;
    }

    private static bool Matches(T value, ReadOnlySpan<byte> canonical, T stored)
    {
        if (ReferenceEquals(value, stored))
        {
            return true;
        }

        var other = new StructuralHasher(stackalloc byte[StructuralHasher.ScratchLength]);
        try
        {
            return other.TryWrite(stored)
                && canonical.SequenceEqual(other.Written)
                && StructuralHasher.SameOutsideCanonicalForm(value, stored);
        }
        finally
        {
            other.Dispose();
        }
    }

    /// <summary>The result of <see cref="Find"/>.</summary>
    /// <param name="Index">The position of the structurally equal stored value, or -1 when there is none.</param>
    /// <param name="Hash">The hash of the canonical form of the value; 0 when it has none.</param>
    /// <param name="IsInterned"><see langword="true"/> when the value has a canonical form and is indexed when it is added.</param>
    internal readonly record struct Lookup(int Index, ulong Hash, bool IsInterned)
    {
        /// <summary>Gets a value that tells whether a structurally equal value is stored.</summary>
        internal bool Found => Index >= 0;
    }
}
