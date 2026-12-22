// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// The <c>ASCIIHexDecode</c> filter (ISO 32000-2 section 7.4.2, spec 31 FR-IMP-064): two hexadecimal digits for each byte, up to <c>&gt;</c>. A single
/// digit before the end stands for the digit followed by 0.
/// </summary>
/// <remarks>Other characters are skipped with PS3106. Data without the end marker is complete, because nothing else is missing then.</remarks>
internal static class AsciiHexFilter
{
    /// <summary>Decodes a stream.</summary>
    /// <param name="input">The encoded bytes.</param>
    /// <param name="output">Receives the decoded bytes.</param>
    /// <param name="guard">The guard of the import.</param>
    public static void Decode(ReadOnlySpan<byte> input, FilterOutput output, LimitGuard guard)
    {
        int high = -1;
        foreach (byte value in input)
        {
            guard.Tick();
            if (value == (byte)'>')
            {
                break;
            }

            if (IsWhiteSpace(value))
            {
                continue;
            }

            if (!char.IsAsciiHexDigit((char)value))
            {
                output.MarkDamaged();
                continue;
            }

            int digit = value <= '9' ? value - '0' : (value & 0x0F) + 9;
            if (high < 0)
            {
                high = digit;
                continue;
            }

            if (!output.WriteByte((byte)((high << 4) | digit)))
            {
                return;
            }

            high = -1;
        }

        if (high >= 0)
        {
            _ = output.WriteByte((byte)(high << 4));
        }
    }

    /// <summary>Tells whether a byte is a white-space character (ISO 32000-2 table 1).</summary>
    /// <param name="value">The byte.</param>
    /// <returns><see langword="true"/> for NUL, HT, LF, FF, CR and SP.</returns>
    internal static bool IsWhiteSpace(byte value)
    {
        return value is 0x00 or 0x09 or 0x0A or 0x0C or 0x0D or 0x20;
    }
}
