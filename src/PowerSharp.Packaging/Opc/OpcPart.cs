// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// One part of an <see cref="OpcPackage"/>: its name, its content type, its relationships and its content (ECMA-376-2:2021 clause 9.1;
/// FR-PKG-180, FR-PKG-183, FR-PKG-188).
/// </summary>
/// <remarks>
/// <para>
/// A part that was read from a package is backed by its source entry (FR-PKG-183): opening the package reads none of its bytes, and
/// <see cref="OpenRead"/> decompresses them on demand, every time it is called, through the monitored and CRC-checked entry stream of the ZIP
/// layer. The relationships of the part are read from its relationships part on the first access to <see cref="Relationships"/> and kept
/// from then on (FR-PKG-188). Both reads run in the operation scope that the package was opened in, so they fail with
/// <see cref="ObjectDisposedException"/> once that operation has ended or the package was disposed.
/// </para>
/// <para>
/// Relationships parts are not parts of this kind: the relationships of a part are <see cref="Relationships"/>, and those of the package are
/// <see cref="OpcPackage.Relationships"/>. A relationships part whose source part does not exist is kept as an ordinary part, so that it is not
/// lost. Reading the content of different parts from several threads at once is safe, and so is the first access to
/// <see cref="Relationships"/>; the collection itself is not thread-safe.
/// </para>
/// <para>
/// A part is edited through <see cref="OpenWrite"/>, which replaces its content with a blob of the package's blob store, through
/// <see cref="ContentType"/> and through its <see cref="Relationships"/>; <see cref="IsModified"/> tells whether any of that happened
/// (FR-PKG-187). Edits are not thread-safe: do not edit a package while another thread reads or edits it.
/// </para>
/// </remarks>
public sealed partial class OpcPart
{
    private readonly OpcPackage _package;
    private readonly ZipEntryInfo? _relationshipsEntry;
    private readonly Lock _gate = new();
    private PartContent _content;
    private string _contentType;
    private RelationshipCollection? _relationships;
    // The open write stream, which its caller owns and disposes; only its identity is kept here.
    private object? _writer;
    private int _signatureChecked;
    private bool _modified;
    private bool _deleted;

    internal OpcPart(OpcPackage package, PartName name, string contentType, PartContent content, ZipEntryInfo? relationshipsEntry)
    {
        _package = package;
        Name = name;
        _contentType = contentType;
        _content = content;
        _relationshipsEntry = relationshipsEntry;
    }

    /// <summary>Gets the name of the part; <see cref="OpcPackage.RenamePart(PartName, PartName)"/> changes it.</summary>
    public PartName Name { get; private set; }

    /// <summary>
    /// Gets or sets the content type of the part: as the content-types stream declares it, as it was inferred for a part that has none
    /// (FR-PKG-131, FR-PKG-132), or as it was set. Setting a different text sets <see cref="IsModified"/> and updates
    /// <see cref="OpcPackage.ContentTypes"/> (FR-PKG-187); setting the same text changes nothing.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is not a media type (<see cref="Opc.ContentType.TryParse(ReadOnlySpan{char}, out Opc.ContentType)"/>).</exception>
    /// <exception cref="InvalidOperationException">The part was deleted from its package.</exception>
    /// <exception cref="ObjectDisposedException">The package was disposed.</exception>
    public string ContentType
    {
        get => _contentType;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!Opc.ContentType.TryParse(value, out _))
            {
                throw new ArgumentException("The content type is not a media type (type/subtype with optional parameters).", nameof(value));
            }

            ThrowIfDeleted();
            if (string.Equals(_contentType, value, StringComparison.Ordinal))
            {
                return;
            }

