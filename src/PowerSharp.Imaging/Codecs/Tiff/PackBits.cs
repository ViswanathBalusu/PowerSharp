// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Imaging.Codecs.Tiff;

/// <summary>PackBits, TIFF 6.0 section 9 (spec 14 section 6.4.12).</summary>
internal static class PackBits
{
    /// <summary>Encodes one row: runs of three or more equal bytes become repeat runs, other bytes literal runs, each of at most 128.</summary>
    internal static void Encode(ReadOnlySpan<byte> row, Stream output)
    {
        int at = 0;
        while (at < row.Length)
        {
            int run = RunAt(row, at);
            if (run >= 3)
            {
                output.WriteByte((byte)(257 - run));
                output.WriteByte(row[at]);
                at += run;
                continue;
            }

            int end = at + run;
            while (end < row.Length && end - at < 128 && RunAt(row, end) < 3)
            {
                end++;
            }

            output.WriteByte((byte)(end - at - 1));
            output.Write(row[at..end]);
            at = end;
        }
    }

    /// <summary>Decodes until the destination is full or the data ends; returns the bytes written.</summary>
    internal static int Decode(ReadOnlySpan<byte> data, Span<byte> destination)
    {
        int at = 0;
        int written = 0;
        while (at < data.Length && written < destination.Length)
        {
            int header = (sbyte)data[at++];
            if (header >= 0)
            {
                int count = Math.Min(Math.Min(header + 1, data.Length - at), destination.Length - written);
                data.Slice(at, count).CopyTo(destination[written..]);
                at += header + 1;
                written += count;
            }
            else if (header != -128 && at < data.Length)
            {
                int count = Math.Min(1 - header, destination.Length - written);
                destination.Slice(written, count).Fill(data[at++]);
                written += count;
            }
        }

        return written;
    }

    // The number of equal bytes at a position, at most 128.
    private static int RunAt(ReadOnlySpan<byte> row, int at)
    {
        int end = at + 1;
        while (end < row.Length && end - at < 128 && row[end] == row[at])
        {
            end++;
        }

        return end - at;
    }
}
