// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using System.Text.Unicode;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// Turns the name bytes of a ZIP header into text the way FR-PKG-004 prescribes: UTF-8 when general-purpose bit 11 is set or a valid
/// Info-ZIP Unicode Path extra field (0x7075) with a matching CRC supplies the name, and IBM code page 437 otherwise.
/// </summary>
/// <remarks>
/// <para>
/// The rules are applied in this order, and the first that applies decides:
/// </para>
/// <list type="number">
/// <item><description>Bit 11 is set and the name bytes are valid UTF-8: the name bytes are the name (<see cref="ZipNameSource.Utf8Flag"/>). A Unicode Path field is then redundant and ignored.</description></item>
/// <item><description>
/// The area has a Unicode Path field (APPNOTE 4.6.9) of version 1 whose CRC-32 equals the CRC-32 of the name bytes of the header and whose
/// name is valid, non-empty UTF-8: its name is the name (<see cref="ZipNameSource.UnicodePathField"/>). A field whose CRC does not match was
/// written for another name, because the header name was changed afterwards, and is ignored; so is a field of another version.
/// </description></item>
/// <item><description>The name bytes are all ASCII: they are the name (<see cref="ZipNameSource.Ascii"/>).</description></item>
/// <item><description>The name bytes are decoded as code page 437 (<see cref="ZipNameSource.Cp437"/>); the caller reports PS0602.</description></item>
/// </list>
/// <para>
/// A name with bit 11 set whose bytes are not valid UTF-8 is not replaced by U+FFFD characters, which would make different names collide,
/// but falls through to the next rules and ends up as code page 437 text, where every byte maps to one distinct character. The code page is
/// decoded with a table of its own so that the result does not depend on a registered encoding provider, the platform or the globalization mode.
/// </para>
/// </remarks>
internal static class ZipNameDecoder
{
    private const byte UnicodePathVersion = 1;
    private const int UnicodePathFixedLength = 5;
    private const int StackBufferLength = 256;

    // The characters of code page 437 for the bytes 0x80 to 0xFF; the bytes below 0x80 are ASCII. 0xFF is a no-break space, as in the
    // Unicode Consortium's CP437 mapping table.
    private static ReadOnlySpan<ushort> Cp437UpperHalf =>
    [
        0x00C7, 0x00FC, 0x00E9, 0x00E2, 0x00E4, 0x00E0, 0x00E5, 0x00E7, 0x00EA, 0x00EB, 0x00E8, 0x00EF, 0x00EE, 0x00EC, 0x00C4, 0x00C5,
        0x00C9, 0x00E6, 0x00C6, 0x00F4, 0x00F6, 0x00F2, 0x00FB, 0x00F9, 0x00FF, 0x00D6, 0x00DC, 0x00A2, 0x00A3, 0x00A5, 0x20A7, 0x0192,
        0x00E1, 0x00ED, 0x00F3, 0x00FA, 0x00F1, 0x00D1, 0x00AA, 0x00BA, 0x00BF, 0x2310, 0x00AC, 0x00BD, 0x00BC, 0x00A1, 0x00AB, 0x00BB,
        0x2591, 0x2592, 0x2593, 0x2502, 0x2524, 0x2561, 0x2562, 0x2556, 0x2555, 0x2563, 0x2551, 0x2557, 0x255D, 0x255C, 0x255B, 0x2510,
        0x2514, 0x2534, 0x252C, 0x251C, 0x2500, 0x253C, 0x255E, 0x255F, 0x255A, 0x2554, 0x2569, 0x2566, 0x2560, 0x2550, 0x256C, 0x2567,
        0x2568, 0x2564, 0x2565, 0x2559, 0x2558, 0x2552, 0x2553, 0x256B, 0x256A, 0x2518, 0x250C, 0x2588, 0x2584, 0x258C, 0x2590, 0x2580,
        0x03B1, 0x00DF, 0x0393, 0x03C0, 0x03A3, 0x03C3, 0x00B5, 0x03C4, 0x03A6, 0x0398, 0x03A9, 0x03B4, 0x221E, 0x03C6, 0x03B5, 0x2229,
        0x2261, 0x00B1, 0x2265, 0x2264, 0x2320, 0x2321, 0x00F7, 0x2248, 0x00B0, 0x2219, 0x00B7, 0x221A, 0x207F, 0x00B2, 0x25A0, 0x00A0,
    ];

