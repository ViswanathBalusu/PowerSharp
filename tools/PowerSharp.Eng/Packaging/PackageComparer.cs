// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace PowerSharp.Eng.Packaging;

/// <summary>How an entry of a package differs between two pack runs.</summary>
internal enum PackageDifferenceKind
{
    /// <summary>A package file exists in the first folder only.</summary>
    PackageMissingInSecond,

    /// <summary>A package file exists in the second folder only.</summary>
    PackageMissingInFirst,

    /// <summary>An entry exists in the first package only.</summary>
    EntryMissingInSecond,

    /// <summary>An entry exists in the second package only.</summary>
    EntryMissingInFirst,

    /// <summary>An entry exists in both packages with different content (different SHA-256).</summary>
    ContentDiffers,
}

/// <summary>One difference found by <see cref="PackageComparer"/>.</summary>
/// <param name="Package">The file name of the package, for example <c>PowerSharp.0.1.0-ci.7.nupkg</c>.</param>
/// <param name="Entry">The entry name inside the package; empty when a whole package is missing.</param>
/// <param name="Kind">What differs.</param>
/// <param name="Detail">A short description with the two hashes for <see cref="PackageDifferenceKind.ContentDiffers"/>.</param>
internal sealed record PackageDifference(string Package, string Entry, PackageDifferenceKind Kind, string Detail)
{
    /// <summary>The line the command prints.</summary>
    public override string ToString()
    {
        return Entry.Length == 0 ? $"{Package}: {Detail}" : $"{Package}: {Entry}: {Detail}";
    }
}

/// <summary>The outcome of comparing two pack runs.</summary>
internal sealed class PackageComparison
{
    public PackageComparison(int packagesCompared, IReadOnlyList<PackageDifference> differences)
    {
        PackagesCompared = packagesCompared;
        Differences = differences;
    }

    /// <summary>The number of package files that exist in both runs and were compared entry by entry.</summary>
    public int PackagesCompared { get; }

    /// <summary>Every difference, ordered by package and entry name.</summary>
    public IReadOnlyList<PackageDifference> Differences { get; }

    /// <summary>True when the two runs have the same packages with the same entries and the same contents.</summary>
    public bool AreIdentical => Differences.Count == 0;
}

/// <summary>
/// Compares the packages of two pack runs (FR-PLT-043, T02.06.02): the entry lists and the SHA-256 of every entry.
/// Zip time stamps, the order of the entries and the compression are not part of a package's contents and are not
/// compared. Exactly one thing is ignored besides: the OPC core-properties entry
/// (<c>package/services/metadata/core-properties/&lt;name&gt;.psmdcp</c>), whose name NuGet generates, and the ID and
/// target of its relationship in <c>_rels/.rels</c>, which carry that name. The content of the core-properties entry is
/// still compared. Both the <c>.nupkg</c> and the <c>.snupkg</c> files of a folder take part.
/// </summary>
internal static class PackageComparer
{
    private const string CorePropertiesFolder = "package/services/metadata/core-properties/";
    private const string CorePropertiesPlaceholder = CorePropertiesFolder + "<core-properties>.psmdcp";
    private const string RelationshipsEntry = "_rels/.rels";
    private const string CorePropertiesRelationshipType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string RelationshipIdPlaceholder = "<core-properties-id>";
    private const string RelationshipTargetPlaceholder = "/" + CorePropertiesPlaceholder;

    private static readonly string[] s_packageExtensions = [".nupkg", ".snupkg"];

