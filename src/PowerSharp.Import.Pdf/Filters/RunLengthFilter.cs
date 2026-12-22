// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// The <c>RunLengthDecode</c> filter (ISO 32000-2 section 7.4.5, spec 31 FR-IMP-065): a length byte n from 0 to 127 copies the n + 1 bytes that follow,
/// one from 129 to 255 repeats the next byte 257 − n times, and 128 ends the data.
/// </summary>
/// <remarks>A run that the data ends inside of keeps the bytes it has, with PS3106. Data without the end marker is complete.</remarks>
internal static class RunLengthFilter
{
    private const int EndOfData = 128;

    /// <summary>Decodes a stream.</summary>
    /// <param name="input">The encoded bytes.</param>
    /// <param name="output">Receives the decoded bytes.</param>
    /// <param name="guard">The guard of the import.</param>
    public static void Decode(ReadOnlySpan<byte> input, FilterOutput output, LimitGuard guard)
    {
        while (!input.IsEmpty)
        {
            guard.Tick();
            int length = input[0];
            input = input[1..];
            if (length == EndOfData)
            {
                return;
            }

            if (length > EndOfData)
            {
                if (input.IsEmpty)
                {
                    output.MarkDamaged();
                    return;
                }

                if (!output.Fill(input[0], 257 - length))
                {
                    return;
                }

                input = input[1..];
                continue;
            }

            int count = Math.Min(length + 1, input.Length);
            if (count <= length)
            {
                output.MarkDamaged();
            }

            if (!output.Write(input[..count]))
            {
                return;
            }

            input = input[count..];
        }
    }
}
