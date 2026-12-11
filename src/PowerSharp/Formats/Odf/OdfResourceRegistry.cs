// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Odf;

/// <summary>What a file of an ODF package, outside the core parts and the subdocument directories, is for (FR-ODP-006, FR-ODP-008, FR-ODP-009).</summary>
internal enum OdfResourceKind
{
    /// <summary>A file in <c>Pictures/</c>: raster and vector images that the content refers to with <c>xlink:href</c>.</summary>
    Picture,

    /// <summary>A file in <c>Media/</c>: audio and video.</summary>
    Media,

    /// <summary>A file in <c>Fonts/</c>: an embedded font.</summary>
    Font,

    /// <summary>A binary OLE object, named <c>Object &lt;n&gt;</c> (a file, not a directory: the directory form is a subdocument).</summary>
    EmbeddedObject,

    /// <summary>A file in <c>ObjectReplacements/</c>: the image that stands in for an embedded object.</summary>
    ObjectReplacement,

    /// <summary><c>Thumbnails/thumbnail.png</c>: the thumbnail of the presentation (FR-ODP-008).</summary>
    Thumbnail,

    /// <summary>An RDF metadata file: <c>manifest.rdf</c> and every other file whose name ends with <c>.rdf</c> (FR-ODP-009).</summary>
    Rdf,

    /// <summary>A file in <c>Configurations2/</c>: the user interface configuration of the producer (FR-ODP-009).</summary>
    Configuration,

    /// <summary>A file in <c>Basic/</c>: a Basic library (FR-ODP-009, FR-ODP-362).</summary>
    Basic,

    /// <summary>A file in <c>Scripts/</c>: a script (FR-ODP-009, FR-ODP-362).</summary>
    Scripts,

    /// <summary>A file of <c>META-INF/</c> other than the manifest whose name ends with <c>signatures.xml</c>: a document or macro signature (FR-ODP-361, FR-ODP-364).</summary>
    Signature,

    /// <summary>Any other file: unrecognized content that is kept (FR-ODP-009).</summary>
    Other,
}

/// <summary>
/// One file of an ODF package or one inline binary of a flat file, as the resource registry knows it: where it is, what it is for, its manifest
/// entry and, once it was asked for, its id in the blob store (FR-ODP-006, FR-ODP-009).
/// </summary>
/// <remarks>
/// Nothing about the content is known before <see cref="OdfResourceRegistry.GetBlobId"/> read it: <see cref="Length"/> is the size that the central
/// directory declares, and the blob id is the SHA-256 of the content, which the archive does not store.
/// </remarks>
internal sealed class OdfResource
{
    internal OdfResource(string path, OdfResourceKind kind, ManifestEntry manifest, ZipPackageEntry? entry, long length, BlobId id)
    {
        Path = path;
        Kind = kind;
        Manifest = manifest;
        Entry = entry;
        Length = length;
        Id = id;
    }

    /// <summary>Gets the path of the file as the package spells it: no leading slash, for example <c>Pictures/0123456789abcdef.png</c>, or <c>Object 1</c>.</summary>
    public string Path { get; }

    /// <summary>Gets what the file is for.</summary>
    public OdfResourceKind Kind { get; }

    /// <summary>
    /// Gets the manifest entry of the file: the one that the manifest lists, or, for a file that the manifest does not list (the signature files, which the
    /// format keeps out of the manifest, and inline binaries of a flat file), an inferred one (<see cref="ManifestEntry.IsInferred"/>).
    /// </summary>
    public ManifestEntry Manifest { get; }

    /// <summary>
    /// Gets the media type of the file: that of its manifest entry, or <c>image/png</c> for the thumbnail when the entry has none, or the empty text when
    /// nothing is known.
    /// </summary>
    public string MediaType => Manifest.MediaType.Length > 0 ? Manifest.MediaType : Kind == OdfResourceKind.Thumbnail ? "image/png" : string.Empty;