            _contentType = value;
            _package.OnContentTypeChanged(this);
            _modified = true;
        }
    }

    /// <summary>
    /// Gets the relationships whose source is this part, in the order of its relationships part (FR-PKG-150). They are read on the first access
    /// (FR-PKG-188); a part without a relationships part has an empty collection. A relationships part that is not well-formed XML is reported
    /// with PS0636 and gives an empty collection.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The relationships were not read yet, and the package was disposed or its operation has ended.</exception>
    /// <exception cref="ResourceLimitExceededException">The relationships part exceeds a limit, for example <c>MaxRelationshipsPerPart</c>.</exception>
    public RelationshipCollection Relationships
    {
        get
        {
            RelationshipCollection? relationships = Volatile.Read(ref _relationships);
            if (relationships is not null)
            {
                return relationships;
            }

            lock (_gate)
            {
                _relationships ??= _relationshipsEntry is { } entry
                    ? _package.ReadRelationships(Name.GetRelationshipsPartName(), entry)
                    : new RelationshipCollection(Name);
                return _relationships;
            }
        }
    }

    /// <summary>Gets the size of the content in bytes as the package declares it, or <see langword="null"/> when it is not known.</summary>
    public long? Length => _content.Length;

    /// <summary>
    /// Gets a value indicating whether the content, the content type or the relationships of the part changed since the package was opened
    /// (FR-PKG-187), which format writers use to decide whether a part can be copied verbatim. It is <see langword="false"/> for every part of a
    /// package that was only read, and <see langword="true"/> for a part that was added (<see cref="OpcPackage.AddPart(PartName, string)"/>) or
    /// renamed (<see cref="OpcPackage.RenamePart(PartName, PartName)"/>), whose content was written (<see cref="OpenWrite"/>), whose content type
    /// was set to another text, or whose relationships were added, removed or rewritten, including the rewrite of a target that denoted a renamed
    /// part. Reading never sets it.
    /// </summary>
    public bool IsModified => _modified || Volatile.Read(ref _relationships) is { Version: not 0 };

    /// <summary>Gets a value indicating whether <see cref="Relationships"/> has been read (or created) already.</summary>
    internal bool RelationshipsLoaded => Volatile.Read(ref _relationships) is not null;

    /// <summary>Gets the content of the part: its source entry until <see cref="OpenWrite"/> replaced it.</summary>
    internal PartContent Content => Volatile.Read(ref _content);

    /// <summary>Gets a value indicating whether the part was deleted from its package.</summary>
    internal bool IsDeleted => _deleted;

    /// <summary>
    /// Opens the content of the part: a new, forward-only stream every time, bounded by the limits of the operation and checked against the
    /// CRC-32 of the package at its end (FR-PKG-009 to FR-PKG-013). The first open of a part whose declared content type names a media family
    /// also compares the type with the signature of the content and reports a contradiction with PS0681, without changing the type
    /// (FR-PKG-422).
    /// </summary>
    /// <returns>The stream; dispose it when done.</returns>
    /// <exception cref="ObjectDisposedException">The package was disposed or its operation has ended.</exception>
    /// <exception cref="CorruptDocumentException">The content cannot be decompressed (PS0610).</exception>
    public Stream OpenRead()
    {
        CheckSignatureOnce();
        return Content.OpenRead();
    }

    /// <summary>
    /// Opens the content of the part for a worker that reads ahead of the load (<see cref="Xml.XmlPartReadAhead"/>): the limits, the diagnostics and the cancellation of the stream are those of an operation of the worker, and
    /// the signature is not looked at, which <see cref="CheckSignatureOnce"/> does when the load comes to the part.
    /// </summary>
    /// <param name="scope">The operation of the worker.</param>
    /// <returns>The stream, or <see langword="null"/> when only the load can read the part.</returns>
    internal Stream? OpenReadAhead(OperationScope scope)
    {
        return Content switch
        {
            SourceEntryContent source => _package.OpenEntry(source.Entry, scope),
            BlobPartContent blob => blob.OpenRead(),
            _ => null,
        };
    }

    /// <summary>Compares the declared content type with the signature of the content, once: with the first read of the part.</summary>
    internal void CheckSignatureOnce()
    {
        if (Interlocked.Exchange(ref _signatureChecked, 1) == 0)
        {
            _package.CheckSignature(this);
        }
    }

    /// <summary>
    /// Opens a stream that replaces the content of the part (FR-PKG-183, FR-PKG-187). The bytes written to it are buffered within the policy of
    /// <see cref="PackageReadOptions.Blobs"/> (in memory while they fit, then in a temporary file when that is allowed), and when the stream is
    /// disposed they are stored in the blob store of the package and become the content of the part, which sets <see cref="IsModified"/>. Until
    /// then <see cref="OpenRead"/> returns the previous content. Writing nothing replaces the content with empty content.
    /// </summary>
    /// <returns>A forward-only, write-only stream; dispose it to commit the content.</returns>
    /// <remarks>
    /// <para>
    /// One write stream can be open per part at a time. The source package is never changed: the previous content stays in the source entry
    /// (or in the blob store) and a save writes the new one. Disposing the stream after the package was disposed discards the bytes. When the
    /// content does not fit in memory and temporary files are not allowed, the write fails with <see cref="ResourceLimitExceededException"/>
    /// (PS0511, limit <c>MemoryBudgetBytes</c>); after a failed write the stream accepts nothing more and disposing it discards the bytes, so the
    /// previous content stays. A failure of the commit itself is thrown by <see cref="Stream.Dispose()"/> and also leaves the previous content.
    /// </para>
    /// <para>
    /// The content of a written part is held twice for a moment when the stream is disposed: once in the buffer of the stream and once in the blob
    /// store, which copies it. Use one write stream per part rather than writing the same content to many parts; the store keeps equal content
    /// once.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">A write stream of the part is open already, or the part was deleted from its package.</exception>
    /// <exception cref="ObjectDisposedException">The package was disposed.</exception>
    public Stream OpenWrite()
    {
        ThrowIfDeleted();
        lock (_gate)
        {
            if (_writer is not null)
            {
                throw new InvalidOperationException("A write stream of the part " + Name.Value + " is open already; dispose it first.");
            }

            var writer = new PartWriteStream(this, _package);
            _writer = writer;
            return writer;
        }
    }

    /// <summary>
    /// Ends a write stream of the part: replaces the content with the blob that the stream stored, or only forgets the stream when it stored
    /// nothing (it failed, or the package was disposed).
    /// </summary>
    internal void EndWrite(PartWriteStream writer, PartContent? content)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_writer, writer))
            {
                _writer = null;
            }

            if (content is not null)
            {
                Volatile.Write(ref _content, content);
                _modified = true;
            }
        }
    }

    /// <summary>Gives the part a new name (FR-PKG-182); its relationships move with it.</summary>
    internal void Rename(PartName name)
    {
        Name = name;
        if (Volatile.Read(ref _relationships) is { } relationships)
        {
            relationships.MoveSource(name);
        }

        _modified = true;
    }

    /// <summary>Marks a part that was added to the package: it is new, so it is modified, and it has no relationships yet.</summary>
    internal void MarkAdded()
    {
        _modified = true;
        Volatile.Write(ref _relationships, new RelationshipCollection(Name));
    }

    /// <summary>Marks the part as deleted from its package (FR-PKG-181): it can still be read, but no longer changed.</summary>
    internal void MarkDeleted()
    {
        _deleted = true;
    }

    /// <summary>
    /// Gets the <c>pkg:compression</c> and <c>pkg:padding</c> attributes that the part had in the flat OPC document it was read from
    /// (FR-PKG-385), or <see langword="null"/> when it has none or was not read from one.
    /// </summary>
    internal FlatPartAttributes? FlatAttributes { get; private set; }

    /// <summary>
    /// Completes a part that a flat OPC reader built (T06.05.01): sets the content type it settled on, the relationships that its relationships
    /// part held and the flat attributes, and clears the modified mark that writing its content left, because a part that was only read is not
    /// modified (FR-PKG-187).
    /// </summary>
    internal void CompleteFlatRead(string contentType, RelationshipCollection? relationships, FlatPartAttributes? attributes)
    {
        _contentType = contentType;
        if (relationships is not null)
        {
            Volatile.Write(ref _relationships, relationships);
        }

        FlatAttributes = attributes;
        _modified = false;
    }

    private void ThrowIfDeleted()
    {
        _package.ThrowIfDisposedForEdit();
        if (_deleted)
        {
            throw new InvalidOperationException("The part " + Name.Value + " was deleted from its package.");
        }
    }
}

