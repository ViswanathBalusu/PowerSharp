// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// Reads the sectors of a compound file from a seekable source ([MS-CFB] sections 2.1 and 2.2, spec 06 section 6.10 step 1,
/// FR-PKG-330 and FR-PKG-339).
/// </summary>
/// <remarks>
/// <para>
/// Sector <c>n</c> starts at byte <c>(n + 1) * SectorSize</c>: the header occupies the space of sector -1, which is 512 bytes in a
/// version 3 file and a full 4,096-byte sector in a version 4 file. A file whose length is not a multiple of the sector size is read
/// as if padded with zero bytes up to the end of its last sector (and, for a version 4 file shorter than its header sector, of the
/// header sector), reported once with PS0675; <see cref="SectorCount"/> counts the last partial sector. Nothing is read from the
/// source until a sector is asked for, apart from the header.
/// </para>
/// <para>
/// The reader leaves the source open and does not own it. It moves the position of the source, so it is not thread-safe and the
/// caller must not use the source while a read is in progress. Whether a sector number is part of a chain is the business of the
/// callers that walk chains (<see cref="IsRegularSector(uint)"/> and <see cref="Contains(uint)"/> help them check); asking for a sector
/// that the file does not contain is an <see cref="ArgumentOutOfRangeException"/>.
/// </para>
/// </remarks>
internal sealed class CfbSectorReader
{
    private readonly Stream _source;

    private CfbSectorReader(Stream source, CfbHeader header, long length, long sectorCount)
    {
        _source = source;
        Header = header;
        SourceLength = length;
        SectorCount = sectorCount;
    }

    /// <summary>Gets the validated header.</summary>
    public CfbHeader Header { get; }

    /// <summary>Gets the size of a sector in bytes: 512 for version 3, 4,096 for version 4.</summary>
    public int SectorSize => Header.SectorSize;

    /// <summary>Gets the length of the source in bytes, as measured when the reader was opened.</summary>
    public long SourceLength { get; }

    /// <summary>
    /// Gets the number of sectors that the file contains after its header sector, counting a partial last sector. Every chain walk is
    /// bounded by it (FR-PKG-332, FR-PKG-525).
    /// </summary>
    public long SectorCount { get; }

    /// <summary>Gets a value that tells whether the file ends inside a sector, so that the missing bytes read as zero (PS0675).</summary>
    public bool IsTruncated => SourceLength % SectorSize != 0;

    /// <summary>Opens a source: reads the header (and for version 4 the rest of the header sector) and validates it.</summary>
    /// <param name="source">The seekable, readable source. The reader does not dispose it.</param>
    /// <param name="diagnostics">The reporter for PS0670 and PS0675 and for the failure of an unreadable header.</param>
    /// <returns>The reader.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> cannot be read or sought.</exception>
    /// <exception cref="CorruptDocumentException">The header is not that of a readable compound file (PS0671).</exception>
    public static CfbSectorReader Open(Stream source, DiagnosticsReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("A compound file is read from a seekable, readable stream.", nameof(source));
        }

        long length = source.Length;
        Span<byte> headerBytes = stackalloc byte[CfbConstants.HeaderSize];
        int read = ReadAt(source, 0, headerBytes);
        headerBytes[read..].Clear();

        // A source shorter than the header fails here with the length that was read.
        var header = CfbHeader.Read(headerBytes[..read], diagnostics);

        int sectorSize = header.SectorSize;
        long body = length - sectorSize;
        long sectorCount = body <= 0 ? 0 : (body + sectorSize - 1) / sectorSize;
        var reader = new CfbSectorReader(source, header, length, sectorCount);

        if (header.IsVersion4)
        {
            reader.CheckHeaderSectorPadding(diagnostics);
        }

        if (reader.IsTruncated)
        {
            diagnostics.Report(DiagnosticDescriptors.CfbTruncatedSector, new DiagnosticLocation(ByteOffset: length));
        }