    /// <summary>Gets the size of the content in bytes, as the central directory declares it (the size is checked when the content is read), or the exact size for an inline binary.</summary>
    public long Length { get; }

    /// <summary>Gets a value indicating whether the manifest says that the entry is encrypted: its bytes in the archive are not the content (FR-ODP-340).</summary>
    public bool IsEncrypted => Manifest.IsEncrypted;

    /// <summary>
    /// Gets a value indicating whether the file is kept as it is and rewritten by the ODP writer with its manifest entry (FR-ODP-009): RDF, configuration,
    /// Basic and script files, signatures and every file that is not recognized. The other kinds are mapped to the model.
    /// </summary>
    public bool IsPreserved => IsPreservedKind(Kind);

    /// <summary>Gets the id of the content in the blob store; <c>default</c> until <see cref="OdfResourceRegistry.GetBlobId"/> made it (see <see cref="IsResolved"/>).</summary>
    public BlobId Id { get; internal set; }

    /// <summary>Gets a value indicating whether the content is in the blob store and <see cref="Id"/> is its id.</summary>
    public bool IsResolved => !Id.IsDefault;

    /// <summary>Gets the entry of the central directory, or <see langword="null"/> for an inline binary of a flat file.</summary>
    internal ZipPackageEntry? Entry { get; }

    /// <summary>Tells whether files of a kind are preserved (<see cref="IsPreserved"/>).</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for the kinds that are kept as they are.</returns>
    internal static bool IsPreservedKind(OdfResourceKind kind)
    {
        return kind is OdfResourceKind.Rdf or OdfResourceKind.Configuration or OdfResourceKind.Basic or OdfResourceKind.Scripts
            or OdfResourceKind.Signature or OdfResourceKind.Other;
    }
}

/// <summary>
/// The files of an ODF package that are neither core parts nor subdocuments, found without reading any of them: the pictures, media, fonts, embedded
/// objects and replacement images that the content refers to, the thumbnail, and the files that are preserved with their manifest entries (RDF,
/// <c>Configurations2/</c>, <c>Basic/</c>, <c>Scripts/</c>, signatures and unknown files; FR-ODP-006, FR-ODP-008, FR-ODP-009).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Create(OdfPackage, BlobStore, PackageSource?)"/> walks the central directory and the manifest and reads no byte of any file: a load that
/// only registers its resources keeps <see cref="BlobStoreMetrics.TotalBytesRead"/> of the store at zero and the store empty (NFR-ARC-002). The
/// registry lists the files in the order of the archive. It leaves out <c>mimetype</c>, the manifest, the four core parts, folder items, files that cannot
/// be read (the archive reported why when it was opened) and everything inside a subdocument directory, which is read on demand (FR-ODP-007).
/// </para>
/// <para>
/// A blob id is the SHA-256 of the content, and the archive stores only a CRC-32, so the id of a file cannot be known without reading it.
/// <see cref="GetBlobId"/> therefore makes it on first request: it reads the decompressed content once through the checked, limited entry stream, and
/// then registers the file in the blob store. A stored (uncompressed) file becomes a range of the source package, which takes no memory and is read
/// again only on demand; this needs the <see cref="PackageSource"/> that holds the same bytes as the archive stream, at the same offsets. A compressed
/// file, or any file when no source was given, is copied into the store (in memory within its budget, then in a temporary file). The call needs the
/// package to be open and its operation to be running. Files with the same content get the same id.
/// </para>
/// <para>
/// The manifest entry of every file is kept with it (<see cref="OdfResource.Manifest"/>). The manifest entries of directories that are not subdocuments
/// and that belong to a preserved area (for example <c>Configurations2/</c> and its folders, which hold no data of their own) are in
/// <see cref="PreservedDirectories"/>. A flat document has no archive: <see cref="Create(FlatOdfDocument)"/> lists its inline binaries, whose ids are known
/// because they were decoded into the store while the XML was read. The registry is not thread-safe.
/// </para>
/// </remarks>
internal sealed class OdfResourceRegistry
{
    /// <summary>The path of the thumbnail (ODF 1.4 Part 2 section 3.9).</summary>
    public const string ThumbnailPath = "Thumbnails/thumbnail.png";

