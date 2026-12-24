// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp;

/// <summary>
/// Allocates the numeric identifiers of one scope of a presentation: slide IDs, master and layout IDs, the shape IDs of
/// one slide, comment indexes (IR-ARC-011, spec 01 section 6.1, spec 07 section 4).
/// </summary>
/// <remarks>
/// <para>
/// An allocator keeps the set of IDs that were reserved or handed out and never forgets one, so an ID is never reused
/// within the life of the presentation, even after the node that carried it was deleted. IDs read from a file are
/// reserved with <see cref="TryReserve"/> and keep their value. A new ID is one greater than the largest ID ever used
/// (FR-DOM-021); only when the scope's maximum is reached does the allocator take the lowest value never used. The
/// result depends only on the reserved set, so it is deterministic.
/// </para>
/// <para>
/// The one exception is an ID handed out inside a transaction that is rolled back, such as a dry run: the caller passes the journal of the
/// transaction (<see cref="ModelJournal.FindAllocators"/>), and the rollback makes the ID unused again, because nothing can bring back the
/// node that had it. Undo and redo of history never do.
/// </para>
/// <para>The allocator is not thread-safe; mutation of a presentation is single-threaded (spec 01 section 8).</para>
/// </remarks>
internal sealed class IdAllocator
{
    /// <summary>The smallest slide ID (<c>ST_SlideId</c>, ECMA-376 §19.2.1.34).</summary>
    internal const uint MinSlideId = 256;

    /// <summary>The largest slide ID and the largest shape ID: 2,147,483,647.</summary>
    internal const uint MaxSignedId = int.MaxValue;

    /// <summary>The smallest master or layout ID (<c>ST_SlideMasterId</c>, <c>ST_SlideLayoutId</c>): 2,147,483,648.</summary>
    internal const uint MinMasterLayoutId = 2147483648;

    private readonly HashSet<uint> _used = [];
    private uint _highest;

