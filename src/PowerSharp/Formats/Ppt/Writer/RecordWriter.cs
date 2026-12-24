// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes the records of a [MS-PPT] or [MS-ODRAW] stream: an 8-byte <see cref="RecordHeader"/> followed by the body, where the body of a
/// container is a sequence of child records (FR-PPT-313, FR-PPT-010).
/// </summary>
/// <remarks>
/// <para>
/// A record's <c>recLen</c> is known only after its body is written, so the writer back-patches it: <see cref="BeginContainer"/> and
/// <see cref="BeginAtom"/> write the header with a length of zero and remember where it is, and <see cref="EndContainer"/> and
/// <see cref="EndAtom"/> seek back and write the exact length. The destination therefore has to be a seekable blob, which is the temporary
/// blob that the save pipeline serializes the persist objects into (spec 22 section 6.8, step 4); it is not the final output. A record
/// whose body is known up front is written in one step by <see cref="WriteAtom"/>, without a seek. Every length is exact: nothing is
/// estimated, padded or rounded.
/// </para>
/// <para>
/// A persist object is a top-level record of the stream. One that would be larger than <see cref="int.MaxValue"/> bytes (header and body)
/// stops the save with <see cref="ResourceLimitExceededException"/> at the first write that would pass the bound, which reports PS0511
/// naming <see cref="PersistObjectBytesId"/>. The write that fails is not forwarded, so the destination never holds more than the bound
/// and the final output has not started, because it is assembled only after every persist object was serialized. The writer also keeps the
/// files it writes readable by <see cref="RecordReader"/>: a record deeper than <see cref="PptLimits.MaxRecordDepth"/>, or the one after
/// <see cref="PptLimits.MaxRecordCount"/>, stops the save the same way.
/// </para>
/// <para>
/// Offsets are relative to the position of the destination when the writer was created, so a writer over a fresh blob gives the offsets
/// that the persist directory and the user edit store. The writer is not thread-safe, and nothing else may write to the destination while
/// the writer is in use. The output depends only on the calls made, so the same calls write the same bytes.
/// </para>
/// </remarks>
internal sealed class RecordWriter
{
    /// <summary>The part name that locates diagnostics when the caller gives none: the <c>PowerPoint Document</c> stream of a PPT file.</summary>
    internal const string DefaultPartName = "PowerPoint Document";

    /// <summary>The largest persist object: header and body together may not pass <see cref="int.MaxValue"/> bytes (FR-PPT-313).</summary>
    internal const long MaxPersistObjectBytes = int.MaxValue;

    private const int LengthFieldOffset = 4;

    private readonly Stream _destination;
    private readonly DiagnosticsReporter _reporter;
    private readonly string _partName;
    private readonly PptLimits _limits;
    private readonly long _origin;
    private readonly List<OpenRecord> _open = [];
    private long _position;
    private long _recordCount;

    /// <summary>Gets what receives the diagnostics.</summary>
    internal DiagnosticsReporter Reporter => _reporter;

    /// <summary>Initializes a writer over a seekable blob.</summary>
    /// <param name="destination">The seekable, writable blob; the writer starts at its current position and uses it exclusively.</param>
    /// <param name="reporter">The reporter of the save operation, for PS0511.</param>
    /// <param name="partName">The stream path that locates the diagnostics; <see cref="DefaultPartName"/> when <see langword="null"/>.</param>
    /// <param name="limits">The limits of the operation; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is not seekable and writable, or <paramref name="limits"/> is invalid (see <see cref="PptLimits.Validate"/>).</exception>
    internal RecordWriter(Stream destination, DiagnosticsReporter reporter, string? partName = null, PptLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(reporter);
        if (!destination.CanSeek || !destination.CanWrite)
        {
            throw new ArgumentException("The destination must be a seekable, writable blob so that the lengths can be back-patched.", nameof(destination));
        }

        limits ??= PptLimits.Default;
        limits.Validate();
        _destination = destination;
        _reporter = reporter;
        _partName = partName ?? DefaultPartName;
        _limits = limits;
        _origin = destination.Position;
    }

