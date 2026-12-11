// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// Reads the directory of a compound file: follows the directory sector chain, parses the entries and traverses the tree of storages
/// and streams ([MS-CFB] sections 2.4 and 2.6, spec 06 section 6.10 steps 3 and 4, FR-PKG-333 to FR-PKG-336, FR-PKG-341 and
/// FR-PKG-521).
/// </summary>
/// <remarks>
/// <para>
/// The directory stream is the chain that starts at the first directory sector of the header; its entries are numbered from 0 and
/// entry 0 must be the root storage. The entries of a storage are the nodes of a binary tree that starts at the child number of the
/// storage and continues through the left and right sibling numbers. A reader does not need the tree to be a valid red-black tree or
/// to be ordered (FR-PKG-336): the links alone decide which entries belong to a storage, and the entries of each storage are then
/// listed in the name order of <see cref="CfbNameComparer"/>, whatever the order of the tree was.
/// </para>
/// <para>
/// The traversal is iterative (an explicit stack, so the depth of a tree in the file cannot exhaust the call stack) and visits every
/// entry at most once: a bitmap with one bit per entry that the directory chain can hold marks the entries seen, so a sibling or
/// child link that leads back to an entry (a cycle) or to an entry that another link already led to fails in linear time with
/// <see cref="CorruptDocumentException"/> and PS0671, as does a link that leaves the directory or leads to an unallocated entry, to
/// a second root entry or to an entry of an unknown type. The bitmap is as large as the directory chain, which the chain walk
/// bounded by the sector count of the file. Entries are read from their sector when they are visited and counted against
/// <c>MaxCfbDirectoryEntries</c> before anything is allocated for them, so a directory full of entries costs at most the limit.
/// </para>
/// <para>
/// Entries that are allocated but that no storage links to are not read; each is reported with PS0672 and left out. A name that a
/// storage has twice (names are equal when <see cref="CfbNameComparer"/> compares them as zero, so also names that differ only in
/// case) keeps the first entry in the order in which the traversal met the names, in-order, and reports PS0673 for each other entry,
/// which is left out together with everything below it (PS0672 for the entries below it). Entry names and fields are exposed as
/// stored (<see cref="CfbDirectoryEntry"/>).
/// </para>
/// </remarks>
internal sealed class CfbDirectoryReader
{
    private readonly CfbSectorReader _sectors;
    private readonly OperationScope _scope;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly uint[] _chain;
    private readonly int _entriesPerSector;
    private readonly long _capacity;
    private readonly bool _isVersion3;
    private readonly ulong[] _visited;
    private readonly byte[] _cache;
    private readonly List<CfbDirectoryEntry> _stack = [];
    private readonly List<CfbDirectoryEntry> _found = [];
    private CancellationCheckpoint _checkpoint;
    private long _cachedSector = -1;
    private long _reached;
    private bool _truncated;

    private CfbDirectoryReader(CfbSectorReader sectors, uint[] chain, OperationScope scope)
    {
        _sectors = sectors;
        _scope = scope;
        _diagnostics = scope.Diagnostics;
        _chain = chain;
        _entriesPerSector = sectors.SectorSize / CfbConstants.DirectoryEntrySize;
        _capacity = (long)chain.Length * _entriesPerSector;
        _isVersion3 = !sectors.Header.IsVersion4;
        _visited = new ulong[(int)((_capacity + 63) >> 6)];
        _cache = new byte[sectors.SectorSize];
        _checkpoint = scope.Budget.CreateCheckpoint();
    }

    private enum Link
    {
        Root,
        Child,
        Left,
        Right,
    }

    /// <summary>Reads the directory and the tree of the entries.</summary>
    /// <param name="sectors">The sector reader of the opened file.</param>
    /// <param name="fat">The FAT of the file; the directory chain is walked through it.</param>
    /// <param name="scope">The operation scope: diagnostics, limits (<c>MaxCfbDirectoryEntries</c>) and cancellation.</param>
    /// <returns>The root storage, with <see cref="CfbDirectoryEntry.Children"/> filled for every storage below it.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">
    /// The directory chain is not valid, the first entry is not the root storage, or the tree has a cycle, a shared entry or a link to
    /// an entry that cannot be part of it (PS0671).
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The tree has more entries than <c>MaxCfbDirectoryEntries</c>, after PS0511 was reported.</exception>
    public static CfbDirectoryEntry Read(CfbSectorReader sectors, CfbFat fat, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(sectors);
        ArgumentNullException.ThrowIfNull(fat);
        ArgumentNullException.ThrowIfNull(scope);

        uint[] chain = fat.Chains.ReadChain(sectors.Header.FirstDirectorySector);
        if (chain.Length == 0)
        {
            CfbHeader.ThrowCorrupt(scope.Diagnostics, "Header.FirstDirectorySector", CfbConstants.FirstDirectorySectorOffset, "The file has no directory.");
        }

        return new CfbDirectoryReader(sectors, chain, scope).ReadTree();
    }

