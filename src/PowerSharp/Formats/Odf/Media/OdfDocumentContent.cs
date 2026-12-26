// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Objects;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Odf.Media;

/// <summary>
/// The files beside the pages of a document: images, media, objects and fonts of a package or of a flat document, found by the <c>xlink:href</c> that names
/// them. Nothing is read before a page uses it, and nothing outside the document is ever opened.
/// </summary>
internal sealed class OdfDocumentContent
{
    // The first step out of a package: from the folder that the package stands for to the one that it is in.
    private const string PackageParent = "../";

    private readonly OdfResourceRegistry _registry;
    private readonly OdfPackage? _package;
    private readonly FlatOdfDocument? _flat;
    private readonly BlobStore _blobs;
    private readonly OperationScope _scope;

    /// <summary>Initializes the content of a package.</summary>
    /// <param name="package">The package; it stays open as long as the content is used.</param>
    /// <param name="registry">The files of the package, created with <paramref name="blobs"/>.</param>
    /// <param name="blobs">The blob store of the presentation.</param>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfDocumentContent(OdfPackage package, OdfResourceRegistry registry, BlobStore blobs, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(scope);
        _package = package;
        _registry = registry;
        _blobs = blobs;
        _scope = scope;
    }

    /// <summary>Initializes the content of a flat document.</summary>
    /// <param name="document">The document, whose inline files are in <paramref name="blobs"/>.</param>
    /// <param name="blobs">The blob store of the presentation.</param>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfDocumentContent(FlatOdfDocument document, BlobStore blobs, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(scope);
        _flat = document;
        _registry = OdfResourceRegistry.Create(document);
        _blobs = blobs;
        _scope = scope;
    }

    /// <summary>Tells what a reference points to outside the document.</summary>
    /// <param name="content">The files of the document, or <see langword="null"/> for a package whose files are not known.</param>
    /// <param name="href">The value of <c>xlink:href</c>.</param>
    /// <returns>
    /// The target, or <see langword="null"/> for a reference into the document. A relative target starts at the folder of the document. In a package a path that leaves the package
    /// (<c>../</c>) starts at the package itself, so that one level less names the file from that folder; a flat document has no inside, so its paths start at the folder already.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="href"/> is <see langword="null"/>.</exception>
    public static Uri? GetExternalTarget(OdfDocumentContent? content, string href)
    {
        ArgumentNullException.ThrowIfNull(href);
        bool isFlat = content?._flat is not null;
        if (!isFlat && href.StartsWith(PackageParent, StringComparison.Ordinal))
        {
            return Uri.TryCreate(href[PackageParent.Length..], UriKind.Relative, out Uri? outside) ? outside : null;
        }

        // A path that starts with a slash is absolute on some systems only; it names no file of the package on any.
        if (Uri.TryCreate(href, UriKind.Absolute, out Uri? absolute))
        {
            return absolute;
        }

        return (href.StartsWith('/') || (isFlat && href.Length > 0 && href[0] != '#' && !content!.HasFile(href))) && Uri.TryCreate(href, UriKind.Relative, out Uri? relative) ? relative : null;
    }

    /// <summary>Gives the reference that leads from a document to a target outside it: the reverse of <see cref="GetExternalTarget"/>.</summary>
    /// <param name="target">The target; a relative one starts at the folder of the document.</param>
    /// <param name="isFlat">Whether the document is a flat one, and not a package.</param>
    /// <returns>The value of <c>xlink:href</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    public static string GetReference(Uri target, bool isFlat)
    {
        ArgumentNullException.ThrowIfNull(target);
        string text = target.OriginalString;
        return isFlat || target.IsAbsoluteUri || text.Length == 0 || text[0] is '/' or '#' ? text : PackageParent + text;
    }

    /// <summary>Finds a file and puts it into the blob store.</summary>
    /// <param name="href">The value of <c>xlink:href</c>.</param>
    /// <param name="id">The content.</param>
    /// <param name="path">The path of the file in the document.</param>
    /// <returns><see langword="false"/> when the document has no such file, or only an encrypted one.</returns>
    public bool TryGetFile(string href, out BlobId id, out string path)
    {
        ArgumentNullException.ThrowIfNull(href);
        foreach (string candidate in Candidates(href))
        {
            if (_registry.TryGetResource(candidate, out OdfResource? resource))
            {
                path = resource.Path;
                if (resource.IsEncrypted && !resource.IsResolved)
                {
                    break;
                }

                id = _registry.GetBlobId(resource);
                return true;
            }
        }

        id = default;
        path = string.Empty;
        return false;
    }

    // Also a file that cannot be used, such as an image that cannot be decoded, is one of the document.
    private bool HasFile(string href)
    {
        foreach (string candidate in Candidates(href))
        {
            if (_registry.TryGetResource(candidate, out _))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads the first bytes of a file.</summary>
    /// <param name="id">The content.</param>
    /// <param name="count">The most bytes to read.</param>
    /// <returns>The bytes.</returns>
    public byte[] ReadPrefix(BlobId id, int count)
    {
        IBlobSource source = _blobs.Get(id);
        byte[] prefix = new byte[(int)Math.Min(count, source.Length)];
        using Stream content = source.OpenRead();
        content.ReadExactly(prefix);
        return prefix;
    }

    /// <summary>Finds a document inside the document.</summary>
    /// <param name="href">The value of <c>xlink:href</c>.</param>
    /// <returns>The document, or <see langword="null"/> when there is none.</returns>
    public OdfSubdocumentContent? FindSubdocument(string href)
    {
        ArgumentNullException.ThrowIfNull(href);
        if (_flat is not null)
        {
            return _flat.FindSubdocument(href) is { } inner ? new OdfSubdocumentContent(inner, _blobs, _scope) : null;
        }

        foreach (string candidate in Candidates(href))
        {
            string folder = candidate.TrimEnd('/') + "/";
            foreach (ManifestEntry entry in _package!.GetManifest().Subdocuments)
            {
                if (string.Equals(entry.FullPath, folder, StringComparison.Ordinal))
                {
                    return new OdfSubdocumentContent(_package, entry, _blobs, _scope);
                }
            }
        }

        return null;
    }

    // The path as written, then with its percent escapes read: an IRI escapes what a file name may hold.
    private static IEnumerable<string> Candidates(string href)
    {
        string path = href.StartsWith("./", StringComparison.Ordinal) ? href[2..] : href;
        yield return path;
        if (path.Contains('%', StringComparison.Ordinal))
        {
            yield return Uri.UnescapeDataString(path);
        }
    }
}

/// <summary>A document inside a document: its parts, and the whole of it as a package of its own.</summary>
internal sealed class OdfSubdocumentContent
{
    private const string MediaTypePrefix = "application/vnd.oasis.opendocument.";
    private readonly OdfPackage? _package;
    private readonly ManifestEntry? _folder;
    private readonly FlatOdfSubdocument? _flat;
    private readonly BlobStore _blobs;
    private readonly OperationScope _scope;

    internal OdfSubdocumentContent(OdfPackage package, ManifestEntry folder, BlobStore blobs, OperationScope scope)
    {
        _package = package;
        _folder = folder;
        _blobs = blobs;
        _scope = scope;
        MediaType = folder.MediaType;
        Path = folder.FullPath.TrimEnd('/');
    }

    internal OdfSubdocumentContent(FlatOdfSubdocument document, BlobStore blobs, OperationScope scope)
    {
        _flat = document;
        _blobs = blobs;
        _scope = scope;
        MediaType = document.MediaType ?? string.Empty;
        Path = document.Path;
    }

    /// <summary>Gets the path of the document in the outer document, without a slash at the end.</summary>
    public string Path { get; }

    /// <summary>Gets the media type of the document.</summary>
    public string MediaType { get; }

    /// <summary>Gets the kind of the document.</summary>
    public OdfSubdocumentKind Kind => OdfSubdocument.Classify(MediaType);

    /// <summary>Gets the usual file extension of the document, or <see langword="null"/>.</summary>
    public string? Extension => Kind switch
    {
        OdfSubdocumentKind.Text => "odt",
        OdfSubdocumentKind.Spreadsheet => "ods",
        OdfSubdocumentKind.Drawing => "odg",
        OdfSubdocumentKind.Presentation => "odp",
        OdfSubdocumentKind.Chart => "odc",
        OdfSubdocumentKind.Formula => "odf",
        _ => null,
    };

    /// <summary>Opens an XML part of the document.</summary>
    /// <param name="name">The name in the document, for example <c>content.xml</c>.</param>
    /// <returns>The reader in front of the part, or <see langword="null"/> when there is no such part or it is encrypted. The caller disposes it.</returns>
    public XmlReader? OpenPart(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_flat is not null)
        {
            foreach (FlatOdfPart part in _flat.Document.CoreParts)
            {
                if (string.Equals(part.Name, name, StringComparison.Ordinal))
                {
                    return _flat.Document.CreateXmlReader(part);
                }
            }

            return null;
        }

        string path = _folder!.FullPath + name;
        return _package!.TryGetEntry(path, out ZipPackageEntry? entry) && entry.IsReadable && !IsEncrypted(path)
            ? OdfXmlReaderFactory.Create(_package.Zip, entry, path)
            : null;
    }

    /// <summary>Makes a package of the document and puts it into the blob store. The same content gives the same bytes.</summary>
    /// <returns>The package, or <see langword="null"/> when a part of the document is encrypted or its media type names no ODF document.</returns>
    public BlobId? Pack()
    {
        if (!MediaType.StartsWith(MediaTypePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var files = new List<(string Path, string MediaType, Func<Stream> Open)>();
        var entries = new List<ManifestEntry>();
        if (!(_flat is null ? ListPackage(files, entries) : ListFlat(_flat.Document, string.Empty, files, entries)))
        {
            return null;
        }

        using var output = new MemoryStream();
        // The load has one phase, which is the reading of the presentation; this copy is a silent one.
        using ProgressScope silent = new ProgressReporter(null, _scope.TimeProvider).BeginPhase(ProgressPhase.Writing, 1, null, ProgressUnit.Bytes);
        using (var zip = new DeterministicZipWriter(output, ZipWriteOptions.Default, _scope, silent))
        {
            using (Stream mimetype = zip.CreateEntry(OdfFormatDetection.MimetypeEntryName, EntryCompression.Store))
            {
                mimetype.Write(Encoding.ASCII.GetBytes(MediaType));
            }

            foreach ((string path, _, Func<Stream> open) in files)
            {
                _scope.Cancellation.ThrowIfCancellationRequested();
                using Stream source = open();
                using Stream target = zip.CreateEntry(path);
                source.CopyTo(target);
            }

            using (Stream manifest = zip.CreateEntry(OdfFormatDetection.ManifestEntryName))
            {
                OdfVersion version = (_folder?.Version ?? _flat?.Document.Version) switch
                {
                    "1.4" => OdfVersion.Odf14,
                    "1.2" => OdfVersion.Odf12,
                    _ => OdfVersion.Odf13,
                };
                ManifestWriter.Write(manifest, version, MediaType, entries);
            }

            zip.Finish();
        }

        output.Position = 0;
        return _blobs.Add(output);
    }

    private bool ListPackage(List<(string Path, string MediaType, Func<Stream> Open)> files, List<ManifestEntry> entries)
    {
        string prefix = _folder!.FullPath;
        OdfManifest manifest = _package!.GetManifest();
        foreach (ManifestEntry entry in manifest.Entries)
        {
            // The kind of a document inside this one is in the entry of its folder.
            if (entry.IsDirectory && entry.FullPath.Length > prefix.Length && entry.FullPath.StartsWith(prefix, StringComparison.Ordinal))
            {
                entries.Add(new ManifestEntry(entry.FullPath[prefix.Length..], entry.MediaType, entry.Version));
            }
        }

        foreach (ZipPackageEntry entry in _package.Zip.Entries)
        {
            string name = entry.Name;
            if (entry.IsFolder || !entry.IsReadable || name.Length <= prefix.Length || !name.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (IsEncrypted(name))
            {
                return false;
            }

            string inner = name[prefix.Length..];
            if (inner is OdfFormatDetection.MimetypeEntryName or OdfFormatDetection.ManifestEntryName)
            {
                continue;
            }

            string mediaType = manifest.TryGetEntry(name, out ManifestEntry? listed) ? listed.MediaType : string.Empty;
            files.Add((inner, mediaType, () => _package.Zip.OpenEntry(entry)));
            entries.Add(new ManifestEntry(inner, mediaType));
        }

        return true;
    }

    private bool ListFlat(FlatOdfDocument document, string prefix, List<(string Path, string MediaType, Func<Stream> Open)> files, List<ManifestEntry> entries)
    {
        foreach (FlatOdfPart part in document.CoreParts)
        {
            files.Add((prefix + part.Name, "text/xml", part.OpenRead));
            entries.Add(new ManifestEntry(prefix + part.Name, "text/xml"));
        }

        foreach (FlatOdfResource resource in document.Resources)
        {
            files.Add((prefix + resource.Path, string.Empty, _blobs.Get(resource.Id).OpenRead));
            entries.Add(new ManifestEntry(prefix + resource.Path, string.Empty));
        }

        // The flat reader has checked how deep documents lie in each other.
        foreach (FlatOdfSubdocument inner in document.Subdocuments)
        {
            string folder = prefix + inner.Path + "/";
            entries.Add(new ManifestEntry(folder, inner.MediaType ?? string.Empty));
            _ = ListFlat(inner.Document, folder, files, entries);
        }

        return true;
    }

    private bool IsEncrypted(string path)
    {
        return _package!.GetManifest().TryGetEntry(path, out ManifestEntry? entry) && entry.IsEncrypted;
    }
}
