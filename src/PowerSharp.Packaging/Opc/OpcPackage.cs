// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Opc;

/// <summary>The container that a package was read from (spec 06 section 3.3).</summary>
public enum PackageFormat
{
    /// <summary>A ZIP archive (ECMA-376-2:2021 annex C).</summary>
    Zip = 0,

    /// <summary>A flat OPC XML document (chapter 06 section 4.16).</summary>
    FlatOpc = 1,
}

/// <summary>
/// An Open Packaging Conventions package: its parts in package order, the package relationships, the content types, the signature structure
/// and the conformance class (ECMA-376-2:2021; spec 06 section 3.3, FR-PKG-180, FR-PKG-183, FR-PKG-188).
/// </summary>
/// <remarks>
/// <para>
/// Opening a package is cheap (FR-PKG-188, NFR-ARC-002): it reads the end records and the central directory of the archive, one local header per
/// entry, the content-types stream and the package relationships, and nothing else. Part content stays in the source package and is read when
/// <see cref="OpcPart.OpenRead"/> asks for it (FR-PKG-183); the relationships of a part are read on the first access to
/// <see cref="OpcPart.Relationships"/>; the signature structure is read on the first access to <see cref="Signatures"/>. The only exception is a
/// part that has no content type: its first bytes are read for the media sniffer that infers one (FR-PKG-132).
/// </para>
/// <para>
/// The items of the archive map to parts as spec 06 section 6.1 says: <c>[Content_Types].xml</c> is the content-types stream, folders are
/// skipped, and items whose names are not part names, repeat an earlier part name, conflict with a part as its folder, or cannot be read
/// (encrypted, an unknown method, data out of range or overlapping) are reported (PS0603 to PS0621) and are not parts. Relationships parts are
/// not in <see cref="Parts"/>: they become <see cref="Relationships"/> and <see cref="OpcPart.Relationships"/>. A relationships part of a
/// relationships part is ignored with PS0635 (FR-PKG-157); a relationships part whose source part does not exist stays an ordinary part.
/// </para>
/// <para>
/// Every read of the package, at open and later, runs in the operation scope that <c>Open</c> was given: its limits, its diagnostics and its
/// cancellation apply, entry streams are registered with it, and once it has ended, or the package was disposed, part content and relationships
/// that were not read yet can no longer be read (<see cref="ObjectDisposedException"/>). The package does not own its source. Reading different
/// parts from several threads at once is safe.
/// </para>
/// <para>
/// The package can be edited (FR-PKG-181 to FR-PKG-183, FR-PKG-187): <see cref="AddPart(PartName, string)"/>,
/// <see cref="DeletePart(PartName)"/> and <see cref="RenamePart(PartName, PartName)"/> keep the content types, the relationships parts and the
/// targets that point to a renamed part consistent; <see cref="OpcPart.OpenWrite"/> replaces the content of a part with a blob of a blob store
/// that the package owns (with the policy of <see cref="PackageReadOptions.Blobs"/>), while unchanged parts stay backed by their source entries;
/// and <see cref="OpcPart.IsModified"/> and <see cref="IsModified"/> tell what changed. <see cref="Create()"/> makes an empty package to fill.
/// Edits do not need the operation that the package was opened in, except to read relationships that were not read yet. Edits are not
/// thread-safe.
/// </para>
/// <para>
/// The conformance class (<see cref="Conformance"/>) is detected on its first use, not at open, because it reads the root element of the main part
/// (FR-PKG-300); see <see cref="Namespaces.ConformanceDetector"/>.
/// </para>
/// </remarks>
public sealed partial class OpcPackage : IDisposable
{
    private readonly ZipReader _reader;
    private readonly OperationScope _scope;
    private readonly PackageReadOptions _options;
    private readonly List<OpcPart> _parts = [];
    private readonly Dictionary<PartName, OpcPart> _byName = [];
    private readonly Lock _gate = new();
    private PackageSignatureInfo? _signatures;
    private int _disposed;

    private OpcPackage(ZipReader reader, PackageReadOptions options, OperationScope scope)
    {
        _reader = reader;
        _options = options;
        _scope = scope;
        Parts = new ReadOnlyCollection<OpcPart>(_parts);
        Relationships = new RelationshipCollection();
        ContentTypes = new ContentTypeMap([], []);
    }

    /// <summary>Gets the container that the package was read from.</summary>
    public PackageFormat Format { get; private set; } = PackageFormat.Zip;

