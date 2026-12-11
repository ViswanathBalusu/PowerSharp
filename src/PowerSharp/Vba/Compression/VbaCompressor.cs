// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;

namespace PowerSharp.Vba.Compression;

/// <summary>
/// Compresses data into a [MS-OVBA] 2.4.1 CompressedContainer (FR-VBA-013, FR-VBA-014).
/// </summary>
/// <remarks>
/// <para>
/// The container is the signature byte 0x01 followed by one chunk for every 4096 bytes of input (the last chunk
/// holds the rest; empty input gives the signature byte alone). A chunk is a compressed chunk (header flag 1) of
/// token sequences, or, when its tokens would not fit in the 4096 data bytes a chunk can hold, a stored chunk
/// (flag 0) holding the bytes unchanged.
/// </para>
/// <para>
/// The token choice follows the Compressing a TokenSequence, Matching and Pack CopyToken pseudocode of the
/// specification (2.4.1.3.9, 2.4.1.3.19.4, 2.4.1.3.19.3), which fixes one canonical output. At each position the
/// longest match among all earlier bytes of the same chunk wins; a match may run on into the bytes being
/// matched (an overlapping copy); among equally long matches the nearest, that is the smallest offset, wins;
/// a match shorter than three bytes becomes a literal; the length written is capped at the largest length the
/// position-dependent bit split of the copy token can hold, but the candidate is chosen by its uncapped length,
/// as the pseudocode does. The reference scans every earlier position. This implementation visits only the
/// positions whose first three bytes equal the current ones, nearest first through a hash chain, which gives
/// the same choice because a shorter match is never taken. The output is a pure function of the input.
/// </para>
/// <para>
/// A chunk is stored when its compressed form needs more than 4096 data bytes. The specification pads a stored
/// chunk with zero bytes to 4096; this implementation stores the last chunk at its true length instead, which
/// the decompressor accepts (FR-VBA-011) and which restores the input exactly. A compressed chunk of an
/// incompressible short input is therefore kept in compressed form whenever it fits, as every consumer accepts
/// it.
/// </para>
/// <para>
/// The hash table and chain live in two <c>int</c> buffers rented from <see cref="ArrayPool{T}.Shared"/> once per
/// call; nothing is allocated per chunk or per token (FR-VBA-014).
/// </para>
/// </remarks>
internal static class VbaCompressor
{
    /// <summary>The number of decompressed bytes in every chunk but the last.</summary>
    internal const int ChunkSize = VbaDecompressor.ChunkSize;

    private const byte SignatureByte = 0x01;
    private const int MinCopyLength = 3;
    private const int HashBits = 12;
    private const int HashSize = 1 << HashBits;

    // Header bits: chunk signature 0b011 in bits 12 to 14, the compressed flag in bit 15.
    private const int HeaderSignature = 0x3000;
    private const int CompressedFlag = 0x8000;

    // A chunk holds a two-byte header and at most 4096 data bytes, compressed or stored.
    private const int MaxChunkBytes = ChunkSize + 2;

