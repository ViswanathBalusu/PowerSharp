// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// Follows sector chains through a FAT or a mini FAT ([MS-CFB] sections 2.3 and 2.4, spec 06 section 6.10 steps 3 to 6, FR-PKG-332
/// and FR-PKG-525).
/// </summary>
/// <remarks>
/// <para>
/// A chain starts at a sector number and continues with the table entry of each sector until ENDOFCHAIN. The walk keeps a visited
/// bitmap with one bit per sector the table can address, so it is linear in the length of the chain and cannot run longer than the
/// number of sectors of the file (the limit that the walker is created with): a loop, a sector number that the table does not cover
/// (outside the file or beyond the last table entry), or a sector that the table marks as free (FREESECT), as a FAT sector
/// (FATSECT), as a DIFAT sector (DIFSECT) or with the reserved number fails with <see cref="CorruptDocumentException"/> and PS0671.
/// </para>
/// <para>
/// Every sector is checked when the walk enters it: it is in range, not visited before, and its own table entry is a regular
/// sector number or ENDOFCHAIN. The entry of a sector therefore never leads anywhere unchecked, while the number that it names is
/// checked only when a caller asks for the next sector. A caller that needs only the first <c>n</c> sectors of a chain (a stream is
/// cut at its size) stops asking after <c>n</c> and never sees a defect further on. A start sector of ENDOFCHAIN is the empty chain;
/// a caller must not walk the chain of an empty stream when the directory stores another start sector for it.
/// </para>
/// <para>
/// A walker has no state of its own and may be used for any number of walks, also at the same time; each walk rents its own bitmap
/// (one bit per sector the table addresses, so a few bytes per 4,096 bytes of file) from the shared array pool and returns it when
/// the enumeration ends or is disposed. Nothing is allocated from a count that the file claims: the limit is the sector count of the
/// source and the table is as long as the sectors that were read from it.
/// </para>
/// </remarks>
internal sealed class CfbChainWalker
{
    private readonly ReadOnlyMemory<uint> _table;
    private readonly DiagnosticsReporter _diagnostics;

    /// <summary>Initializes a walker over a table.</summary>
    /// <param name="table">The sector entries: the FAT, or the mini FAT. Entry <c>n</c> is the successor of sector <c>n</c>.</param>
    /// <param name="sectorLimit">The number of sectors of the file (or, for a mini FAT, of the mini stream); sectors from this number on are outside.</param>
    /// <param name="diagnostics">The reporter that receives the PS0671 failures.</param>
    /// <param name="tableName">The name of the table in failure messages and record paths, for example <c>FAT</c> or <c>MiniFAT</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> or <paramref name="tableName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sectorLimit"/> is negative.</exception>
    public CfbChainWalker(ReadOnlyMemory<uint> table, long sectorLimit, DiagnosticsReporter diagnostics, string tableName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sectorLimit);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(tableName);

