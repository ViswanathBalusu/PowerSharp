// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// One entry of the central directory of an archive that a <see cref="ZipPackageReader"/> opened: what a format reader needs to know about it
/// before it reads it (FR-PKG-003, FR-PKG-004, FR-PKG-032 to FR-PKG-035).
/// </summary>
/// <remarks>
/// The sizes, the CRC-32, the method and the offsets are what the central directory declares, after the Zip64 values are applied. Nothing
/// here is checked against the data; reading the entry checks the CRC-32 and the sizes and enforces the limits.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ZipPackageEntry
{
    internal ZipPackageEntry(ZipEntryInfo info, ZipEntryState state)
    {
        Info = info;
        IsReadable = state.IsReadable;
        DataOffset = state.IsReadable ? state.DataOffset : -1;
    }

    internal ZipEntryInfo Info { get; }

    /// <summary>Gets the position of the entry in the central directory.</summary>
    public int Index => Info.Index;

    /// <summary>Gets the item name, exactly as the archive spells it (no validation and no normalization).</summary>
    public string Name => Info.Name;

    /// <summary>Gets the compression method of the central directory: 0 stored, 8 Deflate, 9 Deflate64; other values make the entry unreadable.</summary>
    public ushort Method => Info.Method;

    /// <summary>Gets the CRC-32 of the uncompressed data that the central directory declares.</summary>
    public uint Crc32 => Info.Crc32;

    /// <summary>Gets the declared size of the compressed data.</summary>
    public long CompressedSize => Info.CompressedSize;

    /// <summary>Gets the declared size of the uncompressed data.</summary>
    public long UncompressedSize => Info.UncompressedSize;

    /// <summary>Gets the absolute offset of the local file header.</summary>
    public long LocalHeaderOffset => Info.LocalHeaderOffset;

    /// <summary>Gets the absolute offset of the compressed data, or -1 when the entry is not readable.</summary>
    public long DataOffset { get; }

    /// <summary>Gets a value indicating whether the name ends with a slash, which marks a folder item that has no data and is not a part.</summary>
    public bool IsFolder => Info.IsDirectory;

    /// <summary>
    /// Gets a value indicating whether the entry can be read: it is not a folder, its name maps to a part, no earlier entry has the same
    /// name up to ASCII case, it is neither encrypted nor compressed with an unknown method, and its data lies inside the archive and
    /// overlaps no other entry. The reasons of the entries that cannot be read were reported when the archive was opened.
    /// </summary>
    public bool IsReadable { get; }
}

