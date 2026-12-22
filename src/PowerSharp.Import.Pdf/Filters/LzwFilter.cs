// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// The <c>LZWDecode</c> filter (ISO 32000-2 section 7.4.4.2, spec 31 FR-IMP-062): codes of 9 to 12 bits, the high-order bit first, with 256 as the
/// clear-table code and 257 as the end of the data.
/// </summary>
/// <remarks>
/// A code that is not in the table yet, except the one being defined, ends the data with PS3106, as does data without an end-of-data code. An encoder
/// that does not clear the full table of 4,096 entries is tolerated: the codes stay 12 bits long and no entry is added.
/// </remarks>
internal static class LzwFilter
{
    private const int ClearTable = 256;
    private const int EndOfData = 257;
    private const int FirstFree = 258;
    private const int MinWidth = 9;
    private const int MaxWidth = 12;
    private const int TableSize = 1 << MaxWidth;

    /// <summary>Decodes a stream.</summary>
    /// <param name="input">The encoded bytes.</param>
    /// <param name="earlyChange">The <c>/EarlyChange</c> parameter: whether the code length grows one code early, which is the default.</param>
    /// <param name="output">Receives the decoded bytes.</param>
    /// <param name="guard">The guard of the import.</param>
    public static void Decode(ReadOnlySpan<byte> input, bool earlyChange, FilterOutput output, LimitGuard guard)
    {
        if (input.IsEmpty)
        {
            return;
        }

        // Entry n is the sequence of entry prefix[n] followed by suffix[n].
        Span<ushort> prefix = stackalloc ushort[TableSize];
        Span<byte> suffix = stackalloc byte[TableSize];
        Span<ushort> lengths = stackalloc ushort[TableSize];
        Span<byte> sequence = stackalloc byte[TableSize];
        for (int i = 0; i < ClearTable; i++)
        {
            suffix[i] = (byte)i;
            lengths[i] = 1;
        }

        int early = earlyChange ? 1 : 0;
        int next = FirstFree;
        int width = MinWidth;
        int previous = -1;
        byte previousFirst = 0;
        uint bits = 0;
        int bitCount = 0;
        int position = 0;
        while (true)
        {
            guard.Tick();
            while (bitCount < width && position < input.Length)
            {
                bits = (bits << 8) | input[position++];
                bitCount += 8;
            }

            if (bitCount < width)
            {
                output.MarkDamaged();
                return;
            }

            bitCount -= width;
            int code = (int)(bits >> bitCount) & ((1 << width) - 1);
            if (code == EndOfData)
            {
                return;
            }

            if (code == ClearTable)
            {
                next = FirstFree;
                width = MinWidth;
                previous = -1;
                continue;
            }

            bool defines = previous >= 0 && next < TableSize;
            if (code >= next && !(code == next && defines))
            {
                output.MarkDamaged();
                return;
            }

            // The code being defined is the previous sequence followed by its own first byte.
            int source = code == next ? previous : code;
            int length = lengths[source];
            for (int at = length - 1, entry = source; at >= 0; at--)
            {
                sequence[at] = suffix[entry];
                entry = prefix[entry];
            }

            byte first = sequence[0];
            if (code == next)
            {
                sequence[length++] = previousFirst;
            }

            if (!output.Write(sequence[..length]))
            {
                return;
            }

            if (defines)
            {
                prefix[next] = (ushort)previous;
                suffix[next] = first;
                lengths[next] = (ushort)(lengths[previous] + 1);
                next++;
                if (width < MaxWidth && next + early >= 1 << width)
                {
                    width++;
                }
            }

            previous = code;
            previousFirst = first;
        }
    }
}
