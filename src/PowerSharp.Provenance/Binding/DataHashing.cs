// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace PowerSharp.Provenance.Binding;

/// <summary>The hash computation of the data hash assertion: every byte of the asset except the exclusion ranges.</summary>
internal static class DataHashing
{
    private const int BufferSize = 81920;

    /// <summary>Maps the C2PA hash algorithm identifier to an algorithm; only the SHA-2 family is allowed.</summary>
    public static bool TryGetAlgorithm(string? identifier, out HashAlgorithmName algorithm)
    {
        switch (identifier)
        {
            case "sha256":
                algorithm = HashAlgorithmName.SHA256;
                return true;
            case "sha384":
                algorithm = HashAlgorithmName.SHA384;
                return true;
            case "sha512":
                algorithm = HashAlgorithmName.SHA512;
                return true;
            default:
                algorithm = default;
                return false;
        }
    }

    /// <summary>Checks that the ranges increase by start, do not overlap and (when the length is known) lie inside the asset.</summary>
    public static bool AreValid(IReadOnlyList<DataHashRange> ranges, long assetLength)
    {
        long previousEnd = 0;
        foreach (DataHashRange range in ranges)
        {
            if (range.Start < previousEnd || (assetLength >= 0 && range.End > assetLength))
            {
                return false;
            }

            previousEnd = range.End;
        }

        return true;
    }

    /// <summary>Hashes a buffer without the (valid) ranges.</summary>
    public static byte[] Compute(HashAlgorithmName algorithm, ReadOnlySpan<byte> asset, IReadOnlyList<DataHashRange> ranges)
    {
        using var hash = IncrementalHash.CreateHash(algorithm);
        long position = 0;
        foreach (DataHashRange range in ranges)
        {
            hash.AppendData(asset[(int)position..(int)range.Start]);
            position = range.End;
        }

        hash.AppendData(asset[(int)position..]);
        return hash.GetHashAndReset();
    }

    /// <summary>
    /// Hashes a stream from its current position without the (valid) ranges, which are relative to that position.
    /// </summary>
    /// <returns>The digest, or <see langword="null"/> when the stream ends before the end of the last range.</returns>
    public static byte[]? Compute(HashAlgorithmName algorithm, Stream asset, IReadOnlyList<DataHashRange> ranges)
    {
        using var hash = IncrementalHash.CreateHash(algorithm);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            long position = 0;
            foreach (DataHashRange range in ranges)
            {
                if (!Copy(asset, range.Start - position, hash, buffer) || !Copy(asset, range.Length, null, buffer))
                {
                    return null;
                }

                position = range.End;
            }

            int read;
            while ((read = asset.Read(buffer, 0, buffer.Length)) > 0)
            {
                hash.AppendData(buffer, 0, read);
            }

            return hash.GetHashAndReset();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static bool Copy(Stream stream, long count, IncrementalHash? hash, byte[] buffer)
    {
        while (count > 0)
        {
            int read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, count));
            if (read == 0)
            {
                return false;
            }

            hash?.AppendData(buffer, 0, read);
            count -= read;
        }

        return true;
    }
}