    // The table of the reflected CRC-32 (polynomial 0xEDB88320) that the ZIP format and the Unicode Path field use. It is a few lines
    // here so that the pre-scan has no dependency for one checksum of a few dozen bytes.
    private static readonly uint[] s_crcTable = BuildCrcTable();

    /// <summary>
    /// Decodes the name of a header.
    /// </summary>
    /// <param name="nameBytes">The name field of the central directory header, as it is stored.</param>
    /// <param name="flags">The general-purpose bit flag of the header (bit 11 is the UTF-8 flag).</param>
    /// <param name="extra">The extra field area of the same header.</param>
    /// <param name="source">The rule that decided the encoding; <see cref="ZipNameSource.Cp437"/> means that PS0602 applies.</param>
    /// <returns>The name as text.</returns>
    public static string Decode(ReadOnlySpan<byte> nameBytes, ushort flags, ReadOnlySpan<byte> extra, out ZipNameSource source)
    {
        if ((flags & ZipEntryInfo.Utf8Flag) != 0 && Utf8.IsValid(nameBytes))
        {
            source = ZipNameSource.Utf8Flag;
            return Encoding.UTF8.GetString(nameBytes);
        }

        if (TryGetUnicodePath(nameBytes, extra, out ReadOnlySpan<byte> unicodeName))
        {
            source = ZipNameSource.UnicodePathField;
            return Encoding.UTF8.GetString(unicodeName);
        }

        if (System.Text.Ascii.IsValid(nameBytes))
        {
            source = ZipNameSource.Ascii;
            return Encoding.ASCII.GetString(nameBytes);
        }

        source = ZipNameSource.Cp437;
        return DecodeCp437(nameBytes);
    }

    /// <summary>
    /// Decodes bytes as IBM code page 437. Bytes below 0x80 are ASCII (the control characters stay control characters); the bytes from
    /// 0x80 up map to the characters of the Unicode Consortium's table.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The text, as long as the byte count.</returns>
    public static string DecodeCp437(ReadOnlySpan<byte> bytes)
    {
        char[]? rented = null;
        try
        {
            Span<char> chars = bytes.Length <= StackBufferLength
                ? stackalloc char[StackBufferLength]
                : rented = ArrayPool<char>.Shared.Rent(bytes.Length);
            ReadOnlySpan<ushort> upper = Cp437UpperHalf;
            for (int i = 0; i < bytes.Length; i++)
            {
                byte value = bytes[i];
                chars[i] = value < 0x80 ? (char)value : (char)upper[value - 0x80];
            }

            return new string(chars[..bytes.Length]);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Finds a Unicode Path extra field (APPNOTE 4.6.9) that is valid for a name: version 1, the CRC-32 of the header name equal to the
    /// field's CRC, and a non-empty, valid UTF-8 name. The first such field of the area is taken.
    /// </summary>
    /// <param name="nameBytes">The name field of the header.</param>
    /// <param name="extra">The extra field area of the header.</param>
    /// <param name="unicodeName">The UTF-8 bytes of the name from the field; empty when there is none.</param>
    /// <returns><see langword="true"/> when a valid field exists.</returns>
    public static bool TryGetUnicodePath(ReadOnlySpan<byte> nameBytes, ReadOnlySpan<byte> extra, out ReadOnlySpan<byte> unicodeName)
    {
        int position = 0;
        uint nameCrc = 0;
        bool crcComputed = false;
        while (ZipExtraFields.TryFind(extra, ZipSignatures.UnicodePathExtraFieldId, position, out ReadOnlySpan<byte> field, out position))
        {
            if (field.Length <= UnicodePathFixedLength || field[0] != UnicodePathVersion)
            {
                continue;
            }

            if (!crcComputed)
            {
                nameCrc = Crc32(nameBytes);
                crcComputed = true;
            }

            ReadOnlySpan<byte> candidate = field[UnicodePathFixedLength..];
            if (BinaryPrimitives.ReadUInt32LittleEndian(field[1..]) == nameCrc && Utf8.IsValid(candidate))
            {
                unicodeName = candidate;
                return true;
            }
        }

        unicodeName = default;
        return false;
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc = s_crcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    private static uint[] BuildCrcTable()
    {
        uint[] table = new uint[256];
        for (uint n = 0; n < table.Length; n++)
        {
            uint value = n;
            for (int bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
            }

            table[n] = value;
        }

        return table;
    }
}