        return reader;
    }

    /// <summary>Gets the offset of the first byte of a sector: <c>(sector + 1) * SectorSize</c>.</summary>
    /// <param name="sector">A regular sector number (at most <see cref="CfbConstants.MaxRegularSector"/>); it need not exist in the file.</param>
    /// <returns>The byte offset in the file.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sector"/> is a special sector number (above <see cref="CfbConstants.MaxRegularSector"/>).</exception>
    public long GetSectorOffset(uint sector)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sector, CfbConstants.MaxRegularSector);
        return (sector + 1L) << Header.SectorShift;
    }

    /// <summary>Tells whether a number is a regular sector number, as opposed to FREESECT, ENDOFCHAIN, FATSECT, DIFSECT or the reserved number.</summary>
    /// <param name="sector">The sector number.</param>
    /// <returns><see langword="true"/> when the number is at most <see cref="CfbConstants.MaxRegularSector"/>.</returns>
    public static bool IsRegularSector(uint sector)
    {
        return sector <= CfbConstants.MaxRegularSector;
    }

    /// <summary>Tells whether the file contains a sector (a partial last sector counts).</summary>
    /// <param name="sector">The sector number.</param>
    /// <returns><see langword="true"/> when the number is regular and below <see cref="SectorCount"/>.</returns>
    public bool Contains(uint sector)
    {
        return sector <= CfbConstants.MaxRegularSector && sector < SectorCount;
    }

    /// <summary>Reads a whole sector.</summary>
    /// <param name="sector">The sector number; the file must contain it.</param>
    /// <param name="destination">The buffer; exactly <see cref="SectorSize"/> bytes. Bytes beyond the end of the file are zero.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sector"/> is not in the file, or <paramref name="destination"/> is not one sector long.</exception>
    /// <exception cref="IOException">The source fails.</exception>
    public void ReadSector(uint sector, Span<byte> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(destination.Length, SectorSize);
        Read(sector, 0, destination);
    }

    /// <summary>Reads a range of a sector, for example one mini sector of the mini stream or one directory entry.</summary>
    /// <param name="sector">The sector number; the file must contain it.</param>
    /// <param name="offsetInSector">The byte offset inside the sector.</param>
    /// <param name="destination">The buffer. Bytes beyond the end of the file are zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="sector"/> is not in the file, or the range does not lie inside the sector.
    /// </exception>
    /// <exception cref="IOException">The source fails.</exception>
    public void Read(uint sector, int offsetInSector, Span<byte> destination)
    {
        if (!Contains(sector))
        {
            throw new ArgumentOutOfRangeException(nameof(sector), "The file does not contain this sector.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(offsetInSector);
        if (offsetInSector > SectorSize || destination.Length > SectorSize - offsetInSector)
        {
            throw new ArgumentOutOfRangeException(nameof(destination), "The range does not lie inside one sector.");
        }

        int read = ReadAt(_source, GetSectorOffset(sector) + offsetInSector, destination);
        destination[read..].Clear();
    }

    // Reads up to destination.Length bytes at an absolute offset; fewer than that only at the end of the source.
    private static int ReadAt(Stream source, long offset, Span<byte> destination)
    {
        if (offset >= source.Length || destination.IsEmpty)
        {
            return 0;
        }

        source.Position = offset;
        return source.ReadAtLeast(destination, destination.Length, throwOnEndOfStream: false);
    }

    // [MS-CFB] 2.2: the header sector of a version 4 file is 4,096 bytes, the bytes after the 512-byte header being zero.
    private void CheckHeaderSectorPadding(DiagnosticsReporter diagnostics)
    {
        Span<byte> chunk = stackalloc byte[CfbConstants.HeaderSize];
        for (long offset = CfbConstants.HeaderSize; offset < SectorSize; offset += chunk.Length)
        {
            int read = ReadAt(_source, offset, chunk);
            if (chunk[..read].IndexOfAnyExcept((byte)0) >= 0)
            {
                CfbHeader.ReportDeviation(diagnostics, "Header.Padding", offset);
                return;
            }

            if (read < chunk.Length)
            {
                return;
            }
        }
    }
}