    /// <summary>Initializes an allocator for the IDs from <paramref name="min"/> to <paramref name="max"/> inclusive.</summary>
    /// <param name="limitName">The stable name used when the scope is exhausted, for example <c>SlideIds</c>.</param>
    /// <param name="min">The smallest valid ID.</param>
    /// <param name="max">The largest valid ID.</param>
    /// <exception cref="ArgumentException"><paramref name="limitName"/> is empty or white space.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="max"/> is less than <paramref name="min"/>.</exception>
    internal IdAllocator(string limitName, uint min, uint max)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(limitName);
        ArgumentOutOfRangeException.ThrowIfLessThan(max, min);
        LimitName = limitName;
        Min = min;
        Max = max;
    }

    /// <summary>Gets the stable name of the scope, reported when it is exhausted.</summary>
    internal string LimitName { get; }

    /// <summary>Gets the smallest valid ID.</summary>
    internal uint Min { get; }

    /// <summary>Gets the largest valid ID.</summary>
    internal uint Max { get; }

    /// <summary>Gets the number of IDs reserved or allocated so far.</summary>
    internal int Count => _used.Count;

    /// <summary>Gets the largest ID ever used, or <see langword="null"/> when none was.</summary>
    internal uint? Highest => _used.Count == 0 ? null : _highest;

    /// <summary>Creates the allocator of slide IDs: 256 to 2,147,483,647 (<c>ST_SlideId</c>, INV-DOM-2).</summary>
    /// <returns>The allocator.</returns>
    internal static IdAllocator ForSlides()
    {
        return new IdAllocator("SlideIds", MinSlideId, MaxSignedId);
    }

    /// <summary>
    /// Creates the allocator shared by all masters and layouts: 2,147,483,648 to 4,294,967,295 (<c>ST_SlideMasterId</c>,
    /// <c>ST_SlideLayoutId</c>, INV-DOM-2, FR-DOM-042). One allocator serves both kinds so the IDs are unique across them.
    /// </summary>
    /// <returns>The allocator.</returns>
    internal static IdAllocator ForMastersAndLayouts()
    {
        return new IdAllocator("MasterLayoutIds", MinMasterLayoutId, uint.MaxValue);
    }

    /// <summary>
    /// Creates the allocator of the shape IDs of one slide tree: 1 to 2,147,483,647 (<c>cNvPr@id</c>; 0 is never
    /// allocated). The shape tree chapter builds its tree-level behaviour on this allocator.
    /// </summary>
    /// <returns>The allocator.</returns>
    internal static IdAllocator ForShapes()
    {
        return new IdAllocator("ShapeIds", 1, MaxSignedId);
    }

    /// <summary>
    /// Creates an allocator of legacy comment numbers: author IDs of a presentation or comment indexes of one author,
    /// 0 to 4,294,967,295, each one greater than the largest ever used (FR-DOM-161, FR-DOM-169).
    /// </summary>
    /// <returns>The allocator.</returns>
    internal static IdAllocator ForCommentNumbers()
    {
        return new IdAllocator("CommentNumbers", 0, uint.MaxValue);
    }

    /// <summary>Returns whether <paramref name="id"/> was reserved or allocated.</summary>
    /// <param name="id">The ID.</param>
    /// <returns><see langword="true"/> when the ID is used and will never be allocated again.</returns>
    internal bool IsUsed(uint id)
    {
        return _used.Contains(id);
    }

    /// <summary>Makes room for IDs that are about to be reserved.</summary>
    /// <param name="added">How many there are.</param>
    internal void EnsureCapacity(int added)
    {
        _ = _used.EnsureCapacity(_used.Count + added);
    }

    /// <summary>Marks an ID read from a file as used; the ID keeps its value.</summary>
    /// <param name="id">The ID.</param>
    /// <param name="journal">The journal of the open transaction, which makes the ID unused again when it rolls back, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the ID is now reserved; <see langword="false"/> when it is outside the range of the
    /// scope or already used, so the caller can repair it and report the repair.
    /// </returns>
    internal bool TryReserve(uint id, IAllocatorJournal? journal = null)
    {
        if (id < Min || id > Max || _used.Contains(id))
        {
            return false;
        }

        Use(id, journal);
        return true;
    }

    /// <summary>Allocates a new ID that was never used in this scope and marks it used.</summary>
    /// <param name="journal">The journal of the open transaction, which makes the ID unused again when it rolls back, or <see langword="null"/>.</param>
    /// <returns>The ID.</returns>
    /// <exception cref="ResourceLimitExceededException">Every ID of the scope is used.</exception>
    internal uint Allocate(IAllocatorJournal? journal = null)
    {
        uint id;
        if (_used.Count == 0)
        {
            id = Min;
        }
        else if (_highest < Max)
        {
            id = _highest + 1;
        }
        else
        {
            id = LowestUnused();
        }

        Use(id, journal);
        return id;
    }

    private void Use(uint id, IAllocatorJournal? journal)
    {
        _ = _used.Add(id);
        journal?.Reserved(_used, id);
        if (id > _highest)
        {
            uint previous = _highest;
            _highest = id;
            journal?.CounterAdvanced(this, ref _highest, previous);
        }
    }

    private uint LowestUnused()
    {
        long capacity = (long)Max - Min + 1;
        if (_used.Count >= capacity)
        {
            throw new ResourceLimitExceededException(new LimitId(LimitName), capacity, (long)_used.Count + 1);
        }

        uint candidate = Min;
        while (_used.Contains(candidate))
        {
            candidate++;
        }

        return candidate;
    }
}

/// <summary>
/// Allocates the GUID identifiers of a presentation deterministically from its ID seed: section IDs, modern comment
/// and comment-author IDs (spec 07 section 6.10, FR-DOM-150, FR-DOM-161).
/// </summary>
/// <remarks>
/// <para>
/// A GUID is a UUID version 5 (RFC 9562 section 5.5): the SHA-1 hash of the seed, taken as the namespace, followed by the
/// name <c>kind:counter</c>. The counter starts at 1 for each kind and only increases, so one seed gives one sequence per
/// kind. A GUID that is already used, for example one read from a file, is skipped. GUIDs read from a file are reserved
/// with <see cref="TryReserve"/> and keep their value; none is ever allocated twice, except one that a rolled-back transaction
/// handed out (see <see cref="IdAllocator"/>).
/// </para>
/// <para>The allocator is not thread-safe; mutation of a presentation is single-threaded (spec 01 section 8).</para>
/// </remarks>
internal sealed class GuidIdAllocator
{
    /// <summary>The kind name of section IDs.</summary>
    internal const string SectionKind = "section";

