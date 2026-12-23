// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Pictures;

/// <summary>Whether the bytes of a metafile blip are compressed.</summary>
internal enum MetafileCompression : byte
{
    /// <summary>DEFLATE in a ZLIB stream (<c>msocompressionDeflate</c>).</summary>
    Deflate = 0x00,

    /// <summary>Not compressed (<c>msocompressionNone</c>).</summary>
    None = 0xFE,
}

/// <summary>The <c>OfficeArtMetafileHeader</c> before the bytes of an EMF, WMF or PICT blip ([MS-ODRAW] 2.2.31, FR-PPT-173).</summary>
/// <param name="UncompressedSize">The size of the metafile (<c>cbSize</c>).</param>
/// <param name="Left">The left side of the clipping rectangle (<c>rcBounds</c>).</param>
/// <param name="Top">The top of the clipping rectangle.</param>
/// <param name="Right">The right side of the clipping rectangle.</param>
/// <param name="Bottom">The bottom of the clipping rectangle.</param>
/// <param name="Width">The width to draw the metafile in, in EMU (<c>ptSize</c>).</param>
/// <param name="Height">The height to draw the metafile in, in EMU.</param>
/// <param name="StoredSize">The size of the bytes that follow (<c>cbSave</c>).</param>
/// <param name="Compression">Whether they are compressed.</param>
internal readonly record struct MetafileHeader(
    uint UncompressedSize,
    int Left,
    int Top,
    int Right,
    int Bottom,
    int Width,
    int Height,
    uint StoredSize,
    MetafileCompression Compression)
{
    /// <summary>The size of the header in bytes.</summary>
    internal const int Size = 34;

    /// <summary>Reads a header.</summary>
    /// <param name="source">At least <see cref="Size"/> bytes.</param>
    /// <returns>The header.</returns>
    internal static MetafileHeader Read(ReadOnlySpan<byte> source)
    {
        return new MetafileHeader(
            BinaryPrimitives.ReadUInt32LittleEndian(source),
            BinaryPrimitives.ReadInt32LittleEndian(source[4..]),
            BinaryPrimitives.ReadInt32LittleEndian(source[8..]),
            BinaryPrimitives.ReadInt32LittleEndian(source[12..]),
            BinaryPrimitives.ReadInt32LittleEndian(source[16..]),
            BinaryPrimitives.ReadInt32LittleEndian(source[20..]),
            BinaryPrimitives.ReadInt32LittleEndian(source[24..]),
            BinaryPrimitives.ReadUInt32LittleEndian(source[28..]),
            (MetafileCompression)source[32]);
    }

    /// <summary>
    /// Makes the header of a placeable metafile ([MS-WMF] 2.3.2.3). A blip holds its WMF without that header, and then the file states no size;
    /// PowerPoint adds the same header when it converts to PPTX.
    /// </summary>
    /// <returns>The 22 bytes; none when the rectangle or the size cannot be stated.</returns>
    internal byte[] CreatePlaceableHeader()
    {
        const double EmuPerInch = 914400;
        double inch = Width <= 0 ? 0 : Math.Round(((double)Right - Left) * EmuPerInch / Width);
        if (inch is < 1 or > ushort.MaxValue || Left != (short)Left || Top != (short)Top || Right != (short)Right || Bottom != (short)Bottom)
        {
            return [];
        }

        byte[] header = new byte[22];
        BinaryPrimitives.WriteUInt32LittleEndian(header, 0x9AC6CDD7);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(6), (short)Left);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(8), (short)Top);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(10), (short)Right);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(12), (short)Bottom);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), (ushort)inch);
        ushort checksum = 0;
        for (int i = 0; i < 20; i += 2)
        {
            checksum ^= BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(i));
        }

        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(20), checksum);
        return header;
    }
}

/// <summary>The content of a compressed metafile, which is inflated each time somebody reads it (FR-PPT-173, FR-PPT-432).</summary>
internal sealed class MetafileBlip
{
    private readonly BlobStore _blobs;
    private readonly BlobId _stored;
    private readonly MetafileHeader _header;
    private readonly PptLimits _limits;
    private readonly DiagnosticsReporter _reporter;
    private readonly DiagnosticLocation _location;
    private readonly byte[] _prefix;

    /// <summary>Initializes the content.</summary>
    /// <param name="blobs">The blob store that holds the compressed bytes and receives the metafile.</param>
    /// <param name="stored">The compressed bytes.</param>
    /// <param name="header">The header of the metafile.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="reporter">Receives PS2210 and PS0511 when the metafile is read.</param>
    /// <param name="location">Where the blip is.</param>
    /// <param name="prefix">Bytes to put before the inflated ones, or <see langword="null"/>.</param>
    internal MetafileBlip(BlobStore blobs, BlobId stored, MetafileHeader header, PptLimits limits, DiagnosticsReporter reporter, DiagnosticLocation location, byte[]? prefix = null)
    {
        _prefix = prefix ?? [];
        _blobs = blobs;
        _stored = stored;
        _header = header;
        _limits = limits;
        _reporter = reporter;
        _location = location;
    }

    /// <summary>Makes the content that the image collection inflates when it needs the bytes.</summary>
    /// <returns>The content.</returns>
    internal DeferredImage ToDeferredImage()
    {
        return new DeferredImage(_header.UncompressedSize + _prefix.Length, OpenRead, Resolve);
    }

    /// <summary>Opens the inflated metafile. A stream that is damaged or ends early gives the bytes before the damage.</summary>
    /// <returns>A forward-only stream.</returns>
    /// <exception cref="ResourceLimitExceededException">A read goes past the size or the ratio limit.</exception>
    internal Stream OpenRead()
    {
        Primitives.Blobs.IBlobSource source = _blobs.Get(_stored);
        var metafile = new InflatedMetafile(BoundedZlib.OpenRead(source.OpenRead(), source.Length, _limits, _reporter, _location), this);
        return _prefix.Length == 0 ? metafile : new PrefixedStream(_prefix, metafile);
    }

    private BlobId Resolve()
    {
        using Stream content = OpenRead();
        return _blobs.Add(content);
    }

    private void ReportMismatch(string what)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.BlipOrStorageDecompressionFailed))
        {
            _reporter.Report(DiagnosticDescriptors.BlipOrStorageDecompressionFailed, _location, default, string.Create(CultureInfo.InvariantCulture, $"{what}@{_location.ByteOffset}"));
        }
    }

    // Keeps what a damaged stream produced and compares the size at its end.
    private sealed class InflatedMetafile : Stream
    {
        private readonly BoundedZlibStream _source;
        private readonly MetafileBlip _owner;
        private bool _ended;

        internal InflatedMetafile(BoundedZlibStream source, MetafileBlip owner)
        {
            _source = source;
            _owner = owner;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException("The stream has no length.");

        public override long Position
        {
            get => throw new NotSupportedException("The stream has no position.");
            set => throw new NotSupportedException("The stream has no position.");
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            if (_ended || buffer.IsEmpty)
            {
                return 0;
            }

            int read;
            try
            {
                read = _source.Read(buffer);
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException)
            {
                _ended = true;
                _owner.ReportMismatch("metafile/data");
                return 0;
            }

            if (read == 0)
            {
                _ended = true;
                if (_source.BytesProduced != _owner._header.UncompressedSize)
                {
                    _owner.ReportMismatch("metafile/size");
                }
            }

            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException("The stream cannot seek.");
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException("The stream is read only.");
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException("The stream is read only.");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _source.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
