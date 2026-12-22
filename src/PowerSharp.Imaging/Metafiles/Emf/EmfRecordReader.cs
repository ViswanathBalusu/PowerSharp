// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Imaging.Metafiles.Emf;

/// <summary>What reading the next record gave.</summary>
internal enum EmfReadResult
{
    Record,

    /// <summary>The record has a size that is not a multiple of four; it is skipped up to the next boundary.</summary>
    Skipped,

    /// <summary>The data ends between two records.</summary>
    End,

    /// <summary>The size of the record leaves no way to find the next one.</summary>
    Damaged,
}

/// <summary>Splits an enhanced metafile into its records and checks their sizes (FR-IMG-391).</summary>
internal ref struct EmfRecordReader
{
    internal const uint EndOfFile = 14;

    private const int MinimumSize = 8;

    private readonly ReadOnlySpan<byte> _data;
    private int _next;

    internal EmfRecordReader(ReadOnlySpan<byte> data)
    {
        _data = data;
    }

    /// <summary>Gets the offset of the record that was read last.</summary>
    internal int Offset { get; private set; }

    internal uint Type { get; private set; }

    /// <summary>Gets the whole record with its type and size, because the offsets in records count from there.</summary>
    internal ReadOnlySpan<byte> Record { get; private set; }

    internal EmfReadResult Read()
    {
        Offset = _next;
        int left = _data.Length - _next;
        if (left < MinimumSize)
        {
            return left <= 0 ? EmfReadResult.End : EmfReadResult.Damaged;
        }

        Type = BinaryPrimitives.ReadUInt32LittleEndian(_data[_next..]);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(_data[(_next + 4)..]);
        if (size < MinimumSize || size > (uint)left)
        {
            return EmfReadResult.Damaged;
        }

        Record = _data.Slice(_next, (int)size);
        _next += (int)Math.Min((size + 3L) & ~3L, left);
        return size % 4 == 0 ? EmfReadResult.Record : EmfReadResult.Skipped;
    }
}
