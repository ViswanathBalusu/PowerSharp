// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Ole;

/// <summary>
/// The compound file of an OLE object, a control or a VBA project (<c>ExOleObjStg</c>, <c>ExControlStg</c> and <c>VbaProjectStg</c>, which share the
/// record type <c>RT_ExternalOleObjectStg</c>): the bytes as stored, or a size and a ZLIB stream (FR-PPT-235, FR-PPT-239). It is inflated each time
/// somebody asks for its bytes, never by the load, and nothing in it is run or opened.
/// </summary>
internal sealed class ExOleObjStg : IBlobSource
{
    /// <summary>The <c>recInstance</c> of a compressed storage.</summary>
    internal const ushort CompressedInstance = 1;

    private readonly ReadOnlySequence<byte> _content;
    private readonly PptLimits _limits;
    private readonly DiagnosticsReporter _reporter;
    private readonly DiagnosticLocation _location;

    private ExOleObjStg(ReadOnlySequence<byte> content, bool isCompressed, long size, PptLimits limits, DiagnosticsReporter reporter, DiagnosticLocation location)
    {
        _content = content;
        IsCompressed = isCompressed;
        Length = size;
        _limits = limits;
        _reporter = reporter;
        _location = location;
    }

    /// <summary>Gets a value indicating whether the record holds a ZLIB stream.</summary>
    internal bool IsCompressed { get; }

    /// <summary>Gets the size of the compound file, which a compressed record states.</summary>
    public long Length { get; }

    /// <summary>Finds a storage by its persist identifier. A reference that leads nowhere is reported by the store with PS2203.</summary>
    /// <param name="store">The persist object store of the file.</param>
    /// <param name="persistIdRef">The reference; 0 for none.</param>
    /// <param name="limits">The limits of the load.</param>
    /// <param name="reporter">The reporter that also receives the damage found later.</param>
    /// <returns>The storage, or <see langword="null"/>.</returns>
    internal static ExOleObjStg? Find(PersistObjectStore store, uint persistIdRef, PptLimits limits, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(store);
        return persistIdRef != 0 && store.TryGet(persistIdRef, PersistObjectRecordKind.Storage, out PersistObject found) == PersistLookupStatus.Found
            ? Read(found.Reader, found.Record, limits, reporter)
            : null;
    }

    /// <summary>Reads the record of a storage.</summary>
    /// <param name="reader">The reader of the record.</param>
    /// <param name="record">The record.</param>
    /// <param name="limits">The limits of the load.</param>
    /// <param name="reporter">The reporter that also receives the damage found later.</param>
    /// <returns>The storage; <see langword="null"/> when a compressed record is too short to state its size, which is reported with PS2204.</returns>
    internal static ExOleObjStg? Read(RecordReader reader, in RecordEntry record, PptLimits limits, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(reporter);
        var location = new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName, ByteOffset: record.Offset);
        if (record.Header.Instance != CompressedInstance)
        {
            ReadOnlySequence<byte> stored = reader.Body(record);
            return new ExOleObjStg(stored, false, stored.Length, limits, reporter, location);
        }

        return reader.TryGetBody(record, sizeof(uint), out ReadOnlySequence<byte> body)
            ? new ExOleObjStg(body.Slice(sizeof(uint)), true, DocumentReports.ReadUInt32(body, 0), limits, reporter, location)
            : null;
    }

    /// <summary>Gets the bytes of the compound file.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns><see langword="false"/> when the ZLIB stream is damaged, which is reported with PS2210.</returns>
    /// <exception cref="ResourceLimitExceededException">The stated or the actual size exceeds <c>MaxDecompressedBlobBytes</c> or <c>MaxZlibExpansionRatio</c>.</exception>
    internal bool TryGetBytes([NotNullWhen(true)] out byte[]? bytes)
    {
        if (!IsCompressed)
        {
            bytes = _content.ToArray();
            return true;
        }

        bool isRead = BoundedZlib.TryInflate(_content, Length, _limits, _reporter, _location, CancellationToken.None, out byte[] output) == ZlibInflateStatus.Ok;
        bytes = isRead ? output : null;
        return isRead;
    }

    /// <summary>Adds the compound file to a blob store. Of a damaged ZLIB stream the stored bytes are added, so that they are not lost.</summary>
    /// <param name="blobs">The store.</param>
    /// <returns>The blob.</returns>
    /// <exception cref="ResourceLimitExceededException">A limit for decompressed data is exceeded.</exception>
    internal BlobId Register(BlobStore blobs)
    {
        ArgumentNullException.ThrowIfNull(blobs);
        return IsCompressed && TryGetBytes(out byte[]? inflated) ? blobs.Add(inflated) : RecordBlobs.Add(blobs, _content);
    }

    /// <summary>Opens the compound file.</summary>
    /// <returns>A stream over the bytes.</returns>
    /// <exception cref="CorruptDocumentException">The ZLIB stream is damaged.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit for decompressed data is exceeded.</exception>
    public Stream OpenRead()
    {
        if (!TryGetBytes(out byte[]? bytes))
        {
            PptErrors.ThrowCorrupt(
                _reporter,
                DiagnosticDescriptors.BlipOrStorageDecompressionFailed,
                "The compressed storage cannot be decompressed.",
                PptStreamSet.PowerPointDocumentName,
                _location.ByteOffset);
        }

        return new MemoryStream(bytes, writable: false);
    }
}

/// <summary>Adds parts of records to a blob store.</summary>
internal static class RecordBlobs
{
    /// <summary>Adds bytes of the file, which the store reads in place when they lie in one array.</summary>
    /// <param name="blobs">The store.</param>
    /// <param name="content">The bytes.</param>
    /// <returns>The blob.</returns>
    internal static BlobId Add(BlobStore blobs, in ReadOnlySequence<byte> content)
    {
        ArgumentNullException.ThrowIfNull(blobs);
        return content is { IsSingleSegment: true, IsEmpty: false } && MemoryMarshal.TryGetArray(content.First, out ArraySegment<byte> segment)
            ? blobs.AddRange(() => new MemoryStream(segment.Array!, writable: false), segment.Offset, segment.Count)
            : blobs.Add(content.ToArray());
    }
}
