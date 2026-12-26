// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Samples.Import;

/// <summary>
/// The hash of what a saved deck shows, for the check of the samples. It leaves out how the parts are compressed, and the document properties and tags, which hold the time and the version of the library.
/// </summary>
internal static class DeckHash
{
    /// <summary>Hashes the names and the contents of the parts of a file.</summary>
    /// <param name="path">The path of the PPTX file.</param>
    /// <returns>The first 16 hexadecimal digits.</returns>
    public static string Of(string path)
    {
        using ZipArchive package = ZipFile.OpenRead(path);
        return Convert.ToHexStringLower(Of(package))[..16];
    }

    private static byte[] Of(ZipArchive package)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (ZipArchiveEntry part in package.Entries.OrderBy(static entry => entry.FullName, StringComparer.Ordinal))
        {
            if (part.FullName.StartsWith("docProps/", StringComparison.Ordinal) || part.FullName.StartsWith("ppt/tags/", StringComparison.Ordinal))
            {
                continue;
            }

            using Stream content = part.Open();
            hash.AppendData(Encoding.UTF8.GetBytes(part.FullName));

            // The workbook of a chart is a package too.
            if (part.FullName.EndsWith(".xlsx", StringComparison.Ordinal))
            {
                using var workbook = new ZipArchive(content, ZipArchiveMode.Read);
                hash.AppendData(Of(workbook));
            }
            else
            {
                hash.AppendData(SHA256.HashData(content));
            }
        }

        return hash.GetHashAndReset();
    }
}