        _table = table;
        _diagnostics = diagnostics;
        TableName = tableName;
        Limit = Math.Min(Math.Min(sectorLimit, table.Length), (long)CfbConstants.MaxRegularSector + 1);
    }

    /// <summary>Gets the name of the table, as used in failure messages.</summary>
    public string TableName { get; }

    /// <summary>
    /// Gets the number of sectors that a chain can contain: the smaller of the sector limit and the length of the table. It is also the
    /// size of the visited set of each walk and the most sectors that one chain can have.
    /// </summary>
    public long Limit { get; }

    /// <summary>Starts a walk. Nothing is read or allocated until the first <see cref="Chain.MoveNext"/>.</summary>
    /// <param name="start">The first sector of the chain, or <see cref="CfbConstants.EndOfChain"/> for the empty chain.</param>
    /// <returns>An enumerable and enumerator of the sectors in chain order; use it in a <see langword="foreach"/> or dispose it.</returns>
    public Chain Walk(uint start)
    {
        return new Chain(this, start);
    }

    /// <summary>Reads a chain into an array, validating all of it, or its first sectors.</summary>
    /// <param name="start">The first sector of the chain, or <see cref="CfbConstants.EndOfChain"/> for the empty chain.</param>
    /// <param name="maxSectors">
    /// The most sectors to return; the chain is cut there and nothing after the last returned sector is checked. The default reads the
    /// whole chain.
    /// </param>
    /// <returns>The sectors in chain order.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxSectors"/> is negative.</exception>
    /// <exception cref="CorruptDocumentException">The chain is not valid (PS0671).</exception>
    public uint[] ReadChain(uint start, long maxSectors = long.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxSectors);
        if (maxSectors == 0)
        {
            return [];
        }

        var sectors = new List<uint>();
        foreach (uint sector in Walk(start))
        {
            sectors.Add(sector);
            if (sectors.Count >= maxSectors)
            {
                break;
            }
        }

        return [.. sectors];
    }

    // Both failures are created and reported in one place (FR-DIA-112), naming the table, the sector and how far the walk got.
    [DoesNotReturn]
    private void ThrowBadSector(uint sector, long walked)
    {
        string reason;
        if (sector == CfbConstants.FreeSector || sector > CfbConstants.MaxRegularSector)
        {
            reason = string.Create(
                CultureInfo.InvariantCulture,
                $"The {TableName} chain leads to the special sector number 0x{sector:X8} after {walked} sectors, where a sector is expected.");
        }
        else
        {
            reason = string.Create(
                CultureInfo.InvariantCulture,
                $"The {TableName} chain leads to sector {sector} after {walked} sectors, but the {TableName} covers only {Limit} sectors of the file.");
        }

        CfbHeader.ThrowCorrupt(_diagnostics, TableName + "Chain", null, reason);
    }

    [DoesNotReturn]
    private void ThrowLoop(uint sector, long walked)
    {
        string reason = string.Create(
            CultureInfo.InvariantCulture,
            $"The {TableName} chain returns to sector {sector} after {walked} sectors (a loop).");
        CfbHeader.ThrowCorrupt(_diagnostics, TableName + "Chain", null, reason);
    }

    [DoesNotReturn]
    private void ThrowBadEntry(uint sector, uint entry, long walked)
    {
        string meaning = entry switch
        {
            CfbConstants.FreeSector => "free (FREESECT)",
            CfbConstants.FatSector => "a FAT sector (FATSECT)",
            CfbConstants.DifatSector => "a DIFAT sector (DIFSECT)",
            _ => "reserved",
        };
        string reason = string.Create(
            CultureInfo.InvariantCulture,
            $"The {TableName} chain enters sector {sector} after {walked} sectors, and the {TableName} marks that sector as {meaning}.");
        CfbHeader.ThrowCorrupt(_diagnostics, TableName + "Chain", null, reason);
    }

    /// <summary>The sectors of one chain, in order; an enumerator that is its own enumerable (see <see cref="Walk(uint)"/>).</summary>
    public struct Chain : IDisposable
    {
        private readonly CfbChainWalker _walker;
        private ulong[]? _visited;
        private uint _next;
        private long _count;
        private bool _finished;

        internal Chain(CfbChainWalker walker, uint start)
        {
            _walker = walker;
            _next = start;
        }

        /// <summary>Gets the sector that the last <see cref="MoveNext"/> entered.</summary>
        public uint Current { get; private set; }

        /// <summary>Gets the number of sectors that the walk has entered so far.</summary>
        public readonly long Count => _count;

        /// <summary>Returns the enumerator, which is this walk.</summary>
        /// <returns>The walk.</returns>
        public readonly Chain GetEnumerator()
        {
            return this;
        }

        /// <summary>Enters the next sector of the chain.</summary>
        /// <returns><see langword="true"/> when the walk entered a sector; <see langword="false"/> at ENDOFCHAIN.</returns>
        /// <exception cref="CorruptDocumentException">The chain loops, leaves the file or enters a free, FAT or DIFAT sector (PS0671).</exception>
        public bool MoveNext()
        {
            if (_finished)
            {
                return false;
            }

            uint candidate = _next;
            if (candidate == CfbConstants.EndOfChain)
            {
                Finish();
                return false;
            }

            CfbChainWalker walker = _walker;
            if (candidate >= walker.Limit)
            {
                Finish();
                walker.ThrowBadSector(candidate, _count);
            }

            ulong[] visited = _visited ?? Rent(walker.Limit);
            _visited = visited;
            int word = (int)(candidate >> 6);
            ulong bit = 1UL << (int)(candidate & 63);
            if ((visited[word] & bit) != 0)
            {
                Finish();
                walker.ThrowLoop(candidate, _count);
            }

            visited[word] |= bit;
            uint entry = walker._table.Span[(int)candidate];
            if (entry != CfbConstants.EndOfChain && entry > CfbConstants.MaxRegularSector)
            {
                Finish();
                walker.ThrowBadEntry(candidate, entry, _count);
            }

            Current = candidate;
            _next = entry;
            _count++;
            return true;
        }

        /// <summary>Returns the visited set to the pool; the walk ends.</summary>
        public void Dispose()
        {
            Finish();
        }

        private static ulong[] Rent(long limit)
        {
            int words = (int)((limit + 63) >> 6);
            ulong[] visited = ArrayPool<ulong>.Shared.Rent(words);
            Array.Clear(visited, 0, words);
            return visited;
        }

        private void Finish()
        {
            _finished = true;
            ulong[]? visited = _visited;
            if (visited is not null)
            {
                _visited = null;
                ArrayPool<ulong>.Shared.Return(visited);
            }
        }
    }
}
