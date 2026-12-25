// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Manifest;

// The comparison of the manifest with the ZIP archive and the reconstruction of a manifest that is missing or damaged (FR-ODP-004, FR-ODP-007).
internal static partial class ManifestReader
{
    private const string OfficeNamespace = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string MathMlNamespace = "http://www.w3.org/1998/Math/MathML";
    private const string OdfMediaTypePrefix = "application/vnd.oasis.opendocument.";
    private const string ContentFileName = "content.xml";
    private const string MetaInfPrefix = "META-INF/";

    // The media types that producers write in manifests for the files of a presentation, by extension. Anything else is left empty: an
    // empty media type is what the format asks for a file whose type is not known.
    private static readonly Dictionary<string, string> s_extensionMediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".xml"] = "text/xml",
        [".rdf"] = "application/rdf+xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".bmp"] = "image/bmp",
        [".tif"] = "image/tiff",
        [".tiff"] = "image/tiff",
        [".svg"] = "image/svg+xml",
        [".webp"] = "image/webp",
        [".wmf"] = "image/x-wmf",
        [".emf"] = "image/x-emf",
        [".svm"] = "image/x-svm",
        [".mp3"] = "audio/mpeg",
        [".wav"] = "audio/wav",
        [".ogg"] = "audio/ogg",
        [".oga"] = "audio/ogg",
        [".flac"] = "audio/flac",
        [".m4a"] = "audio/mp4",
        [".mp4"] = "video/mp4",
        [".m4v"] = "video/mp4",
        [".mpg"] = "video/mpeg",
        [".mpeg"] = "video/mpeg",
        [".ogv"] = "video/ogg",
        [".webm"] = "video/webm",
        [".mov"] = "video/quicktime",
        [".avi"] = "video/x-msvideo",
        [".ttf"] = "font/ttf",
        [".otf"] = "font/otf",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
    };

    /// <summary>
    /// Compares the entries of a parsed manifest with the ZIP archive and makes the manifest of the package (FR-ODP-004).
    /// </summary>
    /// <param name="zip">The reader of the archive.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="parse">The result of <see cref="Parse"/>.</param>
    /// <param name="packageMediaType">The media type of the package, for the root entry when the manifest has none.</param>
    /// <returns>The manifest to use; see <see cref="OdfManifest"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A part read to infer a media type exceeds an XML or archive limit (PS0511).</exception>
    public static OdfManifest Reconcile(ZipPackageReader zip, OperationScope scope, OdfManifestParse parse, string packageMediaType)
    {
        ArgumentNullException.ThrowIfNull(zip);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(parse);
        ArgumentNullException.ThrowIfNull(packageMediaType);

        ImmutableArray<ManifestEntry>.Builder entries = ImmutableArray.CreateBuilder<ManifestEntry>();
        if (parse.Status != OdfManifestStatus.Parsed)
        {
            var location = new DiagnosticLocation(PartName: OdfFormatDetection.ManifestEntryName, Line: parse.ErrorLine, Column: parse.ErrorColumn);
            scope.Diagnostics.Report(DiagnosticDescriptors.ManifestMissing, location);
            entries.Add(new ManifestEntry(ManifestEntry.RootPath, packageMediaType, IsInferred: true));
            InferEntries(zip, scope, null, entries);
            return new OdfManifest(null, true, entries.ToImmutable(), []);
        }

        var names = new HashSet<string>(zip.Entries.Count, StringComparer.Ordinal);
        foreach (ZipPackageEntry zipEntry in zip.Entries)
        {
            names.Add(zipEntry.Name);
        }

        var listed = new HashSet<string>(parse.Entries.Length, StringComparer.Ordinal);
        string[]? sortedNames = null;
        ImmutableArray<string>.Builder absent = ImmutableArray.CreateBuilder<string>();
        bool hasRoot = false;
        foreach (ManifestEntry entry in parse.Entries)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            listed.Add(entry.FullPath);
            hasRoot |= entry.IsRoot;
            if (!entry.IsRoot && !IsPresent(entry, names, ref sortedNames))
            {
                absent.Add(entry.FullPath);
                scope.Diagnostics.Report(
                    DiagnosticDescriptors.ManifestAndZIPEntriesDisagree,
                    new DiagnosticLocation(PartName: entry.FullPath),
                    deduplicationKey: "listed-absent");
                continue;
            }

            entries.Add(entry);
        }

        if (!hasRoot)
        {
            entries.Insert(0, new ManifestEntry(ManifestEntry.RootPath, packageMediaType, parse.Version, IsInferred: true));
        }

        InferEntries(zip, scope, listed, entries);
        return new OdfManifest(parse.Version, false, entries.ToImmutable(), absent.ToImmutable()) { EncryptedKeys = parse.EncryptedKeys };
    }

    // A listed file is present when the archive has an item of that name (readable or not: why it cannot be read was reported when the archive
    // was opened); a listed directory is present when the archive has an item at or below it.
    private static bool IsPresent(ManifestEntry entry, HashSet<string> names, ref string[]? sortedNames)
    {
        if (!entry.IsDirectory)
        {
            return names.Contains(entry.FullPath);
        }

        if (sortedNames is null)
        {
            var sorted = new List<string>(names);
            sorted.Sort(StringComparer.Ordinal);
            sortedNames = [.. sorted];
        }

        int index = Array.BinarySearch(sortedNames, entry.FullPath, StringComparer.Ordinal);
        if (index >= 0)
        {
            return true;
        }

        index = ~index;
        return index < sortedNames.Length && sortedNames[index].StartsWith(entry.FullPath, StringComparison.Ordinal);
    }

    // Adds an inferred entry for every file of the archive that the manifest does not list (every file when there is no manifest to compare
    // with), and for every directory that holds a document. With a manifest to compare with, each unlisted file is reported with PS2303.
    private static void InferEntries(ZipPackageReader zip, OperationScope scope, HashSet<string>? listed, ImmutableArray<ManifestEntry>.Builder output)
    {
        var directories = new HashSet<string>(StringComparer.Ordinal);
        foreach (ZipPackageEntry entry in zip.Entries)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            string name = entry.Name;
            if (entry.IsFolder)
            {
                TryAddSubdocument(zip, scope, name, listed, directories, output);
                continue;
            }

            if (!entry.IsReadable || IsExempt(name))
            {
                continue;
            }

            if (name.Length > ContentFileName.Length + 1 && name.EndsWith("/" + ContentFileName, StringComparison.Ordinal))
            {
                TryAddSubdocument(zip, scope, name[..^ContentFileName.Length], listed, directories, output);
            }

            if (listed is not null && listed.Contains(name))
            {
                continue;
            }

            output.Add(new ManifestEntry(name, InferMediaType(name), IsInferred: true));
            if (listed is not null)
            {
                scope.Diagnostics.Report(
                    DiagnosticDescriptors.ManifestAndZIPEntriesDisagree,
                    new DiagnosticLocation(PartName: name),
                    deduplicationKey: "unlisted");
            }
        }
    }

    // The manifest does not list mimetype, itself or the other files of META-INF/ (signatures).
    private static bool IsExempt(string name)
    {
        return string.Equals(name, OdfFormatDetection.MimetypeEntryName, StringComparison.Ordinal)
            || name.StartsWith(MetaInfPrefix, StringComparison.Ordinal);
    }

    private static void TryAddSubdocument(
        ZipPackageReader zip,
        OperationScope scope,
        string directory,
        HashSet<string>? listed,
        HashSet<string> seen,
        ImmutableArray<ManifestEntry>.Builder output)
    {
        if (directory.Length == 0 || IsExempt(directory) || !seen.Add(directory) || (listed is not null && listed.Contains(directory)))
        {
            return;
        }

        if (!zip.TryGetEntry(directory + ContentFileName, out ZipPackageEntry? content))
        {
            return;
        }

        string? mediaType = SniffSubdocument(zip, content);
        if (mediaType is not null)
        {
            output.Add(new ManifestEntry(directory, mediaType, IsInferred: true));
        }
    }

    // The media type of an embedded document from its content.xml: the child of office:body names the kind; a formula is a MathML document.
    private static string? SniffSubdocument(ZipPackageReader zip, ZipPackageEntry content)
    {
        try
        {
            using XmlReader reader = zip.CreateXmlReader(content, s_xmlOptions, content.Name);
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                return null;
            }

            if (reader.LocalName == "math" && reader.NamespaceURI == MathMlNamespace)
            {
                return OdfMediaTypePrefix + "formula";
            }

            if (reader.LocalName != "document-content" || reader.NamespaceURI != OfficeNamespace || reader.IsEmptyElement)
            {
                return null;
            }

            int depth = reader.Depth;
            reader.Read();
            while (!reader.EOF && reader.Depth > depth)
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "body" && reader.NamespaceURI == OfficeNamespace)
                {
                    return reader.IsEmptyElement ? null : SniffBody(reader);
                }

                reader.Skip();
            }

            return null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static string? SniffBody(XmlReader reader)
    {
        int depth = reader.Depth;
        reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == OfficeNamespace)
            {
                string? suffix = reader.LocalName switch
                {
                    "text" => "text",
                    "spreadsheet" => "spreadsheet",
                    "presentation" => "presentation",
                    "drawing" => "graphics",
                    "chart" => "chart",
                    "image" => "image",
                    "database" => "database",
                    _ => null,
                };
                if (suffix is not null)
                {
                    return OdfMediaTypePrefix + suffix;
                }
            }

            reader.Skip();
        }

        return null;
    }

    private static string InferMediaType(string path)
    {
        int slash = path.LastIndexOf('/');
        int dot = path.LastIndexOf('.');
        if (dot <= slash + 1)
        {
            return string.Empty;
        }

        Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> lookup = s_extensionMediaTypes.GetAlternateLookup<ReadOnlySpan<char>>();
        return lookup.TryGetValue(path.AsSpan(dot), out string? mediaType) ? mediaType : string.Empty;
    }
}
