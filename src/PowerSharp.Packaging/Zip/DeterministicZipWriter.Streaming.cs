// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;

namespace PowerSharp.Packaging.Zip;

/// <summary>The streaming layout of <see cref="DeterministicZipWriter"/> (<see cref="ZipWriteMode.Streaming"/>; FR-PKG-054, FR-PKG-060; spec 06 section 6.3 step 3).</summary>
/// <remarks>
/// <para>
/// A streamed entry has general-purpose bit 3 set. Its local header holds CRC 0 and sizes 0 (and, with <see cref="Zip64Mode.Always"/>, a Zip64
/// field with zero sizes), the data follows as the Deflate encoder or the stored copy produces it, and a signed data descriptor (APPNOTE 4.3.9)
/// with the CRC-32 and the sizes ends the entry. The output is only ever written forward, so it can be a pipe or a network stream.
/// </para>
/// <para>
/// The local header is written when the entry's method is known and the first data is ready: for an entry with the default compression and
/// <see cref="IncompressibleContentPolicy.Store"/> and no decisive content type that is after the first 64 KiB block or the end of the entry,
/// because the first bytes decide (FR-PKG-056). An empty entry gets its header and descriptor at the end, as a stored entry with CRC 0 and sizes
/// 0 (FR-PKG-057).
/// </para>
/// <para>
/// The descriptor has 64-bit sizes when the entry has Zip64 sizes: always with <see cref="Zip64Mode.Always"/>, and with
/// <see cref="Zip64Mode.IfNecessary"/> when the uncompressed or compressed size reaches 0xFFFFFFFF, which is only known after the data; the
/// central directory header then carries the Zip64 field (as Info-ZIP and Java do for streamed entries). <see cref="Zip64Mode.Never"/> fails with
/// PS0620 as soon as an entry reaches that size or its local header would start at an offset that needs a Zip64 field.
/// </para>
/// </remarks>
public sealed partial class DeterministicZipWriter
{
    /// <summary>Writes the local header of a streamed entry: decides the Zip64 fields that the header and the central directory need for the offset.</summary>
    private void WriteStreamingHeader(EntryStream entry, StreamingSink sink)
    {
        _checkpoint.Check();
        long offset = _position;
        bool offsetNeeds = offset >= Zip64Threshold;
        if (_options.Zip64 == Zip64Mode.Never && offsetNeeds)
        {
            ThrowZip64Required(entry.ItemName, offset, "The entry starts too far into the archive for the 32-bit offset field.");
        }

        bool always = _options.Zip64 == Zip64Mode.Always;
        ushort flags = (ushort)((Ascii.IsValid(entry.ItemName) ? 0 : ZipRecordWriter.Utf8NameFlag) | ZipRecordWriter.DataDescriptorFlag);
        var header = new ZipWrittenEntry(
            entry.NameBytes,
            flags,
            entry.Method,
            Crc32: 0,
            CompressedSize: 0,
            UncompressedSize: 0,
            offset,
            SizesInZip64: always,
            OffsetInZip64: always || offsetNeeds);
        int length = ZipRecordWriter.WriteDeferredLocalHeader(_headerBuffer.Span, header, _dosTime, _dosDate);
        WriteOutput(_headerBuffer.Span[..length], entry.ItemName);
        sink.HeaderWritten(header);
    }

    /// <summary>Ends a streamed entry: writes its header if no data did, then the data descriptor, and records the entry for the central directory.</summary>
    private void CommitStreamingEntry(EntryStream entry, StreamingSink sink, uint crc, long uncompressedSize)
    {
        try
        {
            _checkpoint.Check();
            if (!sink.IsHeaderWritten)
            {
                WriteStreamingHeader(entry, sink);
            }

            ZipWrittenEntry header = sink.Header;
            long compressedSize = sink.CompressedSize;
            bool sizesNeed = uncompressedSize >= Zip64Threshold || compressedSize >= Zip64Threshold;
            if (_options.Zip64 == Zip64Mode.Never && sizesNeed)
            {
                ThrowZip64Required(entry.ItemName, header.LocalHeaderOffset, "The entry is too large for the 32-bit size fields.");
            }

            ZipWrittenEntry written = header with
            {
                Method = entry.Method,
                Crc32 = crc,
                CompressedSize = compressedSize,
                UncompressedSize = uncompressedSize,
                SizesInZip64 = _options.Zip64 == Zip64Mode.Always || sizesNeed,
            };
            int length = ZipRecordWriter.WriteDataDescriptor(_headerBuffer.Span, written);
            WriteOutput(_headerBuffer.Span[..length], entry.ItemName);
            _entries.Add(written);
            _progress.SetCompleted(_position, entry.ItemName);
        }
        catch
        {
            Fault();
            throw;
        }
    }

    /// <summary>
    /// The sink of the compressed (or stored) bytes of a streamed entry: it writes the local header before the first byte, counts the bytes and
    /// passes them to the output.
    /// </summary>
    private sealed class StreamingSink : Stream
    {
        private readonly DeterministicZipWriter _writer;
        private readonly EntryStream _entry;
        private ZipWrittenEntry _header;
        private bool _headerWritten;
        private bool _discard;

        public StreamingSink(DeterministicZipWriter writer, EntryStream entry)
        {
            _writer = writer;
            _entry = entry;
        }

        public bool IsHeaderWritten => _headerWritten;

        /// <summary>Gets the header as written; it carries the flags, the offset and the Zip64 decisions of the entry.</summary>
        public ZipWrittenEntry Header => _header;

        /// <summary>Gets the number of data bytes written so far.</summary>
        public long CompressedSize { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public void HeaderWritten(in ZipWrittenEntry header)
        {
            _header = header;
            _headerWritten = true;
        }

        /// <summary>
        /// Makes the sink ignore what it is given, for an entry that is abandoned: the Deflate encoder that is disposed with it would otherwise
        /// write its final block to an output that may have failed already.
        /// </summary>
        public void Discard()
        {
            _discard = true;
        }

        /// <summary>Fails with PS0620 under <see cref="Zip64Mode.Never"/> as soon as the uncompressed size of the entry reaches the Zip64 threshold.</summary>
        public void CheckUncompressedSize(long size)
        {
            if (_writer._options.Zip64 == Zip64Mode.Never && size >= _writer.Zip64Threshold)
            {
                _writer.ThrowZip64Required(_entry.ItemName, _headerWritten ? _header.LocalHeaderOffset : _writer._position, "The entry is too large for the 32-bit size fields.");
            }
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (buffer.IsEmpty || _discard)
            {
                return;
            }

            if (!_headerWritten)
            {
                _writer.WriteStreamingHeader(_entry, this);
            }

            if (_writer._options.Zip64 == Zip64Mode.Never && CompressedSize + buffer.Length >= _writer.Zip64Threshold)
            {
                _writer.ThrowZip64Required(_entry.ItemName, _header.LocalHeaderOffset, "The entry is too large for the 32-bit size fields.");
            }

            _writer.WriteOutput(buffer, _entry.ItemName);
            CompressedSize += buffer.Length;
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }
    }
}
