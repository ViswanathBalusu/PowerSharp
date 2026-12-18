// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Ppt.Records;

/// <summary>
/// One record found by <see cref="RecordReader"/>: its decoded header and where its header and body lie in the source (FR-PPT-010).
/// </summary>
/// <param name="Header">The decoded header; <see cref="RecordHeader.Length"/> is the length the file states.</param>
/// <param name="Offset">The offset of the header from the start of the source.</param>
/// <param name="BodyLength">
/// The number of body bytes that lie inside the parent: the stated <see cref="RecordHeader.Length"/>, or the bytes left in the parent
/// when the stated length overruns it (FR-PPT-013).
/// </param>
internal readonly record struct RecordEntry(RecordHeader Header, long Offset, long BodyLength)
{
    /// <summary>
    /// Gets the depth of the record: 1 for a record of <see cref="RecordReader.Root"/> or of <see cref="RecordReader.Walk"/>, and one more
    /// than the depth of the container for a record of <see cref="RecordReader.Children"/> (FR-PPT-015).
    /// </summary>
    internal int Depth { get; init; }

    /// <summary>Gets the offset of the first body byte.</summary>
    internal long BodyOffset => Offset + RecordHeader.Size;

    /// <summary>Gets the offset after the last body byte inside the parent, which is where the next sibling starts.</summary>
    internal long EndOffset => BodyOffset + BodyLength;

    /// <summary>Gets a value indicating whether the stated length overran the parent and <see cref="BodyLength"/> was clamped (FR-PPT-013).</summary>
    internal bool IsClamped => BodyLength < Header.Length;
}

/// <summary>
/// Reads the records of a [MS-PPT] or [MS-ODRAW] stream over a <see cref="ReadOnlySequence{T}"/> without copying it (FR-PPT-010,
/// FR-PPT-013, FR-PPT-014).
/// </summary>
/// <remarks>
/// <para>
/// The reader walks the records of one level at a time: <see cref="Root"/> for a whole stream and <see cref="Children"/> for the body of a
/// container. A walk never leaves its range. A child whose stated length exceeds the bytes left in its parent is clamped to the parent's
/// end and reported as PS2204; fewer than 8 bytes left in the parent cannot hold a header, so they are skipped with PS2204. An atom
/// shorter than its fixed structure is skipped by <see cref="TryGetBody"/> with PS2204, and a record whose version or instance differs
/// from the one [MS-PPT] requires is still read, with PS2206 from <see cref="CheckVersionAndInstance"/> (FR-PPT-014).
/// </para>
/// <para>
/// Every offset and length is checked against the source before a slice is taken, so a damaged length never reads beyond the buffer, and
/// nothing is allocated for a record: the body is a slice of the source. A walk is a struct.
/// </para>
/// <para>
/// The limits of <see cref="PptLimits"/> bound every walk (FR-PPT-015). Each record knows its <see cref="RecordEntry.Depth"/>, and a walk that
/// reaches a record deeper than <see cref="PptLimits.MaxRecordDepth"/> stops the load with <see cref="ResourceLimitExceededException"/>, so
/// a caller that recurses into <see cref="Children"/> never recurses deeper than the limit. The reader also counts the records it has read
/// over all walks, and the one after <see cref="PptLimits.MaxRecordCount"/> stops the load the same way. The count is per reader, which is
/// per stream: a load that reads two streams may read twice the limit. The reader's only state besides the source is that counter, which
/// is updated atomically; the diagnostics reporter is thread-safe, the walks are not.
/// </para>
/// </remarks>
internal sealed class RecordReader
{
    /// <summary>The part name that locates diagnostics when the caller gives none: the <c>PowerPoint Document</c> stream of a PPT file.</summary>
    internal const string DefaultPartName = "PowerPoint Document";

    /// <summary>The number of records between two looks at the cancellation signals (FR-PPT-434).</summary>
    internal const int CancellationInterval = 1000;