    /// <summary>
    /// Gets the parts in package order, which is the order of the central directory, with added parts last and renamed parts in their place;
    /// relationships parts are not among them.
    /// </summary>
    public IReadOnlyList<OpcPart> Parts { get; }

    /// <summary>Gets the package relationships, read from <c>/_rels/.rels</c> at open; empty when the package has none.</summary>
    public RelationshipCollection Relationships { get; private set; }

    /// <summary>Gets the content types of the package: the entries of <c>[Content_Types].xml</c> and an override for each part whose type was inferred.</summary>
    public ContentTypeMap ContentTypes { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the entry list was rebuilt from the local file headers because the central directory was damaged
    /// (FR-PKG-080, FR-PKG-082); PS0615 was reported when it is set.
    /// </summary>
    public bool WasRecovered => _reader.Directory.WasRecovered;

    /// <summary>Gets a value indicating whether the archive has Zip64 records, as <see cref="PackageInfo.UsesZip64"/> says without opening the package.</summary>
    public bool UsesZip64 => _reader.Directory.EndRecords.UsesZip64 || _reader.Directory.Entries.Any(static entry => entry.UsesZip64);

    /// <summary>
    /// Gets the digital-signature structure of the package (FR-PKG-207), read on the first access from the origin part, the signature parts and
    /// their relationships; <see cref="PackageSignatureInfo.None"/> when the package has no origin part.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The structure was not read yet, and the package was disposed or its operation has ended.</exception>
    /// <exception cref="ResourceLimitExceededException">A signature part exceeds a limit.</exception>
    public PackageSignatureInfo Signatures
    {
        get
        {
            PackageSignatureInfo? signatures = Volatile.Read(ref _signatures);
            if (signatures is not null)
            {
                return signatures;
            }

            lock (_gate)
            {
                if (_signatures is null)
                {
                    ThrowIfDisposed();
                    var source = new PackageSignatureSource(
                        PartExists,
                        name => GetPart(name)?.Relationships,
                        name => GetPart(name)?.OpenRead());
                    _signatures = PackageSignatureInfo.Read(Relationships, source, _scope);
                }

                return _signatures;
            }
        }
    }

    /// <summary>
    /// Opens a package from a package source (spec 06 section 3.3, FR-PKG-188): reads the directory, the content types and the package
    /// relationships, and leaves everything else in the source.
    /// </summary>
    /// <remarks>
    /// An input that the format detector recognizes as a flat OPC document (FR-PKG-407) is read by <see cref="FlatOpc.FlatOpcReader"/> instead, and the
    /// package then has the format <see cref="PackageFormat.FlatOpc"/> (FR-PKG-381); its content is copied, so the source may be disposed at once.
    /// </remarks>
    /// <param name="source">The source of the package. Part content is read from it on demand, so it must stay open while the package is used; the package does not dispose it.</param>
    /// <param name="options">The options of the read.</param>
    /// <param name="scope">The operation that the package reads in: limits, diagnostics, cancellation and registration of the entry streams.</param>
    /// <returns>The package; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> or <paramref name="scope"/> was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded (PS0511): the size of the source, the number of entries, or a limit of the content types or the package relationships.</exception>
    /// <exception cref="UnsupportedFormatException">The archive is spanned or split (PS0605).</exception>
    /// <exception cref="CorruptDocumentException">
    /// The archive is damaged and cannot be recovered (PS0610), or the content-types stream is missing or unreadable and recovery is off (PS0626).
    /// </exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static OpcPackage Open(PackageSource source, PackageReadOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        options.Validate();
        ObjectDisposedException.ThrowIf(scope.IsClosed, scope);

        ZipDirectory directory;
        ZipEntryValidity validity;
        using (Stream scan = source.OpenRead())
        {
            if (TryReadFlat(scan, options, scope) is { } flat)
            {
                return flat;
            }

            directory = ZipDirectory.Scan(scan, new ZipReadOptions { Recovery = options.Recovery }, scope);
            validity = ZipEntryValidity.Evaluate(scan, scope, directory);
        }

        // Every entry stream gets a view of its own, so parts can be read from several threads in parallel.
        return Load(new ZipReader(source.OpenRead, directory, validity, scope), options, scope);
    }

