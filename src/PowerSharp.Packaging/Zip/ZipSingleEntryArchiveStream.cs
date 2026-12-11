// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// A read-only, seekable ZIP archive of one entry, made on the fly around the raw compressed bytes of an entry, so that
/// <see cref="ZipArchive"/> can decompress a method that <see cref="DeflateStream"/> cannot (Deflate64, FR-PKG-006, FR-PKG-012) without
/// parsing the central directory of the whole archive and without sharing the position of the real source.
/// </summary>
/// <remarks>
/// <para>
/// The stream is a central directory header and a local file header (about 70 bytes, in memory), then the compressed bytes of the entry, read
/// through the stream that the reader supplies (so a counting wrapper sees exactly the compressed bytes and nothing else), then the end of
/// central directory record (22 bytes, in memory). The central directory comes first and the end record points back to it, which is valid and
/// keeps every offset in the headers small, so the compressed data may be any size (the sizes go in a Zip64 extra field when they do not fit
/// in 32 bits). The entry is named <c>e</c>: the name, the timestamp and the attributes of the real entry have no use here, and the flags
/// are cleared (no encryption, no data descriptor, no UTF-8 name).
/// </para>
/// <para>
/// Everything is sized by the constants of the format; nothing here allocates from a size that the archive claims, and the stream never reads
/// the real central directory. The entry is index 0 of <see cref="ZipArchive.Entries"/>.
/// </para>
/// </remarks>
internal sealed class ZipSingleEntryArchiveStream : Stream
{
    private const uint LocalHeaderSignature = 0x04034B50;
    private const uint CentralHeaderSignature = 0x02014B50;
    private const uint EndRecordSignature = 0x06054B50;
    private const ushort Zip64FieldId = 0x0001;
    private const ushort VersionNeeded = 21;
    private const ushort VersionMadeBy = 21;
    private const ushort DosDateOf1980 = 0x0021;
    private const int LocalHeaderLength = 30;
    private const int CentralHeaderLength = 46;
    private const int EndRecordLength = 22;
    private const int Zip64FieldLength = 20;
    private const byte NameByte = (byte)'e';

    private readonly byte[] _prefix;
    private readonly byte[] _suffix;
    private readonly Stream _data;
    private readonly long _dataLength;
    private long _position;
    private bool _armed;
    private bool _closed;

    private ZipSingleEntryArchiveStream(byte[] prefix, byte[] suffix, Stream data, long dataLength)
    {
        _prefix = prefix;
        _suffix = suffix;
        _data = data;
        _dataLength = dataLength;
    }

    /// <inheritdoc />
    public override bool CanRead => !_closed;

    /// <inheritdoc />
    public override bool CanSeek => !_closed;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => _prefix.Length + _dataLength + _suffix.Length;

