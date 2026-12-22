// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Runtime.InteropServices;

namespace PowerSharp.Imaging.Codecs.Tiff;

/// <summary>
/// The LZW of TIFF 6.0 section 13 (spec 14 section 6.4.10): codes most significant bit first, clear 256, end 257, and the width grows
/// one code early. The old-style variant (FR-IMG-333) has codes least significant bit first and no early change.
/// </summary>
internal static class TiffLzw
{
    private const int Clear = 256;
    private const int End = 257;
    private const int TableSize = 4096;
    private const int HashSize = 9001;

    /// <summary>The bytes of scratch memory that <see cref="Decode"/> needs.</summary>
    internal const int WorkspaceBytes = TableSize * 9;

    /// <summary>Encodes one strip, from a clear code to an end code.</summary>
    internal static void Encode(ReadOnlySpan<byte> data, Stream output)
    {
        // Open addressing: the key is (prefix << 8 | byte) + 1, so 0 is an empty slot.
        int[] keys = new int[HashSize];
        ushort[] codes = new ushort[HashSize];
        var writer = new BitWriter(output);
        int width = 9;
        int next = End + 1;
        int prefix = -1;
        writer.Write(Clear, width);
        foreach (byte value in data)
        {
            if (prefix < 0)
            {
                prefix = value;
                continue;
            }

            int key = ((prefix << 8) | value) + 1;
            int slot = key % HashSize;
            while (keys[slot] != 0 && keys[slot] != key)
            {
                slot = slot == HashSize - 1 ? 0 : slot + 1;
            }

            if (keys[slot] == key)
            {
                prefix = codes[slot];
                continue;
            }

            writer.Write(prefix, width);
            keys[slot] = key;
            codes[slot] = (ushort)next++;
            if (next == 1 << width && width < 12)
            {
                width++;
            }

            // "As soon as we use entry 4094" a clear code is written.
            if (next == TableSize - 1)
            {
                writer.Write(Clear, width);
                Array.Clear(keys);
                width = 9;
                next = End + 1;
            }

            prefix = value;
        }

        if (prefix >= 0)
        {
            writer.Write(prefix, width);

            // The decoder adds an entry for this code, which may widen the codes before the end code.
            if (next == (1 << width) - 1 && width < 12)
            {
                width++;
            }
        }

        writer.Write(End, width);
        writer.Flush();
    }

    /// <summary>Decodes a strip or tile until the destination is full, the end code or bad data; returns the bytes written.</summary>
    internal static int Decode(ReadOnlySpan<byte> data, Span<byte> destination, Span<byte> workspace)
    {
        // Every entry is a string already in the output: where it starts and how long it is.
        Span<int> starts = MemoryMarshal.Cast<byte, int>(workspace[..(TableSize * 4)]);
        Span<int> lengths = MemoryMarshal.Cast<byte, int>(workspace.Slice(TableSize * 4, TableSize * 4));
        bool old = data.Length >= 2 && data[0] == 0 && (data[1] & 1) != 0;
        int early = old ? 0 : 1;
        int written = 0;
        int width = 9;
        int next = End + 1;
        int previousStart = -1;
        int previousLength = 0;
        ulong bits = 0;
        int count = 0;
        int at = 0;
        while (written < destination.Length)
        {
            while (count < width && at < data.Length)
            {
                bits = old ? bits | ((ulong)data[at++] << count) : (bits << 8) | data[at++];
                count += 8;
            }

            if (count < width)
            {
                break;
            }

            count -= width;
            int code;
            if (old)
            {
                code = (int)(bits & ((1u << width) - 1));
                bits >>= width;
            }
            else
            {
                code = (int)((bits >> count) & ((1u << width) - 1));
            }

            if (code == Clear)
            {
                width = 9;
                next = End + 1;
                previousStart = -1;
                continue;
            }

            if (code == End || code > next || (code > End && previousStart < 0))
            {
                break;
            }

            int start = written;
            int length;
            if (code < Clear)
            {
                destination[written++] = (byte)code;
                length = 1;
            }
            else
            {
                // A new code is the previous string and its own first byte; copying byte by byte handles the overlap.
                int source = code == next ? previousStart : starts[code];
                length = code == next ? previousLength + 1 : lengths[code];
                int copy = Math.Min(length, destination.Length - written);
                for (int i = 0; i < copy; i++)
                {
                    destination[written + i] = destination[source + i];
                }

                written += copy;
            }

            if (previousStart >= 0 && next < TableSize)
            {
                // The previous string followed by the first byte of this one lies at the previous start.
                starts[next] = previousStart;
                lengths[next] = previousLength + 1;
                next++;
                if (next == (1 << width) - early && width < 12)
                {
                    width++;
                }
            }

            previousStart = start;
            previousLength = length;
        }

        return written;
    }

    private struct BitWriter(Stream output)
    {
        private uint _bits;
        private int _count;

        public void Write(int code, int width)
        {
            _bits = (_bits << width) | (uint)code;
            _count += width;
            while (_count >= 8)
            {
                _count -= 8;
                output.WriteByte((byte)(_bits >> _count));
            }
        }

        public void Flush()
        {
            if (_count > 0)
            {
                output.WriteByte((byte)(_bits << (8 - _count)));
                _count = 0;
            }
        }
    }
}