    private CfbDirectoryEntry ReadTree()
    {
        CfbDirectoryEntry root = Visit(0, null, Link.Root)
            ?? throw new InvalidOperationException("The root entry is always visited.");
        var pending = new Queue<CfbDirectoryEntry>();
        pending.Enqueue(root);
        while (pending.Count > 0)
        {
            CfbDirectoryEntry storage = pending.Dequeue();
            ImmutableArray<CfbDirectoryEntry> children = ReadChildren(storage);
            storage.SetChildren(children);
            foreach (CfbDirectoryEntry child in children)
            {
                if (child.ObjectType == CfbObjectType.Storage)
                {
                    pending.Enqueue(child);
                }
            }
        }

        if (!_truncated)
        {
            ReportUnreachable();
        }

        return root;
    }

    // The sibling tree below a storage, in order: descend left, take the node, continue with the right sibling. The marks of Visit make
    // every link followed once, so the loop ends after as many steps as the tree has entries.
    private ImmutableArray<CfbDirectoryEntry> ReadChildren(CfbDirectoryEntry storage)
    {
        _stack.Clear();
        _found.Clear();
        CfbDirectoryEntry? from = storage;
        uint current = storage.ChildId;
        Link link = Link.Child;
        while (true)
        {
            while (current != CfbConstants.NoStream)
            {
                CfbDirectoryEntry? node = Visit(current, from, link);
                if (node is null)
                {
                    break;
                }

                _stack.Add(node);
                from = node;
                link = Link.Left;
                current = node.LeftSiblingId;
            }

            if (_stack.Count == 0)
            {
                break;
            }

            CfbDirectoryEntry next = _stack[^1];
            _stack.RemoveAt(_stack.Count - 1);
            _found.Add(next);
            from = next;
            link = Link.Right;
            current = next.RightSiblingId;
        }

        return OrderAndDeduplicate(_found);
    }

    // The entries of a storage in name order. The sort is stable in the order of the traversal, so that of two entries with the same
    // name the one that the traversal met first is kept (FR-PKG-336).
    private ImmutableArray<CfbDirectoryEntry> OrderAndDeduplicate(List<CfbDirectoryEntry> found)
    {
        if (found.Count == 0)
        {
            return [];
        }

        CfbDirectoryEntry[] entries = [.. found];
        if (!IsStrictlyAscending(entries))
        {
            int[] order = new int[entries.Length];
            for (int index = 0; index < order.Length; index++)
            {
                order[index] = index;
            }

            Array.Sort(order, (a, b) =>
            {
                int byName = CfbNameComparer.CompareNames(entries[a].Name, entries[b].Name);
                return byName != 0 ? byName : a.CompareTo(b);
            });

            var sorted = new CfbDirectoryEntry[entries.Length];
            int kept = 0;
            for (int index = 0; index < order.Length; index++)
            {
                CfbDirectoryEntry entry = entries[order[index]];
                if (kept > 0 && CfbNameComparer.CompareNames(sorted[kept - 1].Name, entry.Name) == 0)
                {
                    ReportDuplicate(entry);
                    continue;
                }

                sorted[kept++] = entry;
            }

            entries = kept == sorted.Length ? sorted : sorted[..kept];
        }

        return ImmutableCollectionsMarshal.AsImmutableArray(entries);
    }

    private static bool IsStrictlyAscending(CfbDirectoryEntry[] entries)
    {
        for (int index = 1; index < entries.Length; index++)
        {
            if (CfbNameComparer.CompareNames(entries[index - 1].Name, entries[index].Name) >= 0)
            {
                return false;
            }
        }

        return true;
    }

