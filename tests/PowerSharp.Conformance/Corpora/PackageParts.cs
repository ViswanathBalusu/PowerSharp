// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;

namespace PowerSharp.Conformance.Corpora;

/// <summary>Reads the parts of a package without the library.</summary>
internal static class PackageParts
{
    /// <summary>Gives the name and the bytes of every entry below a folder.</summary>
    public static IEnumerable<(string Name, byte[] Data)> Under(byte[] package, string folder)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        foreach (ZipArchiveEntry entry in zip.Entries.Where(entry => entry.FullName.StartsWith(folder, StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            yield return (entry.FullName, copy.ToArray());
        }
    }
}