    private readonly ReadOnlySequence<byte> _source;
    private readonly DiagnosticsReporter _reporter;
    private readonly string _partName;
    private readonly PptLimits _limits;
    private readonly CancellationCheckpoint _cancellation;
    private long _recordCount;

    /// <summary>Initializes a reader over a stream.</summary>
    /// <param name="source">The bytes of the stream; the reader slices it and never copies it.</param>
    /// <param name="reporter">The reporter of the load operation, for PS2204, PS2206 and PS0511.</param>
    /// <param name="partName">The stream path that locates the diagnostics; <see cref="DefaultPartName"/> when <see langword="null"/>.</param>
    /// <param name="limits">The limits of the load; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <param name="cancellation">
    /// The checkpoint of the load operation, looked at once per <see cref="CancellationInterval"/> records (FR-PPT-434); the default
    /// checkpoint watches nothing.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is invalid (see <see cref="PptLimits.Validate"/>).</exception>
    internal RecordReader(
        ReadOnlySequence<byte> source,
        DiagnosticsReporter reporter,
        string? partName = null,
        PptLimits? limits = null,
        CancellationCheckpoint cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        limits ??= PptLimits.Default;
        limits.Validate();
        _source = source;
        _reporter = reporter;
        _partName = partName ?? DefaultPartName;
        _limits = limits;
        _cancellation = cancellation;
    }

    /// <summary>Gets the number of records that the walks of this reader have read so far (FR-PPT-015).</summary>
    internal long RecordCount => Interlocked.Read(ref _recordCount);

    /// <summary>Gets the length of the source in bytes.</summary>
    internal long Length => _source.Length;

    /// <summary>Walks the top-level records of the whole source.</summary>
    /// <returns>The walk.</returns>
    internal RecordWalk Root()
    {
        return new RecordWalk(this, 0, _source.Length, 1);
    }

