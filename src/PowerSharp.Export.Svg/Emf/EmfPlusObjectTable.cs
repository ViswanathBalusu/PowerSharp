// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>
/// The object table of EMF+ (spec 29 FR-SVG-130): 64 entries, of which the one that was not used for the longest time, or the lowest of those never used, gets a
/// new object. An object whose bytes are in the table is not written again.
/// </summary>
internal sealed class EmfPlusObjectTable
{
    /// <summary>The number of entries ([MS-EMFPLUS] section 3.1.1).</summary>
    public const int Size = 64;

    private readonly EmfPlusCommentWriter _writer;
    private readonly Dictionary<(EmfPlusObjectType Type, UInt128 Low, UInt128 High), int> _entries = [];
    private readonly (EmfPlusObjectType Type, UInt128 Low, UInt128 High)?[] _keys = new (EmfPlusObjectType, UInt128, UInt128)?[Size];
    private readonly long[] _used = new long[Size];
    private long _clock;

    /// <summary>Creates an empty table.</summary>
    /// <param name="writer">Writes the objects.</param>
    public EmfPlusObjectTable(EmfPlusCommentWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _writer = writer;
    }

    /// <summary>Gets the entry of an object and writes the object when the table does not hold it.</summary>
    /// <param name="type">The kind of the object.</param>
    /// <param name="content">The object.</param>
    /// <returns>The entry, which stays valid while fewer than 64 other objects are used.</returns>
    public int Use(EmfPlusObjectType type, ReadOnlySpan<byte> content)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(content, hash);
        (EmfPlusObjectType, UInt128, UInt128) key = (type, System.Buffers.Binary.BinaryPrimitives.ReadUInt128LittleEndian(hash), System.Buffers.Binary.BinaryPrimitives.ReadUInt128LittleEndian(hash[16..]));
        if (!_entries.TryGetValue(key, out int index))
        {
            index = Oldest();
            if (_keys[index] is { } old)
            {
                _ = _entries.Remove(old);
            }

            _keys[index] = key;
            _entries.Add(key, index);
            _writer.Object(type, index, content);
        }

        _used[index] = ++_clock;
        return index;
    }

    private int Oldest()
    {
        int oldest = 0;
        for (int i = 1; i < Size; i++)
        {
            if (_used[i] < _used[oldest])
            {
                oldest = i;
            }
        }

        return oldest;
    }
}
