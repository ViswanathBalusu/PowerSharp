// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Numerics;

namespace PowerSharp.Vba.Compression;

/// <summary>
/// Decompresses a [MS-OVBA] 2.4.1 CompressedContainer (FR-VBA-010 to FR-VBA-012, FR-VBA-014).
/// </summary>
/// <remarks>
/// <para>
/// A container is the signature byte 0x01 followed by chunks. Each chunk starts with a two-byte header
/// (the chunk size minus 3 in the low 12 bits, the signature 0b011 in bits 12 to 14, the flag in bit 15)
/// and holds either 4096 raw bytes (flag 0) or token sequences (flag 1). A token sequence is a flag byte
/// followed by up to eight tokens, least significant flag bit first: a literal is one byte, a copy token
/// is a little-endian 16-bit value whose length and offset fields share its 16 bits in a split that depends
/// on how many bytes of the current 4096-byte chunk are already decompressed.
/// </para>
/// <para>
/// Every read of the input and every write or copy to the output is bounds-checked before it happens, and
/// the output buffer is sized from validated quantities only (FR-VBA-181). Any violation raises
/// <see cref="InvalidDataException"/> whose message starts with <c>PS3301</c>. The diagnostic
/// infrastructure of epic E05 and <c>CorruptDocumentException</c> (spec 01 section 7) do not exist yet; when
/// they do, <see cref="Corrupt"/> is the single place to switch.
/// </para>
/// <para>
/// The loop works on spans and indices and allocates nothing per token or per chunk; the output lives in a
/// buffer rented from <see cref="ArrayPool{T}.Shared"/> (FR-VBA-014).
/// </para>
/// </remarks>
internal static class VbaDecompressor
{
    /// <summary>The diagnostic code of a corrupt compression stream (spec 33 section 8.2).</summary>
    internal const string DiagnosticCode = "PS3301";

    /// <summary>The number of decompressed bytes in every chunk but the last.</summary>
    internal const int ChunkSize = 4096;

    private const byte SignatureByte = 0x01;
    private const int HeaderSignature = 0b011;
    private const int MinCopyLength = 3;
    private const int MaxChunkBytes = ChunkSize + 2;

    /// <summary>
    /// Returns the most bytes a compressed container of at most <paramref name="maxSourceBytes"/> decompressed bytes can have: the
    /// signature byte and, per 4096-byte chunk, a header and at most 4096 stored bytes.
    /// </summary>
    /// <param name="maxSourceBytes">The decompressed bound.</param>
    /// <returns>The compressed bound.</returns>
    internal static long MaxCompressedBytes(long maxSourceBytes)
    {
        return 1 + (((maxSourceBytes + ChunkSize - 1) / ChunkSize) * MaxChunkBytes);
    }

