// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>How <see cref="PngInflate.TryInflate"/> ended.</summary>
internal enum PngInflateStatus
{
    /// <summary>The zlib stream was inflated and is within the limit.</summary>
    Ok,

    /// <summary>The zlib stream is invalid.</summary>
    Corrupt,

    /// <summary>The stream would inflate to more than the limit; nothing past the limit was produced.</summary>
    TooLarge,
}

/// <summary>
/// Inflates the zlib stream of an ancillary chunk (iCCP, zTXt, iTXt) within a byte limit, so that a compressed bomb in a small chunk
/// cannot grow past <c>MaxIccBytes</c> or <c>MaxDecodedTextBytes</c> (FR-IMG-218, FR-IMG-222, FR-IMG-701).
/// </summary>
internal static class PngInflate
{
    private const int BufferBytes = 4096;

    /// <summary>
    /// Inflates a zlib stream and stops as soon as the output would exceed <paramref name="maxBytes"/>: the inflater is never asked for more
    /// than one byte past the limit.
    /// </summary>
    /// <param name="compressed">The zlib stream.</param>
    /// <param name="maxBytes">The most inflated bytes that are acceptable; at least 0.</param>
    /// <param name="output">The inflated bytes when the result is <see cref="PngInflateStatus.Ok"/>; empty otherwise.</param>
    /// <returns>How the inflation ended.</returns>
    internal static PngInflateStatus TryInflate(ReadOnlySpan<byte> compressed, long maxBytes, out byte[] output)
    {
        output = [];
        if (compressed.IsEmpty)
        {
            return PngInflateStatus.Corrupt;
        }

        byte[] source = compressed.ToArray();
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferBytes);
        try
        {
            using var input = new MemoryStream(source, writable: false);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var result = new MemoryStream();
            long total = 0;
            while (true)
            {
                int want = (int)Math.Min(buffer.Length, maxBytes + 1 - total);
                int read = zlib.Read(buffer, 0, want);
                if (read <= 0)
                {
                    break;
                }

                total += read;
                if (total > maxBytes)
                {
                    return PngInflateStatus.TooLarge;
                }

                result.Write(buffer, 0, read);
            }

            output = result.ToArray();
            return PngInflateStatus.Ok;
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            return PngInflateStatus.Corrupt;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
