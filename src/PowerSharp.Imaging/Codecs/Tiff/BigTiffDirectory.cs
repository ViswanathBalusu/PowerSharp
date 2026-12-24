// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace PowerSharp.Imaging.Codecs.Tiff;

/// <summary>
/// The directory of a page in a BigTIFF file (FR-IMG-343): entries of 20 bytes whose values of up to 8 bytes lie in the entry. The larger
/// values are in the file already, so the pages of a classic file get a directory of this kind without their data being moved.
/// </summary>
internal sealed class BigTiffDirectory
{
    internal const int HeaderBytes = 16;
    internal const int InlineBytes = 8;

    private const int EntryBytes = 20;

    private readonly bool _bigEndian;
    private readonly List<Entry> _entries = [];

    internal BigTiffDirectory(bool bigEndian)
    {
        _bigEndian = bigEndian;
    }

    /// <summary>Gets the bytes that <see cref="Write"/> writes.</summary>
    internal int Length => 8 + (EntryBytes * _entries.Count) + 8;

    /// <summary>Gets where the offset of the next directory is, from the start of this one.</summary>
    internal int NextFieldOffset => 8 + (EntryBytes * _entries.Count);

    /// <summary>Writes the header of a file and the place of its first directory.</summary>
    internal static void WriteHeader(Stream output, bool bigEndian, long firstDirectory)
    {
        Span<byte> header = stackalloc byte[HeaderBytes];
        header[0] = header[1] = bigEndian ? (byte)'M' : (byte)'I';
        Put(header[2..], 43, 2, bigEndian);
        Put(header[4..], 8, 2, bigEndian);
        Put(header[6..], 0, 2, bigEndian);
        Put(header[8..], firstDirectory, 8, bigEndian);
        output.Write(header);
    }

    /// <summary>Writes an integer of 2, 4 or 8 bytes.</summary>
    internal static void Put(Span<byte> target, long value, int bytes, bool bigEndian)
    {
        Span<byte> all = stackalloc byte[8];
        if (bigEndian)
        {
            BinaryPrimitives.WriteInt64BigEndian(all, value);
            all[(8 - bytes)..].CopyTo(target);
        }
        else
        {
            BinaryPrimitives.WriteInt64LittleEndian(all, value);
            all[..bytes].CopyTo(target);
        }
    }

    /// <summary>Adds an entry. The entries come in the order of their tags.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="type">The field type.</param>
    /// <param name="count">The number of values.</param>
    /// <param name="value">The bytes of the values.</param>
    /// <param name="offset">Where the bytes are in the file when there are more than <see cref="InlineBytes"/> of them.</param>
    internal void Add(int tag, int type, long count, ReadOnlySpan<byte> value, long offset)
    {
        byte[] field = new byte[InlineBytes];
        if (value.Length <= InlineBytes)
        {
            value.CopyTo(field);
        }
        else
        {
            Put(field, offset, 8, _bigEndian);
        }

        _entries.Add(new Entry(tag, type, count, field));
    }

    /// <summary>Gives where the value of an entry is, from the start of the directory.</summary>
    internal int ValueOffset(int tag)
    {
        return 8 + (EntryBytes * _entries.FindIndex(entry => entry.Tag == tag)) + 12;
    }

    /// <summary>Writes the directory.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="next">The offset of the next directory, or 0.</param>
    internal void Write(Stream output, long next)
    {
        byte[] bytes = new byte[Length];
        Put(bytes, _entries.Count, 8, _bigEndian);
        int at = 8;
        foreach (Entry entry in _entries)
        {
            Put(bytes.AsSpan(at), entry.Tag, 2, _bigEndian);
            Put(bytes.AsSpan(at + 2), entry.Type, 2, _bigEndian);
            Put(bytes.AsSpan(at + 4), entry.Count, 8, _bigEndian);
            entry.Field.CopyTo(bytes, at + 12);
            at += EntryBytes;
        }

        Put(bytes.AsSpan(at), next, 8, _bigEndian);
        output.Write(bytes);
    }

    private readonly record struct Entry(int Tag, int Type, long Count, byte[] Field);
}
