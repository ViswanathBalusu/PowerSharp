// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;
using PowerSharp.Formats;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// The <c>FlateDecode</c> filter (ISO 32000-2 section 7.4.4, spec 31 FR-IMP-061): the deflate data (RFC 1951) of a zlib stream (RFC 1950).
/// </summary>
/// <remarks>
/// <para>
/// The filter reads the two header bytes itself and gives the deflate data to <see cref="DeflateStream"/>, so a wrong Adler-32 checksum, or none, never
/// matters. Without a valid header the data is tried as raw deflate from its first byte, and then from the third, for a header that is damaged only.
/// </para>
/// <para>
/// At a corruption the bytes decoded before it are kept with PS3106. <see cref="DeflateStream"/> does not say how much of its last read was good, so the
/// data is inflated a second time up to that read and then byte by byte; the last byte before the corruption can still be lost. Data that ends before
/// the final deflate block does is reported with PS3106 too.
/// </para>
/// </remarks>
internal static class FlateFilter
{
    private const int BlockBytes = 32 * 1024;
    private const int ProbeBytes = 4096;

    /// <summary>Decodes a stream.</summary>
    /// <param name="input">The encoded bytes.</param>
    /// <param name="output">Receives the decoded bytes.</param>
    /// <param name="guard">The guard of the import.</param>
    public static void Decode(ReadOnlyMemory<byte> input, FilterOutput output, LimitGuard guard)
    {
        if (input.IsEmpty)
        {
            return;
        }

        byte[] block = ArrayPool<byte>.Shared.Rent(BlockBytes);
        try
        {
            if (HasHeader(input.Span))
            {
                if (Inflate(input[2..], output, block, guard) || output.Length > 0)
                {
                    return;
                }

                // Nothing came out: the bytes that look like a header may be the start of raw deflate data.
                _ = Inflate(input, output, block, guard);
                return;
            }

            int start = Probe(input, block, out bool failed);
            if (failed && input.Length > 2)
            {
                int behind = Probe(input[2..], block, out bool failedBehind);
                if (!failedBehind || behind > start)
                {
                    output.MarkDamaged();
                    input = input[2..];
                }
            }

            _ = Inflate(input, output, block, guard);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
        }
    }

    // RFC 1950 section 2.2: compression method 8, a window of at most 32 KiB, a check value that makes the pair a multiple of 31, no preset dictionary.
    private static bool HasHeader(ReadOnlySpan<byte> data)
    {
        return data.Length >= 2
            && (data[0] & 0x0F) == 8
            && data[0] >> 4 <= 7
            && ((data[0] << 8) | data[1]) % 31 == 0
            && (data[1] & 0x20) == 0;
    }

    // Inflates the start of the data and returns how many bytes came out.
    private static int Probe(ReadOnlyMemory<byte> data, byte[] block, out bool failed)
    {
        using var source = new EncodedDataStream(data);
        using var inflater = new DeflateStream(source, CompressionMode.Decompress);
        int total = 0;
        failed = false;
        try
        {
            while (total < ProbeBytes)
            {
                int read = inflater.Read(block, 0, 256);
                if (read == 0)
                {
                    failed = source.WasExhausted;
                    break;
                }

                total += read;
            }
        }
        catch (InvalidDataException)
        {
            failed = true;
        }

        return total;
    }

    // Returns false when the data is corrupt.
    private static bool Inflate(ReadOnlyMemory<byte> data, FilterOutput output, byte[] block, LimitGuard guard)
    {
        using var source = new EncodedDataStream(data);
        using var inflater = new DeflateStream(source, CompressionMode.Decompress);
        long produced = 0;
        try
        {
            while (true)
            {
                guard.Tick();
                int read = inflater.Read(block, 0, BlockBytes);
                if (read == 0)
                {
                    break;
                }

                produced += read;
                if (!output.Write(block.AsSpan(0, read)))
                {
                    return true;
                }
            }
        }
        catch (InvalidDataException)
        {
            output.MarkDamaged();
            Recover(data, produced, output, block, guard);
            return false;
        }

        if (source.WasExhausted)
        {
            output.MarkDamaged();
        }

        return true;
    }

    // Inflates again with the same reads up to the one that failed, and from there byte by byte.
    private static void Recover(ReadOnlyMemory<byte> data, long produced, FilterOutput output, byte[] block, LimitGuard guard)
    {
        using var source = new EncodedDataStream(data);
        using var inflater = new DeflateStream(source, CompressionMode.Decompress);
        try
        {
            long skipped = 0;
            while (skipped < produced)
            {
                guard.Tick();
                int read = inflater.Read(block, 0, BlockBytes);
                if (read == 0)
                {
                    return;
                }

                skipped += read;
            }

            while (inflater.Read(block, 0, 1) == 1 && output.WriteByte(block[0]))
            {
                guard.Tick();
            }
        }
        catch (InvalidDataException)
        {
            // The corruption: everything before it is written.
        }
    }

    // The encoded bytes as a stream that remembers whether more were asked for than there are.
    private sealed class EncodedDataStream(ReadOnlyMemory<byte> data) : Stream
    {
        private int _position;

        public bool WasExhausted { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int count = Math.Min(buffer.Length, data.Length - _position);
            if (count == 0)
            {
                WasExhausted |= buffer.Length > 0;
                return 0;
            }

            data.Span.Slice(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