    private const string MetaInfPrefix = "META-INF/";

    private readonly OdfPackage? _package;
    private readonly BlobStore? _blobs;
    private readonly PackageSource? _source;
    private readonly Dictionary<string, OdfResource> _byPath;

    private OdfResourceRegistry(
        OdfPackage? package,
        BlobStore? blobs,
        PackageSource? source,
        ImmutableArray<OdfResource> resources,
        ImmutableArray<ManifestEntry> preservedDirectories)
    {
        _package = package;
        _blobs = blobs;
        _source = source;
        Resources = resources;
        PreservedDirectories = preservedDirectories;
        _byPath = new Dictionary<string, OdfResource>(resources.Length, StringComparer.Ordinal);
        ImmutableArray<OdfResource>.Builder preserved = ImmutableArray.CreateBuilder<OdfResource>();
        foreach (OdfResource resource in resources)
        {
            _byPath.TryAdd(resource.Path, resource);
            if (resource.IsPreserved)
            {
                preserved.Add(resource);
            }

            if (resource.Kind == OdfResourceKind.Thumbnail)
            {
                Thumbnail = resource;
            }
        }

        PreservedFiles = preserved.ToImmutable();
    }

    /// <summary>Gets every resource, in the order of the archive (for a flat document, in the order of the document).</summary>
    public ImmutableArray<OdfResource> Resources { get; }

    /// <summary>Gets the resources that are preserved with their manifest entries (<see cref="OdfResource.IsPreserved"/>), in the same order.</summary>
    public ImmutableArray<OdfResource> PreservedFiles { get; }

    /// <summary>
    /// Gets the manifest entries of the directories in preserved areas that the manifest lists and that are not subdocuments, in manifest order, so that
    /// the writer lists them again (FR-ODP-009). Folder items of the archive that the manifest does not list are not kept.
    /// </summary>
    public ImmutableArray<ManifestEntry> PreservedDirectories { get; }

    /// <summary>Gets the thumbnail (<see cref="ThumbnailPath"/>), or <see langword="null"/> when the package has none (FR-ODP-008).</summary>
    public OdfResource? Thumbnail { get; }

    /// <summary>Registers the resources of a package without reading any of them.</summary>
    /// <param name="package">The open package; its manifest is read now when that did not happen yet.</param>
    /// <param name="blobs">The blob store of the presentation, which receives a resource when its id is asked for.</param>
    /// <param name="source">
    /// The source that holds the bytes of the archive, with offset zero at the start of the archive stream that <paramref name="package"/> was opened on,
    /// or <see langword="null"/> to copy every resource into the store instead of registering ranges. It must stay open as long as the blobs are used.
    /// </param>
    /// <returns>The registry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="package"/> or <paramref name="blobs"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">Reading the manifest exceeds a limit (PS0511).</exception>
    public static OdfResourceRegistry Create(OdfPackage package, BlobStore blobs, PackageSource? source = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(blobs);

        OdfManifest manifest = package.GetManifest();
        var subdocuments = new HashSet<string>(manifest.Subdocuments.Length, StringComparer.Ordinal);
        foreach (ManifestEntry subdocument in manifest.Subdocuments)
        {
            subdocuments.Add(subdocument.FullPath);
        }

        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> insideSubdocument = subdocuments.GetAlternateLookup<ReadOnlySpan<char>>();
        ImmutableArray<OdfResource>.Builder resources = ImmutableArray.CreateBuilder<OdfResource>();
        foreach (ZipPackageEntry entry in package.Zip.Entries)
        {
            string name = entry.Name;
            if (entry.IsFolder || !entry.IsReadable || IsOutsideRegistry(package, name) || IsInside(insideSubdocument, name))
            {
                continue;
            }

            if (!manifest.TryGetEntry(name, out ManifestEntry? listed))
            {
                listed = new ManifestEntry(name, string.Empty, IsInferred: true);
            }

            resources.Add(new OdfResource(name, Classify(name), listed, entry, entry.UncompressedSize, default));
        }

        ImmutableArray<ManifestEntry>.Builder directories = ImmutableArray.CreateBuilder<ManifestEntry>();
        foreach (ManifestEntry entry in manifest.Entries)
        {
            if (entry.IsDirectory
                && entry.SubdocumentKind == OdfSubdocumentKind.None
                && !IsInside(insideSubdocument, entry.FullPath)
                && OdfResource.IsPreservedKind(Classify(entry.FullPath)))
            {
                directories.Add(entry);
            }
        }

        return new OdfResourceRegistry(package, blobs, source, resources.ToImmutable(), directories.ToImmutable());
    }