    /// <summary>
    /// Gets the size of the largest container <see cref="Compress(ReadOnlySpan{byte}, Span{byte})"/> can produce
    /// for <paramref name="inputLength"/> bytes.
    /// </summary>
    /// <param name="inputLength">The number of bytes to compress.</param>
    /// <returns>The signature byte plus a header and 4096 data bytes for every chunk.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative or the result exceeds the array limit.</exception>
    internal static int GetMaxCompressedLength(int inputLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(inputLength);
        long chunks = ((long)inputLength + ChunkSize - 1) / ChunkSize;
        long total = 1 + (chunks * MaxChunkBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(total, Array.MaxLength, nameof(inputLength));
        return (int)total;
    }

    /// <summary>Compresses <paramref name="input"/> into a new array.</summary>
    /// <param name="input">The bytes to compress.</param>
    /// <returns>A complete CompressedContainer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The result would exceed the array limit.</exception>
    internal static byte[] Compress(ReadOnlySpan<byte> input)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(GetMaxCompressedLength(input.Length));
        try
        {
            int length = Compress(input, buffer);
            return buffer.AsSpan(0, length).ToArray();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Compresses <paramref name="input"/> into <paramref name="destination"/>.</summary>
    /// <param name="input">The bytes to compress.</param>
    /// <param name="destination">
    /// The output; at least <see cref="GetMaxCompressedLength"/> bytes. It may not overlap <paramref name="input"/>.
    /// </param>
    /// <returns>The number of bytes written: a complete CompressedContainer.</returns>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than the maximum.</exception>
    internal static int Compress(ReadOnlySpan<byte> input, Span<byte> destination)
    {
        if (destination.Length < GetMaxCompressedLength(input.Length))
        {
            throw new ArgumentException(
                "The destination must hold at least GetMaxCompressedLength(input.Length) bytes.",
                nameof(destination));
        }

        destination[0] = SignatureByte;
        int written = 1;
        if (input.IsEmpty)
        {
            return written;
        }

        int[] head = ArrayPool<int>.Shared.Rent(HashSize);
        int[] chain = ArrayPool<int>.Shared.Rent(ChunkSize);
        try
        {
            for (int start = 0; start < input.Length; start += ChunkSize)
            {
                ReadOnlySpan<byte> chunk = input.Slice(start, Math.Min(ChunkSize, input.Length - start));
                written += CompressChunk(chunk, destination.Slice(written, MaxChunkBytes), head, chain);
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(head);
            ArrayPool<int>.Shared.Return(chain);
        }

        return written;
    }

    /// <summary>Writes one chunk, header included, to <paramref name="output"/>, which holds 4098 bytes.</summary>
    /// <returns>The number of bytes written.</returns>
    private static int CompressChunk(ReadOnlySpan<byte> chunk, Span<byte> output, int[] head, int[] chain)
    {
        Span<byte> data = output.Slice(2, ChunkSize);
        Span<int> heads = head.AsSpan(0, HashSize);
        heads.Fill(-1);

        int current = 0;
        int written = 0;
        bool fits = true;
        while (current < chunk.Length && fits)
        {
            // A token sequence: a flag byte, then up to eight tokens (2.4.1.3.8).
            if (written >= ChunkSize)
            {
                fits = false;
                break;
            }

            int flagPosition = written++;
            int flags = 0;
            for (int index = 0; index < 8 && current < chunk.Length; index++)
            {
                int length = FindMatch(chunk, current, heads, chain, out int offset);
                if (length >= MinCopyLength)
                {
                    if (written + 2 > ChunkSize)
                    {
                        fits = false;
                        break;
                    }

                    // Pack CopyToken (2.4.1.3.19.3): offset - 1 in the high bits, length - 3 in the low bits.
                    int bitCount = GetBitCount(current);
                    int token = ((offset - 1) << (16 - bitCount)) | (length - MinCopyLength);
                    BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(written, 2), (ushort)token);
                    written += 2;
                    flags |= 1 << index;
                    for (int i = 0; i < length; i++)
                    {
                        Insert(chunk, current + i, heads, chain);
                    }

                    current += length;
                }
                else
                {
                    if (written + 1 > ChunkSize)
                    {
                        fits = false;
                        break;
                    }

                    data[written++] = chunk[current];
                    Insert(chunk, current, heads, chain);
                    current++;
                }
            }

            data[flagPosition] = (byte)flags;
        }

        if (fits)
        {
            // CompressedChunkSize (data plus the two header bytes) minus 3 is the data length minus 1.
            BinaryPrimitives.WriteUInt16LittleEndian(output, (ushort)((written - 1) | HeaderSignature | CompressedFlag));
            return written + 2;
        }

        // The tokens need more than 4096 bytes: store the chunk (flag 0).
        BinaryPrimitives.WriteUInt16LittleEndian(output, (ushort)((chunk.Length - 1) | HeaderSignature));
        chunk.CopyTo(data);
        return chunk.Length + 2;
    }

    /// <summary>
    /// Finds the match at <paramref name="current"/> as the Matching pseudocode (2.4.1.3.19.4) does: the longest,
    /// nearest on a tie, among earlier bytes of the chunk, then capped to what the copy token can hold.
    /// </summary>
    /// <returns>The length to copy, 0 if there is no match of at least three bytes.</returns>
    private static int FindMatch(ReadOnlySpan<byte> chunk, int current, ReadOnlySpan<int> heads, int[] chain, out int offset)
    {
        offset = 0;
        if (chunk.Length - current < MinCopyLength)
        {
            return 0;
        }

        int remaining = chunk.Length - current;
        ReadOnlySpan<byte> here = chunk.Slice(current);
        int best = 0;
        int bestCandidate = -1;
        for (int candidate = heads[Hash(chunk, current)]; candidate >= 0; candidate = chain[candidate])
        {
            // Only a candidate that agrees at index best can be longer than best.
            if (best != 0 && chunk[candidate + best] != here[best])
            {
                continue;
            }

            int length = chunk.Slice(candidate).CommonPrefixLength(here);
            if (length > best)
            {
                best = length;
                bestCandidate = candidate;
                if (best == remaining)
                {
                    break;
                }
            }
        }

        if (best < MinCopyLength)
        {
            return 0;
        }

        int maximumLength = (0xFFFF >> GetBitCount(current)) + MinCopyLength;
        offset = current - bestCandidate;
        return Math.Min(best, maximumLength);
    }

    /// <summary>CopyToken Help (2.4.1.3.19.1): the offset field needs ceil(log2(position)) bits, at least 4.</summary>
    private static int GetBitCount(int position)
    {
        return position <= 16 ? 4 : 32 - BitOperations.LeadingZeroCount((uint)(position - 1));
    }

    private static int Hash(ReadOnlySpan<byte> chunk, int position)
    {
        uint value = chunk[position] | ((uint)chunk[position + 1] << 8) | ((uint)chunk[position + 2] << 16);
        return (int)(unchecked(value * 2654435761u) >> (32 - HashBits));
    }

    private static void Insert(ReadOnlySpan<byte> chunk, int position, Span<int> heads, int[] chain)
    {
        if (chunk.Length - position >= MinCopyLength)
        {
            int hash = Hash(chunk, position);
            chain[position] = heads[hash];
            heads[hash] = position;
        }
    }
}