    /// <summary>Walks the records of a range of the source, for example the body of a stored persist object.</summary>
    /// <param name="start">The offset of the first record header.</param>
    /// <param name="end">The offset after the last byte of the range; the walk never reads at or beyond it.</param>
    /// <returns>The walk.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is not inside the source.</exception>
    internal RecordWalk Walk(long start, long end)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, end);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, _source.Length);
        return new RecordWalk(this, start, end, 1);
    }

    /// <summary>
    /// Walks the children of a container inside the container's clamped body, so a child can never reach beyond its parent (FR-PPT-010).
    /// A record that is not a container has no children and gives an empty walk.
    /// </summary>
    /// <param name="container">A record returned by a walk of this reader.</param>
    /// <returns>The walk.</returns>
    internal RecordWalk Children(in RecordEntry container)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(container.EndOffset, _source.Length);
        if (!container.Header.IsContainer)
        {
            return new RecordWalk(this, container.EndOffset, container.EndOffset, container.Depth + 1);
        }

        return new RecordWalk(this, container.BodyOffset, container.EndOffset, container.Depth + 1);
    }

    /// <summary>
    /// Reads the record header at an offset that the file stores (<c>offsetToCurrentEdit</c>, <c>offsetLastEdit</c>, a persist directory
    /// entry) without walking to it: nothing is counted against <see cref="PptLimits.MaxRecordCount"/> and nothing is reported, so a caller
    /// can check that a record of the type it expects starts there before it walks the record (FR-PPT-020, FR-PPT-023).
    /// </summary>
    /// <param name="offset">The offset of the header from the start of the source.</param>
    /// <param name="header">The decoded header, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when all 8 bytes of the header lie inside the source.</returns>
    internal bool TryPeekHeader(long offset, out RecordHeader header)
    {
        if (offset < 0 || offset > _source.Length - RecordHeader.Size)
        {
            header = default;
            return false;
        }

        Span<byte> buffer = stackalloc byte[RecordHeader.Size];
        _source.Slice(offset, RecordHeader.Size).CopyTo(buffer);
        return RecordHeader.TryRead(buffer, out header);
    }

    /// <summary>
    /// Gets the source from an offset to its end, without copying: the bytes a decryptor needs to decrypt a persist object whose length only
    /// its (encrypted) header states (FR-PPT-027).
    /// </summary>
    /// <param name="offset">The offset of the first byte, from the start of the source.</param>
    /// <returns>The slice.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative or beyond the end of the source.</exception>
    internal ReadOnlySequence<byte> Tail(long offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, _source.Length);
        return _source.Slice(offset);
    }

    /// <summary>Gets the body of a record: the slice of the source that lies inside its parent.</summary>
    /// <param name="record">A record returned by a walk of this reader.</param>
    /// <returns>The body, without copying.</returns>
    internal ReadOnlySequence<byte> Body(in RecordEntry record)
    {
        return _source.Slice(record.BodyOffset, record.BodyLength);
    }

    /// <summary>
    /// Gets the body of an atom that must hold a fixed structure, or skips the atom when it is too short (FR-PPT-013).
    /// </summary>
    /// <param name="record">A record returned by a walk of this reader.</param>
    /// <param name="minimumLength">The size of the fixed structure in bytes.</param>
    /// <param name="body">The body, or an empty sequence when the atom is skipped.</param>
    /// <returns><see langword="true"/> when the body holds at least <paramref name="minimumLength"/> bytes; otherwise PS2204 was reported and the caller skips the atom.</returns>
    internal bool TryGetBody(in RecordEntry record, int minimumLength, out ReadOnlySequence<byte> body)
    {
        if (record.BodyLength < minimumLength)
        {
            ReportShortRecord(record.Offset);
            body = default;
            return false;
        }

        body = Body(record);
        return true;
    }

    /// <summary>
    /// Compares the version and instance of a record with the values [MS-PPT] requires and reports PS2206 when they differ (FR-PPT-014).
    /// The record is accepted either way: the caller goes on reading it when its structure is readable.
    /// </summary>
    /// <param name="record">A record returned by a walk of this reader.</param>
    /// <param name="expectedVersion">The <c>recVer</c> the specification requires.</param>
    /// <param name="expectedInstance">The <c>recInstance</c> the specification requires, or <see langword="null"/> when any instance is valid.</param>
    /// <returns><see langword="true"/> when the record has the expected version and instance.</returns>
    internal bool CheckVersionAndInstance(in RecordEntry record, int expectedVersion, int? expectedInstance = null)
    {
        if (record.Header.Version == expectedVersion && (expectedInstance is not int instance || record.Header.Instance == instance))
        {
            return true;
        }

        if (_reporter.IsEnabled(DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate))
        {
            _reporter.Report(
                DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate,
                Location(record.Offset),
                default,
                OffsetKey(record.Offset));
        }

        return false;
    }

    /// <summary>Reads the next record header at <paramref name="position"/>, clamping it to <paramref name="end"/>.</summary>
    /// <param name="position">The offset of the header; below <paramref name="end"/>.</param>
    /// <param name="end">The end of the parent.</param>
    /// <param name="depth">The depth of the record.</param>
    /// <param name="record">The record, or <see langword="default"/> when fewer than 8 bytes are left.</param>
    /// <returns><see langword="true"/> when a record was read.</returns>
    /// <exception cref="ResourceLimitExceededException">The record is deeper than <see cref="PptLimits.MaxRecordDepth"/>, or it is the one after <see cref="PptLimits.MaxRecordCount"/>.</exception>
    private bool TryReadRecord(long position, long end, int depth, out RecordEntry record)
    {
        long left = end - position;
        if (left < RecordHeader.Size)
        {
            ReportShortRecord(position);
            record = default;
            return false;
        }

        // The limits come before anything is read from the record, so a hostile file stops at the first record that is too deep or too many.
        // The location is made only when a limit is exceeded, so reading a record allocates nothing.
        if (depth > _limits.MaxRecordDepth)
        {
            PptLimits.Require(_reporter, PptLimits.RecordDepthId, _limits.MaxRecordDepth, depth, Location(position));
        }

        long count = Interlocked.Increment(ref _recordCount);
        if (count > _limits.MaxRecordCount)
        {
            PptLimits.Require(_reporter, PptLimits.RecordCountId, _limits.MaxRecordCount, count, Location(position));
        }

        // FR-PPT-434: once per 1,000 records. The count is atomic, so the look happens at every 1,000th record however many walks share it.
        if (count % CancellationInterval == 0)
        {
            _cancellation.Check();
        }

        Span<byte> buffer = stackalloc byte[RecordHeader.Size];
        ReadOnlySequence<byte> headerBytes = _source.Slice(position, RecordHeader.Size);
        ReadOnlySpan<byte> bytes = headerBytes.IsSingleSegment ? headerBytes.FirstSpan : CopyHeader(headerBytes, buffer);
        _ = RecordHeader.TryRead(bytes, out RecordHeader header);

        long afterHeader = left - RecordHeader.Size;
        long bodyLength = header.Length;
        if (bodyLength > afterHeader)
        {
            bodyLength = afterHeader;
            if (_reporter.IsEnabled(DiagnosticDescriptors.RecordLengthExceedsItsParent))
            {
                _reporter.Report(
                    DiagnosticDescriptors.RecordLengthExceedsItsParent,
                    Location(position),
                    default,
                    OffsetKey(position));
            }
        }

        record = new RecordEntry(header, position, bodyLength) { Depth = depth };
        return true;
    }

    private static ReadOnlySpan<byte> CopyHeader(in ReadOnlySequence<byte> headerBytes, Span<byte> buffer)
    {
        headerBytes.CopyTo(buffer);
        return buffer;
    }

    private void ReportShortRecord(long offset)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.RecordLengthExceedsItsParent))
        {
            _reporter.Report(
                DiagnosticDescriptors.RecordLengthExceedsItsParent,
                Location(offset),
                default,
                OffsetKey(offset));
        }
    }

    private DiagnosticLocation Location(long offset)
    {
        return new DiagnosticLocation(PartName: _partName, ByteOffset: offset);
    }

    // Two records at different offsets are different problems: without the offset the reporter would merge them by message text (FR-DIA-042).
    private static string OffsetKey(long offset)
    {
        return offset.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The records of one level, in file order, inside the range the walk was created for. Use it in <see langword="foreach"/>; it is a
    /// struct, so copy it only to start again from where it is.
    /// </summary>
    internal struct RecordWalk
    {
        private readonly RecordReader _owner;
        private readonly long _end;
        private readonly int _depth;
        private long _position;
        private RecordEntry _current;

        internal RecordWalk(RecordReader owner, long start, long end, int depth)
        {
            _owner = owner;
            _position = start;
            _end = end;
            _depth = depth;
            _current = default;
        }

        /// <summary>Gets the record the last <see cref="MoveNext"/> found.</summary>
        public readonly RecordEntry Current => _current;

        /// <summary>Returns the walk itself, so <see langword="foreach"/> can use it.</summary>
        /// <returns>This walk.</returns>
        public readonly RecordWalk GetEnumerator()
        {
            return this;
        }

        /// <summary>Moves to the next record of the level.</summary>
        /// <returns><see langword="false"/> at the end of the range, or after trailing bytes too short for a header.</returns>
        /// <exception cref="ResourceLimitExceededException">The record is deeper than <see cref="PptLimits.MaxRecordDepth"/>, or it is the one after <see cref="PptLimits.MaxRecordCount"/> (FR-PPT-015).</exception>
        public bool MoveNext()
        {
            if (_position >= _end)
            {
                return false;
            }

            if (!_owner.TryReadRecord(_position, _end, _depth, out _current))
            {
                _position = _end;
                return false;
            }

            _position = _current.EndOffset;
            return true;
        }
    }
}