    /// <summary>Registers the inline binaries of a flat document. Their ids are known; nothing is read.</summary>
    /// <param name="document">The flat document.</param>
    /// <returns>The registry; <see cref="PreservedFiles"/>, <see cref="PreservedDirectories"/> and <see cref="Thumbnail"/> are empty, because a flat file holds none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public static OdfResourceRegistry Create(FlatOdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        ImmutableArray<OdfResource>.Builder resources = ImmutableArray.CreateBuilder<OdfResource>(document.Resources.Length);
        foreach (FlatOdfResource inline in document.Resources)
        {
            var manifest = new ManifestEntry(inline.Path, string.Empty, IsInferred: true);
            resources.Add(new OdfResource(inline.Path, Classify(inline.Path), manifest, null, inline.Length, inline.Id));
        }

        return new OdfResourceRegistry(null, null, null, resources.ToImmutable(), []);
    }

    /// <summary>Tells what a path in a package is for (FR-ODP-006, FR-ODP-008, FR-ODP-009).</summary>
    /// <param name="path">The path of a file or directory as the manifest spells it, without a leading slash; the comparison is case-sensitive, as ODF names are.</param>
    /// <returns>The kind; <see cref="OdfResourceKind.Other"/> for what no rule names.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public static OdfResourceKind Classify(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.StartsWith("Pictures/", StringComparison.Ordinal))
        {
            return OdfResourceKind.Picture;
        }

        if (path.StartsWith("Media/", StringComparison.Ordinal))
        {
            return OdfResourceKind.Media;
        }

        if (path.StartsWith("Fonts/", StringComparison.Ordinal))
        {
            return OdfResourceKind.Font;
        }

        if (path.StartsWith("ObjectReplacements/", StringComparison.Ordinal))
        {
            return OdfResourceKind.ObjectReplacement;
        }

        if (string.Equals(path, ThumbnailPath, StringComparison.Ordinal) || string.Equals(path, "Thumbnails/", StringComparison.Ordinal))
        {
            return OdfResourceKind.Thumbnail;
        }

        if (path.StartsWith("Configurations2/", StringComparison.Ordinal))
        {
            return OdfResourceKind.Configuration;
        }

        if (path.StartsWith("Basic/", StringComparison.Ordinal))
        {
            return OdfResourceKind.Basic;
        }

        if (path.StartsWith("Scripts/", StringComparison.Ordinal))
        {
            return OdfResourceKind.Scripts;
        }

        if (IsEmbeddedObjectName(path))
        {
            return OdfResourceKind.EmbeddedObject;
        }

        if (path.EndsWith(".rdf", StringComparison.OrdinalIgnoreCase))
        {
            return OdfResourceKind.Rdf;
        }

        if (path.StartsWith(MetaInfPrefix, StringComparison.Ordinal) && path.EndsWith("signatures.xml", StringComparison.OrdinalIgnoreCase))
        {
            return OdfResourceKind.Signature;
        }

        return OdfResourceKind.Other;
    }

    /// <summary>Finds a resource by its path, with or without the <c>./</c> that links in the content use.</summary>
    /// <param name="path">The path or link, for example <c>Pictures/a.png</c> or <c>./Object 1</c>.</param>
    /// <param name="resource">The resource when found.</param>
    /// <returns><see langword="true"/> when the registry has the resource.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryGetResource(string path, [NotNullWhen(true)] out OdfResource? resource)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.StartsWith("./", StringComparison.Ordinal))
        {
            path = path[2..];
        }

        return _byPath.TryGetValue(path, out resource);
    }

    /// <summary>
    /// Gives the id of a resource in the blob store, registering the resource first when that did not happen yet: this is the only place that reads the
    /// content of a file (see the remarks of the type).
    /// </summary>
    /// <param name="resource">A resource of this registry.</param>
    /// <returns>The SHA-256 id of the content.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="resource"/> belongs to another registry.</exception>
    /// <exception cref="InvalidOperationException">The resource is encrypted: its content must be decrypted first (FR-ODP-344).</exception>
    /// <exception cref="ObjectDisposedException">The package, its operation or the blob store was disposed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The entry cannot be decompressed (PS0610); a wrong CRC-32 or size is reported by the packaging layer (PS0606, PS0607 as its verification mode says) and the content read is stored.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The content exceeds a limit of the operation or does not fit the store (PS0511).</exception>
    public BlobId GetBlobId(OdfResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (!_byPath.TryGetValue(resource.Path, out OdfResource? own) || !ReferenceEquals(own, resource))
        {
            throw new ArgumentException("The resource does not belong to this registry.", nameof(resource));
        }

        if (resource.IsResolved)
        {
            return resource.Id;
        }

        if (resource.IsEncrypted)
        {
            throw new InvalidOperationException("The resource '" + resource.Path + "' is encrypted; its content has to be decrypted before it can be stored.");
        }

        OdfPackage package = _package!;
        BlobStore blobs = _blobs!;
        ZipPackageEntry entry = resource.Entry!;
        BlobId id;
        if (_source is { } source && entry.Method == 0 && entry.CompressedSize == entry.UncompressedSize)
        {
            // The content is the bytes of the archive from the data offset on. It is hashed through the checked entry stream (CRC-32 and size are
            // verified), and the blob store then keeps the range and reads it only when somebody asks for it.
            using (Stream content = package.Zip.OpenEntry(entry))
            {
                id = BlobId.Compute(content);
            }

            blobs.AddRange(id, source.OpenRead, entry.DataOffset, entry.UncompressedSize);
        }
        else
        {
            using Stream content = package.Zip.OpenEntry(entry);
            id = blobs.Add(content);
        }

        resource.Id = id;
        return id;
    }

    // The files that the registry never lists: the media type, the manifest and the four core parts (all read by the package itself).
    private static bool IsOutsideRegistry(OdfPackage package, string name)
    {
        if (string.Equals(name, OdfFormatDetection.MimetypeEntryName, StringComparison.Ordinal)
            || string.Equals(name, OdfFormatDetection.ManifestEntryName, StringComparison.Ordinal))
        {
            return true;
        }

        foreach (OdfPart part in package.CoreParts)
        {
            if (string.Equals(part.Name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // Tells whether a path lies below a subdocument directory (the lookup holds directory paths with their trailing slash): every directory prefix of
    // the path is tried, so the cost depends on the depth of the path and not on the number of subdocuments.
    private static bool IsInside(HashSet<string>.AlternateLookup<ReadOnlySpan<char>> subdocuments, string path)
    {
        ReadOnlySpan<char> span = path;
        int slash = span.IndexOf('/');
        int offset = 0;
        while (slash >= 0)
        {
            int end = offset + slash + 1;
            if (end < span.Length && subdocuments.Contains(span[..end]))
            {
                return true;
            }

            offset = end;
            slash = span[offset..].IndexOf('/');
        }

        return false;
    }

    private static bool IsEmbeddedObjectName(string path)
    {
        const string Prefix = "Object ";
        if (path.Length <= Prefix.Length || !path.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        for (int i = Prefix.Length; i < path.Length; i++)
        {
            if (path[i] is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }
}