/// <summary>The content of a part: what <see cref="OpcPart.OpenRead"/> reads (FR-PKG-183).</summary>
internal abstract class PartContent
{
    /// <summary>Gets the size of the content, or <see langword="null"/> when it is not known.</summary>
    public abstract long? Length { get; }

    /// <summary>Opens a new stream over the content.</summary>
    /// <returns>The stream; the caller disposes it.</returns>
    public abstract Stream OpenRead();
}

/// <summary>
/// The content of a part that is still the entry of the source package: nothing is held in memory, and every open decompresses the entry
/// again (FR-PKG-183, FR-PKG-188). The entry is the one that a verbatim copy reads raw when the package is saved.
/// </summary>
internal sealed class SourceEntryContent : PartContent
{
    private readonly OpcPackage _package;

    public SourceEntryContent(OpcPackage package, ZipEntryInfo entry)
    {
        _package = package;
        Entry = entry;
    }

    /// <summary>Gets the entry of the source package.</summary>
    public ZipEntryInfo Entry { get; }

    /// <inheritdoc/>
    public override long? Length => Entry.UncompressedSize;

    /// <inheritdoc/>
    public override Stream OpenRead()
    {
        return _package.OpenEntry(Entry);
    }
}

/// <summary>
/// The content of a part that was written or added: a blob of the blob store of the package (FR-PKG-183), or nothing for a part that was added
/// and not written yet.
/// </summary>
internal sealed class BlobPartContent : PartContent
{
    private static readonly byte[] s_nothing = [];

    private readonly IBlobSource? _source;

    private BlobPartContent(BlobId blob, IBlobSource? source)
    {
        Blob = blob;
        _source = source;
    }

    /// <summary>Gets the content of a part that was added and not written: no bytes, and no blob.</summary>
    public static BlobPartContent Empty { get; } = new(default, null);

    /// <summary>Gets the identifier of the blob, or <c>default</c> for <see cref="Empty"/>.</summary>
    public BlobId Blob { get; }

    /// <inheritdoc/>
    public override long? Length => _source?.Length ?? 0;

    /// <summary>Creates the content of a blob of a store.</summary>
    /// <param name="store">The store; it must outlive the content.</param>
    /// <param name="blob">The blob.</param>
    /// <returns>The content.</returns>
    public static BlobPartContent For(BlobStore store, BlobId blob)
    {
        return new BlobPartContent(blob, store.Get(blob));
    }

    /// <inheritdoc/>
    public override Stream OpenRead()
    {
        return _source is null ? new MemoryStream(s_nothing, writable: false) : _source.OpenRead();
    }
}