    /// <summary>Gets the identifier of the limit that a persist object of more than <see cref="MaxPersistObjectBytes"/> bytes exceeds.</summary>
    internal static LimitId PersistObjectBytesId { get; } = new("MaxPersistObjectBytes");

    /// <summary>
    /// Gets the number of bytes written so far: the offset where the next record starts, which is what the persist directory stores for a
    /// persist object that starts there.
    /// </summary>
    internal long Position => _position;

    /// <summary>Gets the number of records started so far, containers and atoms.</summary>
    internal long RecordCount => _recordCount;

    /// <summary>Gets the number of records that have been started and not ended, which is the depth of the next child.</summary>
    internal int OpenRecordCount => _open.Count;

    /// <summary>Starts a container: <c>recVer</c> is 0xF and the body is the child records written until <see cref="EndContainer"/>.</summary>
    /// <param name="type"><c>recType</c>.</param>
    /// <param name="instance"><c>recInstance</c>, 0 to 4095.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="instance"/> is above 4095.</exception>
    /// <exception cref="InvalidOperationException">An atom is open: only a container has children.</exception>
    /// <exception cref="ResourceLimitExceededException">The record is too deep or too many, or the persist object grows beyond <see cref="MaxPersistObjectBytes"/>.</exception>
    internal void BeginContainer(ushort type, ushort instance = 0)
    {
        Begin(type, RecordHeader.ContainerVersion, instance, isContainer: true);
    }

    /// <summary>Ends the innermost container and writes its exact length into its header.</summary>
    /// <exception cref="InvalidOperationException">The innermost open record is not a container, or none is open.</exception>
    internal void EndContainer()
    {
        End(isContainer: true);
    }

    /// <summary>Opens a record without the version of a container whose body is records, such as <c>BinaryTagDataBlob</c>; <see cref="EndContainer"/> closes it.</summary>
    /// <param name="type">The record type.</param>
    internal void BeginBlob(ushort type)
    {
        Begin(type, version: 0, instance: 0, isContainer: true);
    }