    /// <summary>
    /// Opens a package from a seekable stream that holds the whole archive (spec 06 section 3.3, FR-PKG-188): reads the directory, the content
    /// types and the package relationships, and leaves everything else in the stream.
    /// </summary>
    /// <remarks>
    /// An input that the format detector recognizes as a flat OPC document (FR-PKG-407) is read by <see cref="FlatOpc.FlatOpcReader"/> instead, and the
    /// package then has the format <see cref="PackageFormat.FlatOpc"/> (FR-PKG-381); its content is copied, so the stream is not used afterwards.
    /// </remarks>
    /// <param name="seekableSource">The archive, readable and seekable, from offset 0 to its end. Part content is read from it on demand, so nothing else may use it while the package is used; the package does not dispose it.</param>
    /// <param name="options">The options of the read.</param>
    /// <param name="scope">The operation that the package reads in: limits, diagnostics, cancellation and registration of the entry streams.</param>
    /// <returns>The package; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="seekableSource"/> cannot be read or sought, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="scope"/> was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded (PS0511): the size of the source, the number of entries, or a limit of the content types or the package relationships.</exception>
    /// <exception cref="UnsupportedFormatException">The archive is spanned or split (PS0605).</exception>
    /// <exception cref="CorruptDocumentException">
    /// The archive is damaged and cannot be recovered (PS0610), or the content-types stream is missing or unreadable and recovery is off (PS0626).
    /// </exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static OpcPackage Open(Stream seekableSource, PackageReadOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(seekableSource);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (!seekableSource.CanRead || !seekableSource.CanSeek)
        {
            throw new ArgumentException("The source must be readable and seekable.", nameof(seekableSource));
        }

        options.Validate();
        ObjectDisposedException.ThrowIf(scope.IsClosed, scope);
        if (TryReadFlat(seekableSource, options, scope) is { } flat)
        {
            return flat;
        }