    /// <summary>The kind name of modern comment IDs.</summary>
    internal const string CommentKind = "comment";

    /// <summary>The kind name of modern comment-author IDs.</summary>
    internal const string CommentAuthorKind = "commentAuthor";

    private readonly Guid _seed;
    private readonly Dictionary<string, long> _counters = new(StringComparer.Ordinal);
    private readonly HashSet<Guid> _used = [];

    /// <summary>Initializes an allocator for <paramref name="seed"/>.</summary>
    /// <param name="seed">The ID seed of the presentation, used as the UUID namespace.</param>
    internal GuidIdAllocator(Guid seed)
    {
        _seed = seed;
    }

    /// <summary>Gets the seed.</summary>
    internal Guid Seed => _seed;

    /// <summary>Gets the number of GUIDs reserved or allocated so far.</summary>
    internal int Count => _used.Count;

    /// <summary>Returns whether <paramref name="id"/> was reserved or allocated.</summary>
    /// <param name="id">The GUID.</param>
    /// <returns><see langword="true"/> when the GUID is used.</returns>
    internal bool IsUsed(Guid id)
    {
        return _used.Contains(id);
    }

    /// <summary>Marks a GUID read from a file as used; it keeps its value.</summary>
    /// <param name="id">The GUID.</param>
    /// <param name="journal">The journal of the open transaction, which makes the GUID unused again when it rolls back, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it is now reserved; <see langword="false"/> when it was already used.</returns>
    internal bool TryReserve(Guid id, IAllocatorJournal? journal = null)
    {
        if (!_used.Add(id))
        {
            return false;
        }

        journal?.Reserved(_used, id);
        return true;
    }

    /// <summary>Allocates the next GUID of <paramref name="kind"/> that is not used and marks it used.</summary>
    /// <param name="kind">The kind, for example <see cref="SectionKind"/>; it is part of the hashed name.</param>
    /// <param name="journal">The journal of the open transaction, which sets the counter back and makes the GUID unused again when it rolls back, or <see langword="null"/>.</param>
    /// <returns>The GUID.</returns>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is <see langword="null"/> or empty.</exception>
    internal Guid Allocate(string kind, IAllocatorJournal? journal = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);
        _counters.TryGetValue(kind, out long previous);
        long counter = previous;
        while (true)
        {
            counter++;
            Guid candidate = CreateNameBased(_seed, kind + ":" + counter.ToString(CultureInfo.InvariantCulture));
            if (TryReserve(candidate, journal))
            {
                _counters[kind] = counter;
                journal?.Add(new AdvancedKind(_counters, kind, counter, previous));
                return candidate;
            }
        }
    }

    /// <summary>Computes the UUID version 5 of <paramref name="name"/> in <paramref name="namespaceId"/> (RFC 9562 section 5.5).</summary>
    /// <param name="namespaceId">The namespace UUID.</param>
    /// <param name="name">The name, encoded as UTF-8.</param>
    /// <returns>The UUID.</returns>
    internal static Guid CreateNameBased(Guid namespaceId, ReadOnlySpan<char> name)
    {
        const int NamespaceLength = 16;
        const int MaxOnStack = 256;
        int length = NamespaceLength + Encoding.UTF8.GetByteCount(name);
        Span<byte> data = length <= MaxOnStack ? stackalloc byte[length] : new byte[length];
        namespaceId.TryWriteBytes(data, bigEndian: true, out _);
        _ = Encoding.UTF8.GetBytes(name, data[NamespaceLength..]);

        Span<byte> hash = stackalloc byte[SHA1.HashSizeInBytes];
#pragma warning disable CA5350 // RFC 9562 defines UUID version 5 as SHA-1 based; this is an identifier, not a security control.
        SHA1.HashData(data, hash);
#pragma warning restore CA5350
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash[..16], bigEndian: true);
    }

    // The counter of one kind went from `previous` (0: the kind had none) to `issued`.
    private sealed class AdvancedKind(Dictionary<string, long> counters, string kind, long issued, long previous) : AllocatorChange
    {
        internal override void Undo()
        {
            if (counters.GetValueOrDefault(kind) != issued)
            {
                return;
            }

            if (previous == 0)
            {
                _ = counters.Remove(kind);
            }
            else
            {
                counters[kind] = previous;
            }
        }
    }
}