    /// <inheritdoc />
    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <summary>Builds the archive around the compressed bytes of an entry.</summary>
    /// <param name="entry">The entry; its method, CRC and sizes are the ones the headers carry.</param>
    /// <param name="data">The compressed bytes, as long as <see cref="ZipEntryInfo.CompressedSize"/>; disposed with the result.</param>
    /// <returns>The archive stream.</returns>
    public static ZipSingleEntryArchiveStream Create(ZipEntryInfo entry, Stream data)
    {
        long compressed = entry.CompressedSize;
        long uncompressed = entry.UncompressedSize;
        bool zip64 = compressed >= uint.MaxValue || uncompressed >= uint.MaxValue;
        uint compressed32 = zip64 ? uint.MaxValue : (uint)compressed;
        uint uncompressed32 = zip64 ? uint.MaxValue : (uint)uncompressed;
        int extraLength = zip64 ? Zip64FieldLength : 0;

        // Layout: [central header][local header][data][end record]. The central header starts at 0 and the local header follows it.
        int centralLength = CentralHeaderLength + 1 + extraLength;
        byte[] prefix = new byte[centralLength + LocalHeaderLength + 1];
        Span<byte> central = prefix.AsSpan(0, centralLength);
        BinaryPrimitives.WriteUInt32LittleEndian(central, CentralHeaderSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(central[4..], VersionMadeBy);
        BinaryPrimitives.WriteUInt16LittleEndian(central[6..], VersionNeeded);

        // Flags (8..9) stay 0.
        BinaryPrimitives.WriteUInt16LittleEndian(central[10..], entry.Method);

        // The time (12..13) stays 0.
        BinaryPrimitives.WriteUInt16LittleEndian(central[14..], DosDateOf1980);
        BinaryPrimitives.WriteUInt32LittleEndian(central[16..], entry.Crc32);
        BinaryPrimitives.WriteUInt32LittleEndian(central[20..], compressed32);
        BinaryPrimitives.WriteUInt32LittleEndian(central[24..], uncompressed32);
        BinaryPrimitives.WriteUInt16LittleEndian(central[28..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(central[30..], (ushort)extraLength);

        // Comment length, disk, attributes (32..41) and the local header offset (42..45, filled in below) stay 0 or follow.
        BinaryPrimitives.WriteUInt32LittleEndian(central[42..], (uint)centralLength);
        central[CentralHeaderLength] = NameByte;
        if (zip64)
        {
            Span<byte> extra = central[(CentralHeaderLength + 1)..];
            BinaryPrimitives.WriteUInt16LittleEndian(extra, Zip64FieldId);
            BinaryPrimitives.WriteUInt16LittleEndian(extra[2..], 16);
            BinaryPrimitives.WriteUInt64LittleEndian(extra[4..], (ulong)uncompressed);
            BinaryPrimitives.WriteUInt64LittleEndian(extra[12..], (ulong)compressed);
        }

        Span<byte> local = prefix.AsSpan(centralLength);
        BinaryPrimitives.WriteUInt32LittleEndian(local, LocalHeaderSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(local[4..], VersionNeeded);
        BinaryPrimitives.WriteUInt16LittleEndian(local[8..], entry.Method);
        BinaryPrimitives.WriteUInt16LittleEndian(local[12..], DosDateOf1980);
        BinaryPrimitives.WriteUInt32LittleEndian(local[14..], entry.Crc32);
        BinaryPrimitives.WriteUInt32LittleEndian(local[18..], compressed32);
        BinaryPrimitives.WriteUInt32LittleEndian(local[22..], uncompressed32);
        BinaryPrimitives.WriteUInt16LittleEndian(local[26..], 1);
        local[LocalHeaderLength] = NameByte;

        byte[] suffix = new byte[EndRecordLength];
        BinaryPrimitives.WriteUInt32LittleEndian(suffix, EndRecordSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(suffix.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(suffix.AsSpan(10), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(suffix.AsSpan(12), (uint)centralLength);

        // The central directory starts at offset 0 (bytes 16..19 of the end record stay 0).
        return new ZipSingleEntryArchiveStream(prefix, suffix, data, compressed);
    }

    /// <summary>
    /// Lets reads of the data region reach the compressed bytes. Until it is called the data region reads as zeros without touching the
    /// source; call it after <see cref="ZipArchive"/> has parsed the end and the central directory records and before the entry is opened.
    /// </summary>
    public void Arm()
    {
        _armed = true;
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        if (buffer.IsEmpty)
        {
            return 0;
        }

        long position = _position;
        if (position < _prefix.Length)
        {
            return CopyFrom(_prefix, position, buffer);
        }

        long dataEnd = _prefix.Length + _dataLength;
        if (position < dataEnd)
        {
            long remaining = dataEnd - position;
            if (buffer.Length > remaining)
            {
                buffer = buffer[..(int)remaining];
            }

            if (!_armed)
            {
                // The archive is being opened: ZipArchive looks for the end record in the last 4 KiB, which reaches into the data. Those bytes
                // are not read from the source, so that the compressed bytes that the monitor counts are only the ones that are decompressed.
                buffer.Clear();
                _position += buffer.Length;
                return buffer.Length;
            }

            _data.Position = position - _prefix.Length;
            int read = _data.Read(buffer);
            _position += read;
            return read;
        }

        long inSuffix = position - dataEnd;
        return inSuffix < _suffix.Length ? CopyFrom(_suffix, inSuffix, buffer) : 0;
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        long target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => Length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, "The value is not a seek origin."),
        };
        if (target < 0)
        {
            throw new IOException("An attempt was made to move the position before the beginning of the stream.");
        }

        _position = target;
        return target;
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override void SetLength(long value)
    {
        throw new NotSupportedException("The stream is read-only.");
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("The stream is read-only.");
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_closed)
        {
            _closed = true;
            _data.Dispose();
        }

        base.Dispose(disposing);
    }

    private int CopyFrom(byte[] source, long position, Span<byte> buffer)
    {
        int available = (int)(source.Length - position);
        int count = Math.Min(available, buffer.Length);
        source.AsSpan((int)position, count).CopyTo(buffer);
        _position += count;
        return count;
    }
}