    /// <summary>Starts an atom whose body is written in pieces until <see cref="EndAtom"/>.</summary>
    /// <param name="type"><c>recType</c>.</param>
    /// <param name="version"><c>recVer</c>, 0 to 14: 0xF would make the record a container.</param>
    /// <param name="instance"><c>recInstance</c>, 0 to 4095.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is above 14, or <paramref name="instance"/> is above 4095.</exception>
    /// <exception cref="InvalidOperationException">An atom is open.</exception>
    /// <exception cref="ResourceLimitExceededException">The record is too deep or too many, or the persist object grows beyond <see cref="MaxPersistObjectBytes"/>.</exception>
    internal void BeginAtom(ushort type, byte version = 0, ushort instance = 0)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(version, (byte)(RecordHeader.ContainerVersion - 1));
        Begin(type, version, instance, isContainer: false);
    }

    /// <summary>Ends the open atom and writes its exact length into its header.</summary>
    /// <exception cref="InvalidOperationException">The innermost open record is not an atom, or none is open.</exception>
    internal void EndAtom()
    {
        End(isContainer: false);
    }

    /// <summary>Writes an atom whose body is known: the header with the length of <paramref name="body"/>, then the body.</summary>
    /// <param name="type"><c>recType</c>.</param>
    /// <param name="body">The body bytes; may be empty.</param>
    /// <param name="version"><c>recVer</c>, 0 to 14.</param>
    /// <param name="instance"><c>recInstance</c>, 0 to 4095.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is above 14, or <paramref name="instance"/> is above 4095.</exception>
    /// <exception cref="InvalidOperationException">An atom is open.</exception>
    /// <exception cref="ResourceLimitExceededException">The record is too deep or too many, or the persist object would be larger than <see cref="MaxPersistObjectBytes"/>.</exception>
    internal void WriteAtom(ushort type, ReadOnlySpan<byte> body, byte version = 0, ushort instance = 0)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(version, (byte)(RecordHeader.ContainerVersion - 1));
        _ = BeginRecord(type, version, instance, (uint)body.Length, body.Length);
        _destination.Write(body);
        _position += body.Length;
    }

    /// <summary>
    /// Writes a whole record, header included, as it is: a record that the reader preserved (FR-PPT-339), or a persist object that was built apart. It counts as one record.
    /// </summary>
    /// <param name="record">The bytes of the record.</param>
    /// <exception cref="ArgumentException">The bytes are not exactly one record.</exception>
    /// <exception cref="InvalidOperationException">An atom is open.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded.</exception>
    internal void WriteRecord(ReadOnlySpan<byte> record)
    {
        if (record.Length < RecordHeader.Size || BinaryPrimitives.ReadUInt32LittleEndian(record[LengthFieldOffset..]) != (uint)(record.Length - RecordHeader.Size))
        {
            throw new ArgumentException("The bytes are not one whole record.", nameof(record));
        }

        ushort versionAndInstance = BinaryPrimitives.ReadUInt16LittleEndian(record);
        ReadOnlySpan<byte> body = record[RecordHeader.Size..];
        _ = BeginRecord(
            BinaryPrimitives.ReadUInt16LittleEndian(record[sizeof(ushort)..]),
            (byte)(versionAndInstance & RecordHeader.ContainerVersion),
            (ushort)(versionAndInstance >> 4),
            (uint)body.Length,
            body.Length);
        _destination.Write(body);
        _position += body.Length;
    }

    /// <summary>Appends bytes to the body of the open atom.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <exception cref="InvalidOperationException">No atom is open: the body of a container is made of records.</exception>
    /// <exception cref="ResourceLimitExceededException">The persist object would be larger than <see cref="MaxPersistObjectBytes"/>.</exception>
    internal void Write(ReadOnlySpan<byte> bytes)
    {
        RequireOpenAtom();
        CheckGrowth(bytes.Length);
        _destination.Write(bytes);
        _position += bytes.Length;
    }

    /// <summary>Appends one byte to the body of the open atom.</summary>
    /// <param name="value">The value.</param>
    /// <exception cref="InvalidOperationException">No atom is open.</exception>
    /// <exception cref="ResourceLimitExceededException">The persist object would be larger than <see cref="MaxPersistObjectBytes"/>.</exception>
    internal void WriteByte(byte value)
    {
        Span<byte> bytes = [value];
        Write(bytes);
    }

    /// <summary>Appends a little-endian <see cref="ushort"/> to the body of the open atom.</summary>
    /// <param name="value">The value.</param>
    /// <exception cref="InvalidOperationException">No atom is open.</exception>
    /// <exception cref="ResourceLimitExceededException">The persist object would be larger than <see cref="MaxPersistObjectBytes"/>.</exception>
    internal void WriteUInt16(ushort value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        Write(bytes);
    }

    /// <summary>Appends a little-endian <see cref="short"/> to the body of the open atom.</summary>
    /// <param name="value">The value.</param>
    /// <exception cref="InvalidOperationException">No atom is open.</exception>
    /// <exception cref="ResourceLimitExceededException">The persist object would be larger than <see cref="MaxPersistObjectBytes"/>.</exception>
    internal void WriteInt16(short value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(short)];
        BinaryPrimitives.WriteInt16LittleEndian(bytes, value);
        Write(bytes);
    }

    /// <summary>Appends a little-endian <see cref="uint"/> to the body of the open atom.</summary>
    /// <param name="value">The value.</param>
    /// <exception cref="InvalidOperationException">No atom is open.</exception>
    /// <exception cref="ResourceLimitExceededException">The persist object would be larger than <see cref="MaxPersistObjectBytes"/>.</exception>
    internal void WriteUInt32(uint value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        Write(bytes);
    }

    /// <summary>Appends a little-endian <see cref="int"/> to the body of the open atom.</summary>
    /// <param name="value">The value.</param>
    /// <exception cref="InvalidOperationException">No atom is open.</exception>
    /// <exception cref="ResourceLimitExceededException">The persist object would be larger than <see cref="MaxPersistObjectBytes"/>.</exception>
    internal void WriteInt32(int value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        Write(bytes);
    }

    private void Begin(ushort type, byte version, ushort instance, bool isContainer)
    {
        long headerOffset = BeginRecord(type, version, instance, 0, 0);
        _open.Add(new OpenRecord(headerOffset, isContainer));
    }

    // Writes a header and returns its offset. A record is allowed where a container is open or at the top level, never inside an atom.
    // The persist object is checked with the whole body that comes with the header, so a record that cannot fit never reaches the blob.
    private long BeginRecord(ushort type, byte version, ushort instance, uint length, int bodyLength)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(instance, RecordHeader.MaxInstance);
        if (_open.Count > 0 && !_open[^1].IsContainer)
        {
            throw new InvalidOperationException("An atom is open; only a container can hold records.");
        }

        long headerOffset = _position;
        int depth = _open.Count + 1;
        if (depth > _limits.MaxRecordDepth)
        {
            PptLimits.Require(_reporter, PptLimits.RecordDepthId, _limits.MaxRecordDepth, depth, Location(headerOffset));
        }

        long count = _recordCount + 1;
        if (count > _limits.MaxRecordCount)
        {
            PptLimits.Require(_reporter, PptLimits.RecordCountId, _limits.MaxRecordCount, count, Location(headerOffset));
        }

        CheckGrowth(RecordHeader.Size + (long)bodyLength);

        Span<byte> header = stackalloc byte[RecordHeader.Size];
        BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)((instance << 4) | version));
        BinaryPrimitives.WriteUInt16LittleEndian(header[2..], type);
        BinaryPrimitives.WriteUInt32LittleEndian(header[LengthFieldOffset..], length);
        _destination.Write(header);
        _position += RecordHeader.Size;
        _recordCount = count;
        return headerOffset;
    }

    private void End(bool isContainer)
    {
        if (_open.Count == 0 || _open[^1].IsContainer != isContainer)
        {
            throw new InvalidOperationException(isContainer ? "No container is open." : "No atom is open.");
        }

        OpenRecord record = _open[^1];
        _open.RemoveAt(_open.Count - 1);
        long bodyLength = _position - (record.HeaderOffset + RecordHeader.Size);

        // CheckGrowth keeps a persist object, and so every record inside it, within int.MaxValue, so the length always fits recLen.
        if (bodyLength == 0)
        {
            return;
        }

        Span<byte> length = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(length, (uint)bodyLength);
        _destination.Seek(_origin + record.HeaderOffset + LengthFieldOffset, SeekOrigin.Begin);
        _destination.Write(length);
        _destination.Seek(_origin + _position, SeekOrigin.Begin);
    }

    private void RequireOpenAtom()
    {
        if (_open.Count == 0 || _open[^1].IsContainer)
        {
            throw new InvalidOperationException("No atom is open; the body of a container is made of records.");
        }
    }

    // The persist object is the outermost open record, or the record about to be written at the top level.
    private void CheckGrowth(long additional)
    {
        long objectStart = _open.Count > 0 ? _open[0].HeaderOffset : _position;
        long size = _position - objectStart + additional;
        if (size > MaxPersistObjectBytes)
        {
            PptLimits.Require(_reporter, PersistObjectBytesId, MaxPersistObjectBytes, size, Location(objectStart));
        }
    }

    private DiagnosticLocation Location(long offset)
    {
        return new DiagnosticLocation(PartName: _partName, ByteOffset: offset);
    }

    private readonly record struct OpenRecord(long HeaderOffset, bool IsContainer);
}
