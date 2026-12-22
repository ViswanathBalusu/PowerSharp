// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace PowerSharp.Objects;

/// <summary>The <c>\1CompObj</c> stream of a compound file ([MS-OLEDS] section 2.3.8, FR-MED-111).</summary>
/// <param name="UserType">The user type, the Unicode one when it is there.</param>
/// <param name="ClipboardFormat">The name of the clipboard format, or <see langword="null"/> for none or a registered number.</param>
/// <param name="ProgId">The first reserved string, which holds the programmatic identifier in practice.</param>
internal sealed record CompObjStream(string? UserType, string? ClipboardFormat, string? ProgId)
{
    /// <summary>The name of the stream.</summary>
    internal const string Name = "\u0001CompObj";

    private const int MaxBytes = 64 * 1024;
    private const int HeaderBytes = 28;
    private const uint UnicodeMarker = 0x71B239F4;

    /// <summary>Reads the stream; a damaged one gives what stands before the damage.</summary>
    /// <param name="stream">The stream.</param>
    /// <returns>The values, or <see langword="null"/> for less than the header and the user type.</returns>
    internal static CompObjStream? Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        byte[] bytes = new byte[(int)Math.Clamp(stream.Length, 0, MaxBytes)];
        Span<byte> data = bytes.AsSpan(0, stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false));
        if (data.Length < HeaderBytes + sizeof(uint))
        {
            return null;
        }

        Encoding ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Encoding.Latin1;
        int position = HeaderBytes;
        if (!TryReadString(data, ref position, ansi, 1, out string? userType))
        {
            return null;
        }

        var result = new CompObjStream(userType, null, null);
        if (!TryReadFormat(data, ref position, ansi, 1, out string? format))
        {
            return result;
        }

        result = result with { ClipboardFormat = format };

        // Reserved1: a longer string than 0x28 ends the stream.
        if (!TryReadString(data, ref position, ansi, 1, out string? progId) || progId is null || progId.Length > 0x28)
        {
            return result;
        }

        result = result with { ProgId = progId };
        if (!TryReadUInt32(data, ref position, out uint marker) || marker != UnicodeMarker || !TryReadUInt32(data, ref position, out uint length))
        {
            return result;
        }

        // LengthPrefixedUnicodeString counts bytes ([MS-OLEDS] section 2.1.5); files that count characters are accepted too.
        if (length == 0 || length > data.Length - position)
        {
            return result;
        }

        bool isBytes = length % 2 == 0 && data[position + (int)length - 1] == 0 && data[position + (int)length - 2] == 0;
        int size = isBytes ? (int)length : (int)Math.Min(length * 2L, data.Length - position);
        string unicode = Encoding.Unicode.GetString(data.Slice(position, size & ~1)).TrimEnd('\0');
        return unicode.Length > 0 ? result with { UserType = unicode } : result;
    }

    private static bool TryReadUInt32(ReadOnlySpan<byte> data, ref int position, out uint value)
    {
        value = 0;
        if (data.Length - position < sizeof(uint))
        {
            return false;
        }

        value = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
        position += sizeof(uint);
        return true;
    }

    // A length with the terminator and the characters; 0 is no string.
    private static bool TryReadString(ReadOnlySpan<byte> data, ref int position, Encoding encoding, int unit, out string? text)
    {
        text = null;
        if (!TryReadUInt32(data, ref position, out uint length) || length > (data.Length - position) / unit)
        {
            return false;
        }

        if (length > 0)
        {
            text = encoding.GetString(data.Slice(position, (int)length * unit)).TrimEnd('\0');
            position += (int)length * unit;
        }

        return true;
    }

    // ClipboardFormatOrAnsiString: 0 none, 0xFFFFFFFF or 0xFFFFFFFE a number, else the length of a name of at most 0x190.
    private static bool TryReadFormat(ReadOnlySpan<byte> data, ref int position, Encoding encoding, int unit, out string? text)
    {
        text = null;
        if (data.Length - position < sizeof(uint))
        {
            return false;
        }

        uint marker = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
        if (marker is 0xFFFFFFFF or 0xFFFFFFFE)
        {
            position += 2 * sizeof(uint);
            return position <= data.Length;
        }

        return marker <= 0x190 && TryReadString(data, ref position, encoding, unit, out text);
    }
}
