// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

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
/// </remarks>
public sealed class OpcPart
{
    private readonly OpcPackage _package;
    private readonly PartContent _content;
    private readonly ZipEntryInfo? _relationshipsEntry;
    private readonly Lock _gate = new();
    private RelationshipCollection? _relationships;
    private int _signatureChecked;

    internal OpcPart(OpcPackage package, PartName name, string contentType, PartContent content, ZipEntryInfo? relationshipsEntry)
    {
        _package = package;
        Name = name;
        ContentType = contentType;
        _content = content;
        _relationshipsEntry = relationshipsEntry;
    }

    /// <summary>Gets the name of the part.</summary>
    public PartName Name { get; }

    /// <summary>
    /// Gets the content type of the part as the content-types stream declares it, or as it was inferred for a part that has none (FR-PKG-131,
    /// FR-PKG-132).
    /// </summary>
    public string ContentType { get; }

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
    /// (FR-PKG-187). It is <see langword="false"/> for every part of a package that was only read.
    /// </summary>
    public bool IsModified { get; }

    /// <summary>Gets a value indicating whether <see cref="Relationships"/> has been read (or created) already.</summary>
    internal bool RelationshipsLoaded => Volatile.Read(ref _relationships) is not null;

    /// <summary>Gets the content of the part.</summary>
    internal PartContent Content => _content;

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
        if (Interlocked.Exchange(ref _signatureChecked, 1) == 0)
        {
            _package.CheckSignature(this);
        }

        return _content.OpenRead();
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
