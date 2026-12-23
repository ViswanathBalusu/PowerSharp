// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Formats.Ppt.Ole;

/// <summary>
/// Reads where a linked OLE object leads to from the <c>\1Ole</c> stream of its storage ([MS-OLEDS] 2.3.3): the file or URL moniker of the source and
/// the item behind it ([MS-OSHARED] 2.3.7). The path is only read, never opened.
/// </summary>
internal static class OleLinkMoniker
{
    /// <summary>The name of the stream.</summary>
    internal const string StreamName = "\u0001Ole";

    private const uint LinkedFlag = 1;
    private const int ClassIdSize = 16;
    private const int MaxDepth = 4;
    private const ushort UnicodePathKey = 3;

    private static readonly Guid s_file = new("00000303-0000-0000-C000-000000000046");
    private static readonly Guid s_item = new("00000304-0000-0000-C000-000000000046");
    private static readonly Guid s_composite = new("00000309-0000-0000-C000-000000000046");
    private static readonly Guid s_url = new("79EAC9E0-BAF9-11CE-8C82-00AA004BA90B");

    /// <summary>Reads the source of a link.</summary>
    /// <param name="stream">The content of the stream.</param>
    /// <returns>The path or URL, with the items behind <c>!</c>; <see langword="null"/> when the object is not linked or the moniker is not readable.</returns>
    internal static string? Read(ReadOnlySpan<byte> stream)
    {
        // Version, Flags, LinkUpdateOption, Reserved1, then three monikers with their sizes: a reserved one, the relative and the absolute source.
        var cursor = new Cursor(stream);
        if (!cursor.Skip(4) || !cursor.TryReadUInt32(out uint flags) || (flags & LinkedFlag) == 0 || !cursor.Skip(8))
        {
            return null;
        }

        string? relative = null;
        string? absolute = null;
        for (int i = 0; i < 3; i++)
        {
            if (!cursor.TryReadUInt32(out uint size) || !cursor.TryTake(size, out ReadOnlySpan<byte> moniker))
            {
                break;
            }

            var inner = new Cursor(moniker);
            string? target = size == 0 ? null : ReadMoniker(ref inner, 0);
            relative = i == 1 ? target : relative;
            absolute = i == 2 ? target : absolute;
        }

        return string.IsNullOrEmpty(absolute) ? string.IsNullOrEmpty(relative) ? null : relative : absolute;
    }

    private static string? ReadMoniker(ref Cursor cursor, int depth)
    {
        if (depth > MaxDepth || !cursor.TryTake(ClassIdSize, out ReadOnlySpan<byte> id))
        {
            return null;
        }

        var classId = new Guid(id);
        return classId == s_file ? ReadFile(ref cursor)
            : classId == s_item ? ReadItem(ref cursor)
            : classId == s_url ? ReadUrl(ref cursor)
            : classId == s_composite ? ReadComposite(ref cursor, depth)
            : null;
    }

    private static string? ReadComposite(ref Cursor cursor, int depth)
    {
        if (!cursor.TryReadUInt32(out uint count))
        {
            return null;
        }

        var text = new StringBuilder();
        for (uint i = 0; i < count && cursor.Remaining > 0; i++)
        {
            if (ReadMoniker(ref cursor, depth + 1) is not { } part)
            {
                break;
            }

            _ = text.Append(part);
        }

        return text.Length == 0 ? null : text.ToString();
    }

    private static string? ReadFile(ref Cursor cursor)
    {
        // cAnti, the ANSI path, endServer, versionNumber and 20 reserved bytes, then the size of what follows.
        const int BeforeUnicode = 2 + 2 + 16 + 4;
        if (!cursor.Skip(2) || !cursor.TryReadUInt32(out uint length) || !cursor.TryTake(length, out ReadOnlySpan<byte> ansi))
        {
            return null;
        }

        string path = Encoding.Latin1.GetString(TrimEnd(ansi));
        if (!cursor.Skip(BeforeUnicode) || !cursor.TryReadUInt32(out uint size) || !cursor.TryTake(size, out ReadOnlySpan<byte> extensions))
        {
            return path;
        }

        // Entries of a size, a key and the bytes; the one with key 3 is the path in UTF-16.
        var entries = new Cursor(extensions);
        while (entries.TryReadUInt32(out uint bytes) && entries.TryReadUInt16(out ushort key) && entries.TryTake(bytes, out ReadOnlySpan<byte> value))
        {
            if (key == UnicodePathKey)
            {
                return Encoding.Unicode.GetString(value[..(value.Length & ~1)]).TrimEnd('\0');
            }
        }

        return path;
    }

    private static string? ReadItem(ref Cursor cursor)
    {
        return cursor.TryReadUInt32(out uint delimiterLength) && cursor.TryTake(delimiterLength, out ReadOnlySpan<byte> delimiter)
            && cursor.TryReadUInt32(out uint itemLength) && cursor.TryTake(itemLength, out ReadOnlySpan<byte> item)
            ? Encoding.Latin1.GetString(TrimEnd(delimiter)) + Encoding.Latin1.GetString(TrimEnd(item))
            : null;
    }

    private static string? ReadUrl(ref Cursor cursor)
    {
        if (!cursor.TryReadUInt32(out uint length) || !cursor.TryTake(length, out ReadOnlySpan<byte> value))
        {
            return null;
        }

        string url = Encoding.Unicode.GetString(value[..(value.Length & ~1)]);
        int end = url.IndexOf('\0', StringComparison.Ordinal);
        return end < 0 ? url : url[..end];
    }

    // An ANSI string ends with a zero, and an item can have its UTF-16 form behind it.
    private static ReadOnlySpan<byte> TrimEnd(ReadOnlySpan<byte> text)
    {
        int end = text.IndexOf((byte)0);
        return end < 0 ? text : text[..end];
    }

    private ref struct Cursor(ReadOnlySpan<byte> data)
    {
        private ReadOnlySpan<byte> _rest = data;

        internal readonly int Remaining => _rest.Length;

        internal bool Skip(int count)
        {
            return TryTake((uint)count, out _);
        }

        internal bool TryTake(uint count, out ReadOnlySpan<byte> bytes)
        {
            if (count > (uint)_rest.Length)
            {
                bytes = default;
                return false;
            }

            bytes = _rest[..(int)count];
            _rest = _rest[(int)count..];
            return true;
        }

        internal bool TryReadUInt32(out uint value)
        {
            bool isRead = TryTake(sizeof(uint), out ReadOnlySpan<byte> bytes);
            value = isRead ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : 0;
            return isRead;
        }

        internal bool TryReadUInt16(out ushort value)
        {
            bool isRead = TryTake(sizeof(ushort), out ReadOnlySpan<byte> bytes);
            value = isRead ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : (ushort)0;
            return isRead;
        }
    }
}