    /// <summary>Compares the package files of two folders, matching them by file name.</summary>
    public static PackageComparison CompareFolders(string firstFolder, string secondFolder)
    {
        SortedDictionary<string, string> first = ListPackages(firstFolder);
        SortedDictionary<string, string> second = ListPackages(secondFolder);
        List<PackageDifference> differences = [];
        int compared = 0;

        foreach (string name in first.Keys.Union(second.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            bool inFirst = first.TryGetValue(name, out string? firstFile);
            bool inSecond = second.TryGetValue(name, out string? secondFile);
            if (!inSecond)
            {
                differences.Add(new PackageDifference(name, string.Empty, PackageDifferenceKind.PackageMissingInSecond, "package exists only in " + firstFolder));
            }
            else if (!inFirst)
            {
                differences.Add(new PackageDifference(name, string.Empty, PackageDifferenceKind.PackageMissingInFirst, "package exists only in " + secondFolder));
            }
            else
            {
                compared++;
                differences.AddRange(ComparePackages(name, firstFile!, secondFile!));
            }
        }

        return new PackageComparison(compared, differences);
    }

    /// <summary>Compares two package files. <paramref name="name"/> is only used to label the differences.</summary>
    public static IReadOnlyList<PackageDifference> ComparePackages(string name, string firstFile, string secondFile)
    {
        SortedDictionary<string, string> first = Fingerprint(firstFile);
        SortedDictionary<string, string> second = Fingerprint(secondFile);
        List<PackageDifference> differences = [];

        foreach (string entry in first.Keys.Union(second.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            bool inFirst = first.TryGetValue(entry, out string? firstHash);
            bool inSecond = second.TryGetValue(entry, out string? secondHash);
            if (!inSecond)
            {
                differences.Add(new PackageDifference(name, entry, PackageDifferenceKind.EntryMissingInSecond, "entry exists only in the first package"));
            }
            else if (!inFirst)
            {
                differences.Add(new PackageDifference(name, entry, PackageDifferenceKind.EntryMissingInFirst, "entry exists only in the second package"));
            }
            else if (!string.Equals(firstHash, secondHash, StringComparison.Ordinal))
            {
                differences.Add(new PackageDifference(name, entry, PackageDifferenceKind.ContentDiffers, $"content differs (SHA-256 {firstHash} and {secondHash})"));
            }
        }

        return differences;
    }

    /// <summary>The normalized entry name mapped to the SHA-256 (lower-case hex) of the normalized content.</summary>
    private static SortedDictionary<string, string> Fingerprint(string packageFile)
    {
        SortedDictionary<string, string> entries = new(StringComparer.Ordinal);
        using ZipArchive archive = ZipFile.OpenRead(packageFile);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string name = entry.FullName;
            bool isCoreProperties = IsCorePropertiesEntry(name);
            string key = isCoreProperties ? CorePropertiesPlaceholder : name;
            if (entries.ContainsKey(key))
            {
                throw new InvalidDataException($"{packageFile}: more than one entry is named '{key}'");
            }

            using Stream stream = entry.Open();
            string hash = string.Equals(name, RelationshipsEntry, StringComparison.Ordinal)
                ? HashNormalizedRelationships(stream)
                : Convert.ToHexStringLower(SHA256.HashData(stream));
            entries.Add(key, hash);
        }

        return entries;
    }

    private static bool IsCorePropertiesEntry(string name)
    {
        return name.StartsWith(CorePropertiesFolder, StringComparison.Ordinal)
            && name.EndsWith(".psmdcp", StringComparison.Ordinal)
            && name.IndexOf('/', CorePropertiesFolder.Length) < 0;
    }

    /// <summary>
    /// Hashes <c>_rels/.rels</c> with the core-properties relationship's ID and target replaced by placeholders. The
    /// relationships are sorted, so their order does not matter. Any other relationship, and any other attribute, takes
    /// part in the hash as it is.
    /// </summary>
    private static string HashNormalizedRelationships(Stream stream)
    {
        var document = XDocument.Load(stream);
        StringBuilder text = new();
        List<string> lines = [];
        foreach (XElement relationship in document.Descendants().Where(static e => e.Name.LocalName == "Relationship"))
        {
            bool isCoreProperties = string.Equals((string?)relationship.Attribute("Type"), CorePropertiesRelationshipType, StringComparison.Ordinal);
            string id = isCoreProperties ? RelationshipIdPlaceholder : (string?)relationship.Attribute("Id") ?? string.Empty;
            string target = isCoreProperties ? RelationshipTargetPlaceholder : (string?)relationship.Attribute("Target") ?? string.Empty;
            string type = (string?)relationship.Attribute("Type") ?? string.Empty;
            string mode = (string?)relationship.Attribute("TargetMode") ?? string.Empty;
            lines.Add(string.Join('|', type, target, id, mode));
        }

        lines.Sort(StringComparer.Ordinal);
        foreach (string line in lines)
        {
            text.Append(line).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static SortedDictionary<string, string> ListPackages(string folder)
    {
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"package folder not found: {folder}");
        }

        SortedDictionary<string, string> packages = new(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly))
        {
            string extension = Path.GetExtension(file);
            if (s_packageExtensions.Any(e => string.Equals(e, extension, StringComparison.OrdinalIgnoreCase)))
            {
                packages.Add(Path.GetFileName(file), file);
            }
        }

        return packages;
    }

    /// <summary>The count and the word, for messages.</summary>
    internal static string Plural(int count, string singular)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{count} {singular}{(count == 1 ? string.Empty : "s")}");
    }
}
