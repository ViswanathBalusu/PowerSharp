// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Eng.Native;

/// <summary>The result of comparing the same artifact built twice.</summary>
/// <param name="Name">The file name of the artifact.</param>
/// <param name="Identical">True when both files have the same length and the same bytes.</param>
/// <param name="LengthA">The size of the first file.</param>
/// <param name="LengthB">The size of the second file.</param>
/// <param name="Sha256A">The SHA-256 of the first file, as lowercase hex.</param>
/// <param name="Sha256B">The SHA-256 of the second file, as lowercase hex.</param>
/// <param name="FirstDifference">The offset of the first byte that differs, or -1 when the files are identical.</param>
internal sealed record ArtifactComparison(string Name, bool Identical, long LengthA, long LengthB, string Sha256A, string Sha256B, long FirstDifference)
{
    /// <summary>One line for the log.</summary>
    public override string ToString()
    {
        return Identical
            ? $"{Name}: identical, {LengthA} bytes, sha256 {Sha256A}"
            : $"{Name}: DIFFERENT, {LengthA} and {LengthB} bytes, sha256 {Sha256A} and {Sha256B}, first difference at offset {FirstDifference}";
    }
}

/// <summary>Byte-for-byte comparison of two builds of one artifact (FR-PLT-033).</summary>
internal static class ArtifactComparer
{
    private const int BufferSize = 81920;

    /// <summary>Compares two files. Streams both of them once, so the size of the library does not matter.</summary>
    public static ArtifactComparison Compare(string name, string pathA, string pathB)
    {
        using FileStream streamA = File.OpenRead(pathA);
        using FileStream streamB = File.OpenRead(pathB);
        return Compare(name, streamA, streamB);
    }

    /// <summary>Compares two byte sequences.</summary>
    public static ArtifactComparison Compare(string name, ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        using MemoryStream streamA = new(a.ToArray());
        using MemoryStream streamB = new(b.ToArray());
        return Compare(name, streamA, streamB);
    }

    private static ArtifactComparison Compare(string name, Stream a, Stream b)
    {
        using var hashA = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var hashB = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] bufferA = new byte[BufferSize];
        byte[] bufferB = new byte[BufferSize];
        long offset = 0;
        long firstDifference = -1;
        bool endA = false;
        bool endB = false;

        while (!(endA && endB))
        {
            int readA = endA ? 0 : ReadBlock(a, bufferA);
            int readB = endB ? 0 : ReadBlock(b, bufferB);
            endA |= readA < BufferSize;
            endB |= readB < BufferSize;

            hashA.AppendData(bufferA, 0, readA);
            hashB.AppendData(bufferB, 0, readB);

            if (firstDifference < 0)
            {
                int common = Math.Min(readA, readB);
                int mismatch = bufferA.AsSpan(0, common).CommonPrefixLength(bufferB.AsSpan(0, common));
                if (mismatch < common)
                {
                    firstDifference = offset + mismatch;
                }
                else if (readA != readB)
                {
                    firstDifference = offset + common;
                }
            }

            offset += Math.Max(readA, readB);
        }

        string sha256A = Convert.ToHexStringLower(hashA.GetHashAndReset());
        string sha256B = Convert.ToHexStringLower(hashB.GetHashAndReset());
        bool identical = firstDifference < 0 && string.Equals(sha256A, sha256B, StringComparison.Ordinal);
        return new ArtifactComparison(name, identical, a.Length, b.Length, sha256A, sha256B, firstDifference);
    }

    private static int ReadBlock(Stream stream, byte[] buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = stream.Read(buffer, total, buffer.Length - total);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }
}

/// <summary>Finds checkout paths that a build left in an artifact, which is the usual reason for a difference.</summary>
internal static class PathLeakScanner
{
    /// <summary>
    /// Returns the folders from <paramref name="folders"/> whose path occurs in <paramref name="data"/> as UTF-8 or UTF-16 text,
    /// written with either kind of directory separator.
    /// </summary>
    public static IReadOnlyList<string> FindLeaks(ReadOnlySpan<byte> data, IEnumerable<string> folders)
    {
        List<string> leaks = [];
        foreach (string folder in folders)
        {
            string backslashes = folder.Replace('/', '\\');
            string slashes = folder.Replace('\\', '/');
            foreach (string spelling in new[] { backslashes, slashes }.Distinct(StringComparer.Ordinal))
            {
                if (data.IndexOf(Encoding.UTF8.GetBytes(spelling)) >= 0 || data.IndexOf(Encoding.Unicode.GetBytes(spelling)) >= 0)
                {
                    leaks.Add(folder);
                    break;
                }
            }
        }

        return leaks;
    }
}
