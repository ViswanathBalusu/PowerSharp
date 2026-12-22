// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Formats;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// The <c>ASCII85Decode</c> filter (ISO 32000-2 section 7.4.3, spec 31 FR-IMP-064): five characters from <c>!</c> to <c>u</c> are the base-85 digits of
/// four bytes, <c>z</c> stands for four zero bytes, and a final group of n characters gives n − 1 bytes, up to <c>~&gt;</c>.
/// </summary>
/// <remarks>
/// What the standard calls an error is reported with PS3106 and repaired: other characters and a <c>z</c> inside a group are skipped, a group above
/// 2³² − 1 is reduced modulo 2³², and a final group of one character gives nothing. Data without the end marker is complete.
/// </remarks>
internal static class Ascii85Filter
{
    private const int GroupLength = 5;

    /// <summary>Decodes a stream.</summary>
    /// <param name="input">The encoded bytes.</param>
    /// <param name="output">Receives the decoded bytes.</param>
    /// <param name="guard">The guard of the import.</param>
    public static void Decode(ReadOnlySpan<byte> input, FilterOutput output, LimitGuard guard)
    {
        ulong group = 0;
        int count = 0;
        foreach (byte value in input)
        {
            guard.Tick();
            if (value == (byte)'~')
            {
                break;
            }

            if (AsciiHexFilter.IsWhiteSpace(value))
            {
                continue;
            }

            if (value == (byte)'z' && count == 0)
            {
                if (!output.Fill(0, 4))
                {
                    return;
                }

                continue;
            }

            if (value is < (byte)'!' or > (byte)'u')
            {
                output.MarkDamaged();
                continue;
            }

            group = (group * 85) + (ulong)(value - '!');
            count++;
            if (count == GroupLength)
            {
                if (!WriteGroup(group, 4, output))
                {
                    return;
                }

                group = 0;
                count = 0;
            }
        }

        if (count == 0)
        {
            return;
        }

        if (count == 1)
        {
            output.MarkDamaged();
            return;
        }

        // The encoder dropped the last characters of a group padded with zero bytes; the highest digit in their place restores the bytes that count.
        for (int i = count; i < GroupLength; i++)
        {
            group = (group * 85) + 84;
        }

        _ = WriteGroup(group, count - 1, output);
    }

    private static bool WriteGroup(ulong group, int length, FilterOutput output)
    {
        if (group > uint.MaxValue)
        {
            output.MarkDamaged();
        }

        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, unchecked((uint)group));
        return output.Write(bytes[..length]);
    }
}