    // Reads the entry that a link leads to, once. Returns null when the entry limit clamps the tree (the traversal stops there).
    private CfbDirectoryEntry? Visit(uint id, CfbDirectoryEntry? from, Link link)
    {
        if (_truncated)
        {
            return null;
        }

        if (id >= _capacity)
        {
            ThrowLink(id, from, link, string.Create(CultureInfo.InvariantCulture, $"leads to entry {id}, but the directory has only {_capacity} entries."));
        }

        int index = (int)id;
        ulong bit = 1UL << (index & 63);
        if ((_visited[index >> 6] & bit) != 0)
        {
            ThrowLink(id, from, link, string.Create(CultureInfo.InvariantCulture, $"leads to entry {id}, which the tree already reached (a cycle, or an entry that two links share)."));
        }

        _checkpoint.Tick();
        ReadOnlySpan<byte> bytes = ReadEntry(index);
        var type = (CfbObjectType)bytes[66];
        if (link == Link.Root)
        {
            if (type != CfbObjectType.Root)
            {
                CfbHeader.ThrowCorrupt(_diagnostics, "Directory[0]", GetEntryOffset(0), "The first directory entry is not the root storage.");
            }
        }
        else if (type is not (CfbObjectType.Storage or CfbObjectType.Stream))
        {
            ThrowLink(id, from, link, string.Create(CultureInfo.InvariantCulture, $"leads to entry {id}, which is {DescribeType(type)}, not a storage or a stream."));
        }

        _visited[index >> 6] |= bit;
        var location = new DiagnosticLocation(ByteOffset: GetEntryOffset(index), RecordPath: EntryPath(index));
        _reached++;
        if (_scope.Budget.Check(LimitIds.MaxCfbDirectoryEntries, _reached, location) == LimitDecision.Clamp)
        {
            _truncated = true;
            return null;
        }

        return CfbDirectoryEntry.Parse(bytes, index, _isVersion3, location.ByteOffset!.Value, _diagnostics);
    }

    // The 128 bytes of an entry, from the cached sector (the sector is read when another entry's sector was cached before).
    private ReadOnlySpan<byte> ReadEntry(int index)
    {
        long sectorIndex = index / _entriesPerSector;
        if (sectorIndex != _cachedSector)
        {
            _sectors.ReadSector(_chain[sectorIndex], _cache);
            _cachedSector = sectorIndex;
        }

        return _cache.AsSpan((index % _entriesPerSector) * CfbConstants.DirectoryEntrySize, CfbConstants.DirectoryEntrySize);
    }

    // PS0672 for every allocated entry that the traversal did not reach, in directory order; one sequential pass over the sectors.
    private void ReportUnreachable()
    {
        for (int sectorIndex = 0; sectorIndex < _chain.Length; sectorIndex++)
        {
            _checkpoint.Tick();
            int first = sectorIndex * _entriesPerSector;
            for (int slot = 0; slot < _entriesPerSector; slot++)
            {
                int index = first + slot;
                if ((_visited[index >> 6] & (1UL << (index & 63))) != 0)
                {
                    continue;
                }

                if (ReadEntry(index)[66] != (byte)CfbObjectType.Unallocated)
                {
                    string path = EntryPath(index);
                    _diagnostics.Report(
                        DiagnosticDescriptors.CfbUnreachableEntry,
                        new DiagnosticLocation(ByteOffset: GetEntryOffset(index), RecordPath: path),
                        deduplicationKey: path);
                }
            }
        }
    }

    private void ReportDuplicate(CfbDirectoryEntry entry)
    {
        string path = EntryPath(entry.Id);
        _diagnostics.Report(
            DiagnosticDescriptors.CfbDuplicateName,
            new DiagnosticLocation(ByteOffset: GetEntryOffset(entry.Id), RecordPath: path),
            deduplicationKey: path);
    }

    private long GetEntryOffset(int index)
    {
        long sector = _sectors.GetSectorOffset(_chain[index / _entriesPerSector]);
        return sector + ((long)(index % _entriesPerSector) * CfbConstants.DirectoryEntrySize);
    }

    private static string EntryPath(int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"Directory[{index}]");
    }

    private static string DescribeType(CfbObjectType type)
    {
        return type switch
        {
            CfbObjectType.Unallocated => "unallocated",
            CfbObjectType.Root => "a root storage",
            _ => string.Create(CultureInfo.InvariantCulture, $"of the unknown type {(byte)type}"),
        };
    }

    // The failure of a link: the record path names the entry and the link, the offset is that of the link field.
    [DoesNotReturn]
    private void ThrowLink(uint id, CfbDirectoryEntry? from, Link link, string what)
    {
        int owner = from?.Id ?? 0;
        (string name, int fieldOffset) = link switch
        {
            Link.Left => ("Left", 68),
            Link.Right => ("Right", 72),
            _ => ("Child", 76),
        };
        string field = string.Create(CultureInfo.InvariantCulture, $"Directory[{owner}].{name}");
        string reason = string.Create(CultureInfo.InvariantCulture, $"The {name} link of directory entry {owner} {what}");
        CfbHeader.ThrowCorrupt(_diagnostics, field, GetEntryOffset(owner) + fieldOffset, reason);
    }
}