        var directory = ZipDirectory.Scan(seekableSource, new ZipReadOptions { Recovery = options.Recovery }, scope);
        return Load(new ZipReader(seekableSource, directory, scope), options, scope);
    }

    /// <summary>Gets a part by name; part names are compared without regard to the case of ASCII letters (FR-PKG-103).</summary>
    /// <param name="name">The part name.</param>
    /// <returns>The part, or <see langword="null"/> when the package has no part with this name.</returns>
    public OpcPart? GetPart(PartName name)
    {
        return _byName.GetValueOrDefault(name);
    }

    /// <summary>
    /// Ends the use of the package: content and relationships that were not read yet can no longer be read, the blob store of written content
    /// and the temporary files of write streams are released, and a package made by <see cref="Create()"/> ends its operation. Streams of the
    /// source that are open stay valid until they or the operation end. The source is not disposed. Calling it again has no effect.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _reader.Dispose();
            ReleaseEditing();
        }
    }

    /// <summary>Opens the decompressed bytes of an entry of the source package.</summary>
    internal Stream OpenEntry(ZipEntryInfo entry)
    {
        ThrowIfDisposed();
        return _reader.OpenEntry(entry);
    }

    /// <summary>Opens the decompressed bytes of an entry of the source package in another operation than the one of the package.</summary>
    internal Stream OpenEntry(ZipEntryInfo entry, OperationScope scope)
    {
        ThrowIfDisposed();
        return _reader.OpenEntry(entry, scope);
    }

    /// <summary>
    /// Compares the declared content type of a part with the signature of its content, once per part, and reports a contradiction with PS0681
    /// (FR-PKG-422). Only types that name a media family are checked, so XML parts are never read for it.
    /// </summary>
    internal void CheckSignature(OpcPart part)
    {
        if (part.Content is not SourceEntryContent source || !ContentTypeSniffing.IsChecked(part.ContentType))
        {
            return;
        }

        ThrowIfDisposed();
        Span<byte> header = stackalloc byte[MediaSniffer.MaxBytes];
        int count = ContentTypesReader.ReadHeader(_reader, source.Entry, header);
        _ = ContentTypesReader.ReportIfContradicts(part.Name, part.ContentType, header[..count], _scope);
    }

    /// <summary>
    /// Reads a relationships part (FR-PKG-150 to FR-PKG-163). A part that is not well-formed XML is reported with PS0636 and gives an empty
    /// collection, so that one damaged relationships part does not make the package unusable.
    /// </summary>
    internal RelationshipCollection ReadRelationships(PartName relationshipsPart, ZipEntryInfo entry)
    {
        ThrowIfDisposed();
        using Stream stream = _reader.OpenEntry(entry);
        return ReadRelationships(relationshipsPart, stream, entry.UncompressedSize);
    }

    /// <summary>The read of a relationships part from its bytes, shared by the ZIP form and the flat OPC form of a package.</summary>
    internal RelationshipCollection ReadRelationships(PartName relationshipsPart, Stream stream, long? length = null)
    {
        var options = new RelationshipsReadOptions { PartExists = PartExists, KnownTypes = _options.KnownRelationshipTypes, NormalizeStrictTypes = _options.NormalizeStrictRelationshipTypes, ContentLength = length };
        try
        {
            return RelationshipsReader.Read(stream, relationshipsPart, _scope, options);
        }
        catch (XmlException exception)
        {
            string name = MessageText.Sanitize(relationshipsPart.Value);
            DiagnosticLocation location = exception.LineNumber > 0
                ? new DiagnosticLocation(PartName: name, Line: exception.LineNumber, Column: exception.LinePosition > 0 ? exception.LinePosition : null)
                : new DiagnosticLocation(PartName: name);
            _scope.Diagnostics.Report(DiagnosticDescriptors.InvalidRelationshipsPart, location, deduplicationKey: "xml");
            return new RelationshipCollection(relationshipsPart.GetSourcePartName());
        }
    }

    private static OpcPackage Load(ZipReader reader, PackageReadOptions options, OperationScope scope)
    {
        var package = new OpcPackage(reader, options, scope);
        try
        {
            package.Read();
            return package;
        }
        catch
        {
            package.Dispose();
            throw;
        }
    }

    // Steps 5 to 7 of the read pipeline (spec 06 section 6.1) and the OPC layer above them: map the items to parts, read the content types and
    // the package relationships, and leave every part backed by its entry.
    private void Read()
    {
        ImmutableArray<ZipEntryInfo> entries = _reader.Directory.Entries;
        ZipPartMapping mapped = ZipPartMapper.MapAll(entries, _reader.Validity, _scope);
        ImmutableArray<ZipItemMapping> mappings = mapped.Items;
        var relationshipsParts = new Dictionary<PartName, ZipEntryInfo>();
        var candidates = new List<(PartName Name, ZipEntryInfo Entry)>();
        var names = new HashSet<PartName>();
        CancellationCheckpoint checkpoint = _scope.CreateCheckpoint();
        for (int i = 0; i < entries.Length; i++)
        {
            checkpoint.Tick();
            if (mappings[i].IsPart && _reader.Validity.Entries[i].IsReadable)
            {
                candidates.Add((mappings[i].Name, entries[i]));
                names.Add(mappings[i].Name);
            }
        }

        // Relationships parts belong to their source part or to the package; one whose source does not exist stays an ordinary part.
        var ordinary = new List<(PartName Name, ZipEntryInfo Entry)>(candidates.Count);
        foreach ((PartName name, ZipEntryInfo entry) in candidates)
        {
            checkpoint.Tick();
            if (!name.IsRelationshipsPart)
            {
                ordinary.Add((name, entry));
                continue;
            }

            PartName? owner = name.GetSourcePartName();
            if (owner is { IsRelationshipsPart: true })
            {
                // Not part of the model (FR-PKG-157): the reader reports PS0635 without reading the stream.
                _ = RelationshipsReader.Read(Stream.Null, name, _scope);
            }
            else if (owner is not { } source || names.Contains(source))
            {
                relationshipsParts.Add(name, entry);
            }
            else
            {
                ordinary.Add((name, entry));
            }
        }

        // The content types are read without opening any part that declares one; signatures are checked when a part is first read.
        ContentTypesReadResult types = ContentTypesReader.Read(_reader, mappings, _options.RecoverContentTypes, _scope, checkSignatures: false);
        ContentTypes = types.Map;
        foreach ((PartName name, ZipEntryInfo entry) in ordinary)
        {
            checkpoint.Tick();
            string contentType = types.Map.GetContentType(name) ?? ConventionalContentTypes.Fallback;
            ZipEntryInfo? relationshipsEntry = null;
            if (name.TryGetRelationshipsPartName(out PartName relationshipsName))
            {
                relationshipsEntry = relationshipsParts.GetValueOrDefault(relationshipsName);
            }

            var part = new OpcPart(this, name, contentType, CreateContent(mapped, entry), relationshipsEntry);
            _parts.Add(part);
            _byName.Add(name, part);
        }

        Relationships = relationshipsParts.TryGetValue(PartName.PackageRelationships, out ZipEntryInfo? packageEntry)
            ? ReadRelationships(PartName.PackageRelationships, packageEntry)
            : new RelationshipCollection();
    }

    private bool PartExists(PartName name)
    {
        return _byName.ContainsKey(name);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
    }
}