    /// <summary>
    /// Decompresses <paramref name="input"/>, a complete CompressedContainer, into a pooled buffer.
    /// </summary>
    /// <param name="input">The container: the signature byte and all chunks, up to the end of the stream.</param>
    /// <param name="maxOutputBytes">The largest decompressed size accepted.</param>
    /// <param name="maxExpansionRatio">The largest decompressed size per compressed byte accepted.</param>
    /// <returns>The decompressed bytes. The caller disposes the result.</returns>
    /// <exception cref="InvalidDataException">
    /// The container is corrupt or exceeds a limit (<c>PS3301</c>): wrong signature byte, truncated header or
    /// token, bad chunk signature, a chunk that overruns the input, a copy offset before the chunk start, a chunk
    /// that decompresses beyond 4096 bytes, or a size beyond a limit.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not positive.</exception>
    internal static VbaDecompressedBuffer Decompress(
        ReadOnlySpan<byte> input,
        long maxOutputBytes = VbaLimits.MaxDecompressedStreamBytes,
        int maxExpansionRatio = VbaLimits.MaxExpansionRatio)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxOutputBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxExpansionRatio);

        if (input.IsEmpty)
        {
            throw Corrupt("the container is empty; the signature byte 0x01 is missing", 0);
        }

        if (input[0] != SignatureByte)
        {
            throw Corrupt("the container does not start with the signature byte 0x01", 0);
        }

        // The buffer never grows beyond the limit plus one chunk: the limit is checked after every chunk.
        long maxBuffer = Math.Min(maxOutputBytes, Array.MaxLength - ChunkSize) + ChunkSize;
        long wanted = Math.Max(ChunkSize, (long)Math.Min(input.Length, 1 << 20) * 4);
        byte[] buffer = ArrayPool<byte>.Shared.Rent((int)Math.Min(maxBuffer, wanted));
        int length = 0;
        bool succeeded = false;
        try
        {
            int position = 1;
            while (position < input.Length)
            {
                int headerPosition = position;
                if (input.Length - position < 2)
                {
                    throw Corrupt("the chunk header is truncated", headerPosition);
                }

                ushort header = BinaryPrimitives.ReadUInt16LittleEndian(input.Slice(position, 2));
                if (((header >> 12) & 0b111) != HeaderSignature)
                {
                    throw Corrupt("the chunk header signature is not 0b011", headerPosition);
                }

                bool compressed = (header & 0x8000) != 0;
                int dataLength = (header & 0x0FFF) + 1;
                int dataStart = position + 2;
                if (dataLength > input.Length - dataStart)
                {
                    throw Corrupt("the chunk size overruns the input", headerPosition);
                }

                ReadOnlySpan<byte> data = input.Slice(dataStart, dataLength);
                position = dataStart + dataLength;

                if (buffer.Length - length < ChunkSize)
                {
                    buffer = Grow(buffer, length, maxBuffer);
                }

                Span<byte> chunkOutput = buffer.AsSpan(length, ChunkSize);
                int produced;
                if (compressed)
                {
                    produced = DecodeChunk(data, chunkOutput, dataStart);
                }
                else
                {
                    // A raw chunk holds 4096 bytes. FR-VBA-011 lets the last chunk be shorter.
                    if (dataLength != ChunkSize && position != input.Length)
                    {
                        throw Corrupt("a stored chunk that is not the last one does not hold 4096 bytes", headerPosition);
                    }

                    data.CopyTo(chunkOutput);
                    produced = dataLength;
                }

                length += produced;
                if (length > maxOutputBytes)
                {
                    throw Corrupt(
                        string.Create(CultureInfo.InvariantCulture, $"the decompressed size exceeds the limit of {maxOutputBytes} bytes"),
                        headerPosition);
                }

                if (length > (long)position * maxExpansionRatio)
                {
                    throw Corrupt(
                        string.Create(CultureInfo.InvariantCulture, $"the expansion ratio exceeds the limit of {maxExpansionRatio}:1"),
                        headerPosition);
                }
            }

            succeeded = true;
            return new VbaDecompressedBuffer(buffer, length);
        }
        finally
        {
            if (!succeeded)
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }

    /// <summary>Decodes the token sequences of one compressed chunk (MS-OVBA 2.4.1.3.2 and 2.4.1.3.4).</summary>
    /// <param name="data">The chunk data after the two-byte header.</param>
    /// <param name="output">The 4096 bytes this chunk may decompress into.</param>
    /// <param name="inputOffset">The offset of <paramref name="data"/> in the container, for messages.</param>
    /// <returns>The number of bytes written to <paramref name="output"/>.</returns>
    private static int DecodeChunk(ReadOnlySpan<byte> data, Span<byte> output, int inputOffset)
    {
        int read = 0;
        int written = 0;
        while (read < data.Length)
        {
            byte flags = data[read++];
            for (int index = 0; index < 8 && read < data.Length; index++)
            {
                if ((flags & (1 << index)) == 0)
                {
                    if (written >= ChunkSize)
                    {
                        throw Corrupt("the chunk decompresses to more than 4096 bytes", inputOffset + read - 1);
                    }

                    output[written++] = data[read++];
                    continue;
                }

                if (data.Length - read < 2)
                {
                    throw Corrupt("a copy token is truncated", inputOffset + read);
                }

                int tokenPosition = inputOffset + read;
                int token = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(read, 2));
                read += 2;

                if (written == 0)
                {
                    throw Corrupt("a copy token occurs before any byte of its chunk is decompressed", tokenPosition);
                }

                // CopyToken Help (2.4.1.3.19.1): the offset field needs ceil(log2(written)) bits, at least 4.
                int bitCount = written <= 16 ? 4 : 32 - BitOperations.LeadingZeroCount((uint)(written - 1));
                int lengthMask = 0xFFFF >> bitCount;
                int length = (token & lengthMask) + MinCopyLength;
                int offset = (token >> (16 - bitCount)) + 1;

                if (offset > written)
                {
                    throw Corrupt("a copy token points before the start of its chunk", tokenPosition);
                }

                if (length > ChunkSize - written)
                {
                    throw Corrupt("a copy token makes the chunk decompress to more than 4096 bytes", tokenPosition);
                }

                int source = written - offset;
                if (offset >= length)
                {
                    output.Slice(source, length).CopyTo(output.Slice(written, length));
                }
                else
                {
                    // The sequence overlaps its own output (a run): copy byte by byte, in order.
                    for (int i = 0; i < length; i++)
                    {
                        output[written + i] = output[source + i];
                    }
                }

                written += length;
            }
        }

        return written;
    }

    private static byte[] Grow(byte[] buffer, int length, long maxBuffer)
    {
        long wanted = Math.Max((long)length + ChunkSize, Math.Min((long)buffer.Length * 2, maxBuffer));
        byte[] larger = ArrayPool<byte>.Shared.Rent((int)wanted);
        buffer.AsSpan(0, length).CopyTo(larger);
        ArrayPool<byte>.Shared.Return(buffer);
        return larger;
    }

    private static InvalidDataException Corrupt(string reason, int inputOffset)
    {
        return new InvalidDataException(string.Create(
            CultureInfo.InvariantCulture,
            $"{DiagnosticCode}: VBA compression stream is corrupt: {reason} (input offset {inputOffset})."));
    }
}