/// <summary>
/// Reads the entries of a ZIP archive through the pre-scan, the validity checks and the monitored, CRC-checked entry streams of the packaging
/// layer, for format readers that are not OPC packages (the OpenDocument reader of chapter 23).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Open(Stream, OperationScope)"/> reads the end records and the central directory and decides which entries can be read, in that order, with the limits of
/// the operation applied before anything is allocated per entry (FR-PKG-031). <see cref="Open(Stream, OperationScope, ZipRecoveryMode)"/> does the same and, as its
/// recovery mode says, rebuilds the entry list from the local file headers when the central directory is damaged (FR-PKG-080, FR-PKG-082; spec 06 section 6.4). Entries that cannot be read are reported (PS0603 to PS0613)
/// and are not returned by <see cref="TryGetEntry"/>; they stay in <see cref="Entries"/> with <see cref="ZipPackageEntry.IsReadable"/> false.
/// </para>
/// <para>
/// This type is the narrow public face of the internal ZIP reader (<c>ZipDirectory</c>, <c>ZipEntryValidity</c>, <c>ZipReader</c>) until the
/// public ZIP types of IR-PKG-002 exist. The reader does not own the source stream and does not close it; nothing else may read the stream
/// while entry streams are open. Entry streams are lazy, forward-only and registered with the operation scope.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ZipPackageReader : IDisposable
{
    private readonly Stream _source;
    private readonly OperationScope _scope;
    private readonly ZipReader _reader;
    private readonly ImmutableArray<ZipPackageEntry> _entries;
    private readonly Dictionary<string, ZipPackageEntry> _byName;

    private ZipPackageReader(
        Stream source,
        OperationScope scope,
        ZipReader reader,
        ImmutableArray<ZipPackageEntry> entries,
        Dictionary<string, ZipPackageEntry> byName,
        bool wasRecovered)
    {
        WasRecovered = wasRecovered;
        _source = source;
        _scope = scope;
        _reader = reader;
        _entries = entries;
        _byName = byName;
    }

    /// <summary>Gets every entry of the central directory, in directory order, including folders and entries that cannot be read.</summary>
    public IReadOnlyList<ZipPackageEntry> Entries => _entries;

    /// <summary>
    /// Gets a value indicating whether the entries were rebuilt from the local file headers instead of being read from the central directory
    /// (FR-PKG-080, FR-PKG-082): the flag that inspection reports as <c>package.recovered</c>. PS0615 was reported when it is set.
    /// </summary>
    public bool WasRecovered { get; }

    /// <summary>Opens an archive: reads its central directory and decides which entries can be read.</summary>
    /// <param name="seekableSource">The archive, readable and seekable. It stays open when the reader is disposed.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation and registration of the entry streams.</param>
    /// <returns>The reader; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="seekableSource"/> cannot be read or sought.</exception>
    /// <exception cref="ResourceLimitExceededException">The source is larger than <c>MaxInputBytes</c> or the archive has more entries than <c>MaxPackageEntries</c> (PS0511).</exception>
    /// <exception cref="UnsupportedFormatException">The archive or one of its entries is on a disk other than 0 (PS0605).</exception>
    /// <exception cref="CorruptDocumentException">The end records or the central directory are inconsistent, or the source is not a ZIP archive (PS0610).</exception>
    public static ZipPackageReader Open(Stream seekableSource, OperationScope scope)
    {
        return Open(seekableSource, scope, ZipRecoveryMode.Off);
    }

    /// <summary>
    /// Opens an archive like <see cref="Open(Stream, OperationScope)"/>, and, as <paramref name="recovery"/> says, rebuilds the entry list from the
    /// local file headers when the end records or the central directory are missing, cut off or inconsistent (FR-PKG-080 to FR-PKG-084).
    /// </summary>
    /// <param name="seekableSource">The archive, readable and seekable. It stays open when the reader is disposed.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation and registration of the entry streams.</param>
    /// <param name="recovery">
    /// <see cref="ZipRecoveryMode.Off"/> never rebuilds the list; <see cref="ZipRecoveryMode.OnFailure"/> rebuilds it when the central directory fails
    /// with PS0610; <see cref="ZipRecoveryMode.Always"/> ignores the central directory. A rebuilt list is reported with PS0615 and flagged by
    /// <see cref="WasRecovered"/>; a truncated final entry is dropped with PS0616.
    /// </param>
    /// <returns>The reader; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="seekableSource"/> cannot be read or sought.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="recovery"/> is not a defined value.</exception>
    /// <exception cref="ResourceLimitExceededException">The source is larger than <c>MaxInputBytes</c> or the archive has more entries than <c>MaxPackageEntries</c> (PS0511).</exception>
    /// <exception cref="UnsupportedFormatException">The archive or one of its entries is on a disk other than 0 (PS0605).</exception>
    /// <exception cref="CorruptDocumentException">The structure is damaged (PS0610) and recovery is off or finds no entry, or the source is not a ZIP archive.</exception>
    public static ZipPackageReader Open(Stream seekableSource, OperationScope scope, ZipRecoveryMode recovery)
    {
        ArgumentNullException.ThrowIfNull(seekableSource);
        ArgumentNullException.ThrowIfNull(scope);
        if (!seekableSource.CanRead || !seekableSource.CanSeek)
        {
            throw new ArgumentException("The source must be readable and seekable.", nameof(seekableSource));
        }

        var directory = ZipDirectory.Scan(seekableSource, new ZipReadOptions { Recovery = recovery }, scope);
        var reader = new ZipReader(seekableSource, directory, scope);
        try
        {
            ImmutableArray<ZipPackageEntry>.Builder entries = ImmutableArray.CreateBuilder<ZipPackageEntry>(directory.Entries.Length);
            var byName = new Dictionary<string, ZipPackageEntry>(directory.Entries.Length, StringComparer.Ordinal);
            foreach (ZipEntryInfo info in directory.Entries)
            {
                var entry = new ZipPackageEntry(info, reader.Validity.Entries[info.Index]);
                entries.Add(entry);
                if (entry.IsReadable)
                {
                    byName.TryAdd(entry.Name, entry);
                }
            }

            return new ZipPackageReader(seekableSource, scope, reader, entries.MoveToImmutable(), byName, directory.WasRecovered);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    /// <summary>Finds a readable entry by its exact name (ordinal comparison).</summary>
    /// <param name="name">The item name.</param>
    /// <param name="entry">The entry when found.</param>
    /// <returns><see langword="true"/> when the archive has a readable entry with this name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool TryGetEntry(string name, [NotNullWhen(true)] out ZipPackageEntry? entry)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out entry);
    }

    /// <summary>
    /// Opens the decompressed bytes of an entry: a lazy, forward-only stream that is bounded by the limits of the operation and checks the
    /// CRC-32 and the size at its end (FR-PKG-009 to FR-PKG-013).
    /// </summary>
    /// <param name="entry">A readable entry of this reader.</param>
    /// <returns>The stream; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entry"/> is not an entry of this reader, or it cannot be read.</exception>
    /// <exception cref="ObjectDisposedException">The reader or the operation scope was disposed or has ended.</exception>
    /// <exception cref="CorruptDocumentException">The entry cannot be decompressed (PS0610).</exception>
    public Stream OpenEntry(ZipPackageEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return _reader.OpenEntry(entry.Info);
    }

    /// <summary>
    /// Opens the compressed bytes of an entry with the method, the CRC-32 and the sizes that the central directory declares, for a verbatim copy into
    /// another archive (FR-PKG-014, FR-PKG-067): pass the result to <see cref="DeterministicZipWriter.CopyRawEntry"/>, which keeps the method, the
    /// CRC-32 and both sizes, verifies the CRC-32 once before it trusts them, and adds Zip64 fields only where the new offset needs them.
    /// Nothing is decompressed or checked here, and the content of the entry is not checked against any content type.
    /// </summary>
    /// <param name="entry">A readable entry of this reader.</param>
    /// <returns>The raw entry; the caller disposes it. It is registered with the operation scope, so it is unusable once the operation has ended.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entry"/> is not an entry of this reader, or it cannot be read.</exception>
    /// <exception cref="ObjectDisposedException">The reader or the operation scope was disposed or has ended.</exception>
    /// <remarks>
    /// Spec 06 names this member <c>ZipReader.OpenRawEntry</c>; <c>ZipReader</c> stays internal until the public ZIP types of IR-PKG-002 exist, and
    /// this reader is the public face that stands in for it (see the remarks of the type).
    /// </remarks>
    public RawZipEntry OpenRawEntry(ZipPackageEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return _reader.OpenRawEntry(entry.Info);
    }

    /// <summary>
    /// Creates the safe XML reader of an entry (<see cref="SafeXml"/>): the limits of the operation apply, and, because the entry can be
    /// opened again, characters that XML 1.0 forbids are replaced and reported (FR-PKG-444) when <paramref name="options"/> asks for it.
    /// Disposing the reader closes the entry.
    /// </summary>
    /// <param name="entry">A readable entry of this reader.</param>
    /// <param name="options">The options of the XML reader, for example DTDs ignored for ODF.</param>
    /// <param name="partName">The name that diagnostics and limit failures use for the entry, or <see langword="null"/> to use the item name.</param>
    /// <returns>A reader positioned before the first node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entry"/> is not an entry of this reader, or it cannot be read.</exception>
    public XmlReader CreateXmlReader(ZipPackageEntry entry, SafeXmlReaderOptions options, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(options);
        return SafeXml.CreateReader(() => _reader.OpenEntry(entry.Info), options, _scope, partName ?? entry.Name);
    }

    /// <summary>
    /// Reads the length of the extra field of the local file header of an entry (a header that cannot be read has none).
    /// </summary>
    /// <param name="entry">An entry of this reader.</param>
    /// <returns>The length in bytes, 0 when the entry has no extra field in its local header or the header cannot be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    public int GetLocalExtraFieldLength(ZipPackageEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ZipLocalHeaders.Read(_source, entry.LocalHeaderOffset, out ZipLocalHeader header) == ZipLocalHeaderStatus.Valid
            ? header.ExtraLength
            : 0;
    }

    /// <summary>Ends the reader: later opens of entries fail. Entry streams that are open stay valid; the source stays open.</summary>
    public void Dispose()
    {
        _reader.Dispose();
    }
}
