// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// Writes ZIP archives whose bytes depend only on the entries, their content and the options (FR-PKG-050 to FR-PKG-055, FR-PKG-057 to
/// FR-PKG-059, FR-PKG-062, FR-PKG-063, FR-PKG-065, FR-PKG-066, SR-PKG-012, SR-PKG-013; spec 06 section 6.3; PKWARE APPNOTE 6.3.10).
/// </summary>
/// <remarks>
/// <para>
/// Entries are written in the order they are created (FR-PKG-051). <see cref="CreateEntry"/> returns a write-only stream; disposing it ends the
/// entry. In <see cref="ZipWriteMode.Buffered"/> mode the content is compressed into temporary storage (<see cref="ZipWriteOptions.TemporaryStorage"/>)
/// while its CRC-32 and sizes are counted, and only then are the local header, with the final values, and the data written, so the archive has
/// no data descriptors and the output is never sought; it need not be seekable. In <see cref="ZipWriteMode.Streaming"/> mode each entry's local
/// header is written as soon as the entry's method is known and its data follows as it is produced, with general-purpose bit 3 and a signed data
/// descriptor after the data (FR-PKG-060), so nothing is buffered and the output is never sought either; see
/// <c>DeterministicZipWriter.Streaming.cs</c>. <see cref="Finish"/> writes the central directory and the end records. One entry is open at a
/// time.
/// </para>
/// <para>
/// Entries whose content is already compressed are stored under <see cref="IncompressibleContentPolicy.Store"/> (FR-PKG-056): by the content type
/// given to <see cref="CreateEntry"/> or by the signature in the first bytes of the content (<c>IncompressibleContent.cs</c>). The first entry
/// named <c>mimetype</c> that is created with <see cref="EntryCompression.Store"/> is the ODF mimetype entry (FR-PKG-064): it is written as a
/// stored entry with the sizes and the CRC in its local header, no extra field (not even a Zip64 field, whatever <see cref="Zip64Mode"/> says
/// for the other entries, unless its size needs one) and no data descriptor, in both modes.
/// </para>
/// <para>
/// Every header carries fixed values (FR-PKG-052 to FR-PKG-054): the MS-DOS date and time of <see cref="ZipWriteOptions.EntryTimestamp"/>,
/// attributes 0, disk 0, no comments, no extra field but the Zip64 one, "version made by" 2.0 (4.5 with Zip64 fields) for host MS-DOS,
/// "version needed" 1.0 stored, 2.0 Deflate or 4.5 with Zip64 fields, and general-purpose flags 0 except bit 11 for a name with non-ASCII
/// characters. Names are UTF-8. Level 0 and empty entries are stored (FR-PKG-055, FR-PKG-057); levels 1 to 9 deflate with
/// <see cref="ZLibCompressionOptions"/> of that level and the default strategy. The encoder is fed in fixed 64 KiB blocks, whatever the sizes of
/// the caller's writes, so that the compressed bytes depend on the content alone.
/// </para>
/// <para>
/// Zip64 follows <see cref="ZipWriteOptions.Zip64"/> (FR-PKG-058): with <see cref="Zip64Mode.IfNecessary"/> an entry whose sizes reach
/// 0xFFFFFFFF gets both sizes in a Zip64 field (local and central), an entry whose offset reaches it gets the offset in the central Zip64
/// field, and the Zip64 end records are written for more than 65,535 entries or a directory whose size or offset reaches 0xFFFFFFFF;
/// <see cref="Zip64Mode.Always"/> does all of that for every entry and every archive; <see cref="Zip64Mode.Never"/> fails with a
/// <see cref="PowerSharpException"/> carrying PS0620 as soon as one of those conditions arises, after the diagnostic was reported. Offsets are
/// counted from the first byte that this writer writes.
/// </para>
/// <para>
/// The writer checks cancellation and the time budget of the operation per entry and per 64 KiB of data, and reports the bytes written as
/// progress (FR-PKG-065): into the <see cref="ProgressScope"/> it was given, or else into a <see cref="ProgressPhase.Writing"/> phase of the
/// whole operation that it begins itself. An item name that equals one already written, ignoring the case of ASCII letters, is rejected with
/// <see cref="ArgumentException"/> (FR-PKG-062).
/// </para>
/// <para>
/// After any failure the writer is faulted: further calls throw <see cref="InvalidOperationException"/>, and what was written to the output is
/// not a valid archive. Disposing the writer releases its temporary storage and its buffers; it neither finishes the archive nor closes the
/// output, which stays the caller's. The writer is not thread-safe.
/// </para>
/// </remarks>
public sealed partial class DeterministicZipWriter : IDisposable, IAsyncDisposable
{
    /// <summary>The value at and above which a size or an offset needs Zip64 (APPNOTE 4.4.1.4): 0xFFFFFFFF.</summary>
    internal const long DefaultZip64Threshold = ZipSignatures.Marker32;

    /// <summary>The largest entry count that the end record holds without the Zip64 end records.</summary>
    internal const long MaxEntriesWithoutZip64 = ushort.MaxValue;

    /// <summary>The name of the first entry of an ODF package (ODF 1.3 Part 2 section 3.3; FR-PKG-064).</summary>
    private const string OdfMimetypeName = "mimetype";

    private const int StepLength = ZipEntrySpool.ChunkLength;

    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly Stream _output;
    private readonly ZipWriteOptions _options;
    private readonly OperationScope _scope;
    private readonly ProgressScope _progress;
    private readonly bool _ownsProgress;
    private readonly ushort _dosTime;
    private readonly ushort _dosDate;
    private readonly HashSet<string> _names = new(AsciiCaseInsensitiveComparer.Instance);
    private readonly List<ZipWrittenEntry> _entries = [];
    private readonly ZipEntrySpool _spool;
    private readonly RentedBuffer<byte> _headerBuffer;
    private CancellationCheckpoint _checkpoint;
    private EntryStream? _openEntry;
    private long _position;
    private long _nextStep = StepLength;
    private State _state;

    /// <summary>Initializes a writer that reports its progress into a <see cref="ProgressPhase.Writing"/> phase of the whole operation.</summary>
    /// <param name="output">The writable stream that receives the archive, from its current position. It is not closed.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation: diagnostics, limits, cancellation, buffers, temporary files and progress.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> is not writable or <paramref name="options"/> is invalid.</exception>
    public DeterministicZipWriter(Stream output, ZipWriteOptions options, OperationScope scope)
        : this(output, options, scope, null)
    {
    }

    /// <summary>Initializes a writer that reports its progress into a given phase.</summary>
    /// <param name="output">The writable stream that receives the archive, from its current position. It is not closed.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation: diagnostics, limits, cancellation, buffers, temporary files and progress.</param>
    /// <param name="progress">
    /// The phase that counts the bytes written, for a writer that is part of a larger operation, or <see langword="null"/> to begin a
    /// <see cref="ProgressPhase.Writing"/> phase of the whole operation (weight 1). The writer sets its completed count to the bytes written.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/>, <paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> is not writable or <paramref name="options"/> is invalid.</exception>
    public DeterministicZipWriter(Stream output, ZipWriteOptions options, OperationScope scope, ProgressScope? progress)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The output stream must be writable.", nameof(output));
        }

        options.Validate();
        _output = output;
        _options = options;
        _scope = scope;
        (_dosTime, _dosDate) = ZipRecordWriter.ToDosDateTime(options.EntryTimestamp);
        _checkpoint = scope.CreateCheckpoint(1);
        _ownsProgress = progress is null;
        _progress = progress ?? scope.Progress.BeginPhase(ProgressPhase.Writing, 1, null, ProgressUnit.Bytes);
        _headerBuffer = scope.Buffers.Rent<byte>(ZipRecordWriter.MaxCentralHeaderLength);
        _spool = new ZipEntrySpool(scope, options.TemporaryStorage);
    }

    private enum State
    {
        Open,
        Finished,
        Faulted,
        Disposed,
    }

    /// <summary>Gets the options of the writer.</summary>
    public ZipWriteOptions Options => _options;

    /// <summary>Gets the number of entries written so far; an open entry counts once it is closed.</summary>
    public int EntryCount => _entries.Count;

    /// <summary>Gets the number of bytes written to the output so far.</summary>
    public long BytesWritten => _position;

    /// <summary>Gets a value indicating whether <see cref="Finish"/> completed the archive.</summary>
    public bool IsFinished => _state == State.Finished;

    /// <summary>
    /// Gets or sets the value at and above which a size or an offset needs Zip64: 0xFFFFFFFF, lowered by tests so that the Zip64 decisions can be
    /// exercised without gigabytes of data. A value below the threshold is still written in its 32-bit field.
    /// </summary>
    internal long Zip64Threshold { get; set; } = DefaultZip64Threshold;

    /// <summary>
    /// Begins an entry and returns the stream that takes its uncompressed content. Disposing the stream ends the entry: in buffered mode its
    /// local header and data are written then. Until then no other entry can be created and the archive cannot be finished.
    /// </summary>
    /// <param name="itemName">
    /// The ZIP item name, written as UTF-8 exactly as given (for an OPC part, the part name without its leading slash). It must not be empty,
    /// must be well-formed UTF-16, must take at most 65,535 bytes as UTF-8, and must differ from every name already written other than in
    /// the case of ASCII letters (FR-PKG-062).
    /// </param>
    /// <param name="compression">How the entry is compressed; <see cref="EntryCompression.Default"/> follows the options.</param>
    /// <param name="contentTypeHint">
    /// The content type of the entry, or <see langword="null"/> when it is not known. With <see cref="EntryCompression.Default"/> and
    /// <see cref="IncompressibleContentPolicy.Store"/> an entry whose type is one of an already-compressed format (JPEG, PNG, GIF, WebP, MP3, the
    /// MP4 family, WMA, WMV, ZIP-based packages, WOFF, WOFF2) is stored; without a decisive type the signature in the first bytes of the content
    /// decides (FR-PKG-056).
    /// </param>
    /// <returns>A write-only stream; dispose it to end the entry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="itemName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name is empty, not well-formed, too long or a duplicate, or <paramref name="compression"/> is undefined.</exception>
    /// <exception cref="InvalidOperationException">An entry is open, or the archive is finished or faulted.</exception>
    /// <exception cref="ObjectDisposedException">The writer was disposed.</exception>
    /// <exception cref="PowerSharpException">The entry would be the 65,536th and <see cref="ZipWriteOptions.Zip64"/> is <see cref="Zip64Mode.Never"/> (PS0620).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public Stream CreateEntry(string itemName, EntryCompression compression = EntryCompression.Default, string? contentTypeHint = null)
    {
        ArgumentNullException.ThrowIfNull(itemName);
        ThrowIfNotOpen();
        if (_openEntry is not null)
        {
            throw new InvalidOperationException("An entry is still open; dispose its stream before creating the next one.");
        }

        if (!Enum.IsDefined(compression))
        {
            throw new ArgumentException("The value is not a member of EntryCompression.", nameof(compression));
        }

        byte[] nameBytes = EncodeName(itemName);
        if (_names.Contains(itemName))
        {
            throw new ArgumentException("An entry with an equivalent name (ignoring the case of ASCII letters) was already written.", nameof(itemName));
        }

        try
        {
            _checkpoint.Check();
            if (_options.Zip64 == Zip64Mode.Never && _entries.Count >= MaxEntriesWithoutZip64)
            {
                ThrowZip64Required(itemName, _position, "The archive would have more than 65,535 entries, which needs the Zip64 end records.");
            }

            _spool.Reset(itemName);
        }
        catch
        {
            Fault();
            throw;
        }

        _ = _names.Add(itemName);
        int level = compression switch
        {
            EntryCompression.Store => 0,
            EntryCompression.Compress => _options.CompressionLevel == 0 ? ZipWriteOptions.DefaultCompressionLevel : _options.CompressionLevel,
            _ => _options.CompressionLevel,
        };
        StoreDecision decision = level == 0
            ? StoreDecision.Store
            : IncompressibleContent.Decide(compression, _options.IncompressibleContent, contentTypeHint);
        if (decision == StoreDecision.Store)
        {
            level = 0;
        }

        bool odfMimetype = compression == EntryCompression.Store && _entries.Count == 0 && string.Equals(itemName, OdfMimetypeName, StringComparison.Ordinal);
        bool streaming = _options.Mode == ZipWriteMode.Streaming && !odfMimetype;
        _openEntry = new EntryStream(this, itemName, nameBytes, level, decision == StoreDecision.Sniff, streaming, odfMimetype);
        return _openEntry;
    }

    /// <summary>
    /// Writes the central directory, the Zip64 end records when <see cref="ZipWriteOptions.Zip64"/> calls for them, and the end of central
    /// directory record (FR-PKG-058, FR-PKG-066), and flushes the output. Calling it again does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">An entry is still open, or the writer is faulted.</exception>
    /// <exception cref="ObjectDisposedException">The writer was disposed.</exception>
    /// <exception cref="PowerSharpException">The directory needs Zip64 and <see cref="ZipWriteOptions.Zip64"/> is <see cref="Zip64Mode.Never"/> (PS0620).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public void Finish()
    {
        if (_state == State.Finished)
        {
            return;
        }

        ThrowIfNotOpen();
        if (_openEntry is not null)
        {
            throw new InvalidOperationException("An entry is still open; dispose its stream before finishing the archive.");
        }

        try
        {
            WriteDirectoryAndEndRecords();
        }
        catch
        {
            Fault();
            throw;
        }

        _state = State.Finished;
        if (_ownsProgress)
        {
            _progress.Complete();
        }
    }

    /// <summary>
    /// Releases the temporary storage and the buffers. It neither finishes the archive nor closes the output; an archive that was not finished
    /// is incomplete. Calling it again does nothing.
    /// </summary>
    public void Dispose()
    {
        if (_state == State.Disposed)
        {
            return;
        }

        _state = State.Disposed;
        _openEntry?.Abandon();
        _openEntry = null;
        _spool.Dispose();
        _headerBuffer.Dispose();
        if (_ownsProgress)
        {
            _progress.Dispose();
        }
    }

    /// <summary>Releases the temporary storage and the buffers, as <see cref="Dispose"/> does.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    private static byte[] EncodeName(string itemName)
    {
        if (itemName.Length == 0)
        {
            throw new ArgumentException("The item name must not be empty.", nameof(itemName));
        }

        byte[] bytes;
        try
        {
            bytes = s_strictUtf8.GetBytes(itemName);
        }
        catch (EncoderFallbackException exception)
        {
            throw new ArgumentException("The item name is not well-formed UTF-16 (it has a lone surrogate).", nameof(itemName), exception);
        }

        if (bytes.Length > ushort.MaxValue)
        {
            throw new ArgumentException("The item name takes more than 65,535 bytes as UTF-8.", nameof(itemName));
        }

        return bytes;
    }

    /// <summary>Marks the writer faulted after a failure of a step that writes, so that nothing more is added to an incomplete archive.</summary>
    private void Fault()
    {
        if (_state == State.Open)
        {
            _state = State.Faulted;
        }
    }

    private void ThrowIfNotOpen()
    {
        ObjectDisposedException.ThrowIf(_state == State.Disposed, this);
        if (_state == State.Finished)
        {
            throw new InvalidOperationException("The archive is finished.");
        }

        if (_state == State.Faulted)
        {
            throw new InvalidOperationException("An earlier failure left the archive incomplete.");
        }
    }

    /// <summary>Writes the data of a closed entry: decides Zip64, then writes the local header and the spooled data (spec 06 section 6.3 step 2).</summary>
    private void CommitEntry(EntryStream entry, ushort method, uint crc, long uncompressedSize)
    {
        try
        {
            _checkpoint.Check();
            long compressedSize = _spool.Length;
            long offset = _position;
            bool sizesNeed = uncompressedSize >= Zip64Threshold || compressedSize >= Zip64Threshold;
            bool offsetNeeds = offset >= Zip64Threshold;
            if (_options.Zip64 == Zip64Mode.Never && (sizesNeed || offsetNeeds))
            {
                ThrowZip64Required(
                    entry.ItemName,
                    offset,
                    sizesNeed ? "The entry is too large for the 32-bit size fields." : "The entry starts too far into the archive for the 32-bit offset field.");
            }

            // The ODF mimetype entry has no extra field (FR-PKG-064), so Zip64Mode.Always does not apply to it.
            bool always = _options.Zip64 == Zip64Mode.Always && !entry.IsOdfMimetype;
            ushort flags = Ascii.IsValid(entry.ItemName) ? (ushort)0 : ZipRecordWriter.Utf8NameFlag;
            var written = new ZipWrittenEntry(
                entry.NameBytes,
                flags,
                method,
                crc,
                compressedSize,
                uncompressedSize,
                offset,
                SizesInZip64: always || sizesNeed,
                OffsetInZip64: always || offsetNeeds);

            int headerLength = ZipRecordWriter.WriteLocalHeader(_headerBuffer.Span, written, _dosTime, _dosDate);
            WriteOutput(_headerBuffer.Span[..headerLength], entry.ItemName);
            if (compressedSize > 0)
            {
                _spool.CopyTo(step => WriteOutput(step, entry.ItemName));
            }

            _entries.Add(written);
            _progress.SetCompleted(_position, entry.ItemName);
        }
        catch
        {
            Fault();
            throw;
        }
    }

    /// <summary>The central directory and the end records (spec 06 section 6.3, last paragraph).</summary>
    private void WriteDirectoryAndEndRecords()
    {
        long directoryOffset = _position;
        foreach (ZipWrittenEntry entry in _entries)
        {
            _checkpoint.Tick();
            int length = ZipRecordWriter.WriteCentralHeader(_headerBuffer.Span, entry, _dosTime, _dosDate);
            WriteOutput(_headerBuffer.Span[..length], null);
        }

        long directorySize = _position - directoryOffset;
        long count = _entries.Count;
        bool countNeeds = count > MaxEntriesWithoutZip64;
        bool sizeNeeds = directorySize >= Zip64Threshold;
        bool offsetNeeds = directoryOffset >= Zip64Threshold;
        if (_options.Zip64 == Zip64Mode.Never && (sizeNeeds || offsetNeeds))
        {
            ThrowZip64Required(
                null,
                directoryOffset,
                sizeNeeds ? "The central directory is too large for the 32-bit size field." : "The central directory starts too far into the archive for the 32-bit offset field.");
        }

        Span<byte> buffer = _headerBuffer.Span;
        if (_options.Zip64 == Zip64Mode.Always || countNeeds || sizeNeeds || offsetNeeds)
        {
            int length = ZipRecordWriter.WriteZip64EndRecords(buffer, _position, count, directorySize, directoryOffset);
            WriteOutput(buffer[..length], null);
        }

        int endLength = ZipRecordWriter.WriteEndRecord(
            buffer,
            countNeeds ? ZipSignatures.Marker16 : (ushort)count,
            sizeNeeds ? ZipSignatures.Marker32 : (uint)directorySize,
            offsetNeeds ? ZipSignatures.Marker32 : (uint)directoryOffset);
        WriteOutput(buffer[..endLength], null);
        _output.Flush();
        _progress.SetCompleted(_position);
    }

    /// <summary>Writes bytes to the output, counting the position, with a checkpoint and a progress report per 64 KiB (FR-PKG-065).</summary>
    private void WriteOutput(ReadOnlySpan<byte> bytes, string? itemName)
    {
        _output.Write(bytes);
        _position += bytes.Length;
        if (_position >= _nextStep)
        {
            _nextStep = (_position / StepLength * StepLength) + StepLength;
            _checkpoint.Check();
            _progress.SetCompleted(_position, itemName);
        }
    }

    [DoesNotReturn]
    private void ThrowZip64Required(string? itemName, long offset, string reason)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.Zip64Required;
        var location = new DiagnosticLocation(PartName: itemName is null ? null : MessageText.Sanitize(itemName), ByteOffset: offset);
        _scope.Diagnostics.ReportAndThrow(
            descriptor,
            new PowerSharpException(descriptor.Code, "Zip64 is needed but Zip64Mode.Never was requested: " + reason, location),
            location);
    }

    /// <summary>Compares item names for FR-PKG-062: equal when they differ at most in the case of ASCII letters.</summary>
    private sealed class AsciiCaseInsensitiveComparer : IEqualityComparer<string>
    {
        public static readonly AsciiCaseInsensitiveComparer Instance = new();

        public bool Equals(string? x, string? y)
        {
            if (x is null || y is null)
            {
                return ReferenceEquals(x, y);
            }

            if (x.Length != y.Length)
            {
                return false;
            }

            for (int i = 0; i < x.Length; i++)
            {
                if (Fold(x[i]) != Fold(y[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public int GetHashCode(string obj)
        {
            var hash = default(HashCode);
            foreach (char c in obj)
            {
                hash.Add(Fold(c));
            }

            return hash.ToHashCode();
        }

        private static char Fold(char c)
        {
            return c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c;
        }
    }

    /// <summary>
    /// The stream of an open entry: it counts the CRC-32 and the size of the uncompressed content and passes the content, in blocks of 64 KiB,
    /// to the Deflate encoder or, for a stored entry, to the spool. Disposing it ends the entry.
    /// </summary>
    private sealed class EntryStream : Stream
    {
        private readonly DeterministicZipWriter _writer;
        private readonly StreamingSink? _streamingSink;
        private readonly Stream _sink;
        private int _level;
        private bool _sniff;
        private RentedBuffer<byte>? _block;
        private int _blockFill;
        private DeflateStream? _deflate;
        private uint _crc = ZipChecksum.Start;
        private long _size;
        private bool _closed;

        /// <param name="writer">The writer.</param>
        /// <param name="itemName">The item name.</param>
        /// <param name="nameBytes">The item name as UTF-8.</param>
        /// <param name="level">The Deflate level, or 0 for a stored entry.</param>
        /// <param name="sniff">Whether the first bytes of the content decide whether the entry is stored (FR-PKG-056).</param>
        /// <param name="streaming">Whether the entry is written in streaming layout, with a data descriptor (FR-PKG-060).</param>
        /// <param name="odfMimetype">Whether this is the ODF mimetype entry (FR-PKG-064).</param>
        public EntryStream(DeterministicZipWriter writer, string itemName, byte[] nameBytes, int level, bool sniff, bool streaming, bool odfMimetype)
        {
            _writer = writer;
            ItemName = itemName;
            NameBytes = nameBytes;
            _level = level;
            _sniff = sniff;
            IsOdfMimetype = odfMimetype;
            if (streaming)
            {
                _streamingSink = new StreamingSink(writer, this);
                _sink = _streamingSink;
            }
            else
            {
                _sink = writer._spool;
            }
        }

        public string ItemName { get; }

        public byte[] NameBytes { get; }

        public bool IsOdfMimetype { get; }

        /// <summary>Gets the method of the entry's data: stored for an empty entry or a level of 0, else Deflate. It is final once data reaches the sink.</summary>
        public ushort Method => _size == 0 || _level == 0 ? ZipRecordWriter.MethodStored : ZipRecordWriter.MethodDeflate;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => !_closed;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            _writer.ThrowIfNotOpen();
            if (buffer.IsEmpty)
            {
                return;
            }

            try
            {
                Accept(buffer);
            }
            catch
            {
                _writer.Fault();
                throw;
            }
        }

        public override void WriteByte(byte value)
        {
            Span<byte> one = [value];
            Write(one);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            ValidateBufferArguments(buffer, offset, count);
            return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Write(buffer.Span);
            return ValueTask.CompletedTask;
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

        /// <summary>Releases the entry's resources without writing it, when the writer is disposed while the entry is open.</summary>
        public void Abandon()
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            Release();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_closed)
            {
                _closed = true;
                try
                {
                    if (_writer._state == State.Open)
                    {
                        Complete();
                    }
                }
                finally
                {
                    Release();
                    if (ReferenceEquals(_writer._openEntry, this))
                    {
                        _writer._openEntry = null;
                    }
                }
            }

            base.Dispose(disposing);
        }

        private void Accept(ReadOnlySpan<byte> data)
        {
            _crc = ZipChecksum.Update(_crc, data);
            _size += data.Length;
            _streamingSink?.CheckUncompressedSize(_size);
            while (!data.IsEmpty)
            {
                if (_level == 0 && _blockFill == 0)
                {
                    // A stored entry: the content goes to the sink as it comes (also when the signature decided so after the first block).
                    WriteStored(data);
                    return;
                }

                _block ??= _writer._scope.Buffers.Rent<byte>(StepLength);
                int count = Math.Min(StepLength - _blockFill, data.Length);
                data[..count].CopyTo(_block.Span[_blockFill..]);
                _blockFill += count;
                data = data[count..];
                if (_blockFill == StepLength)
                {
                    FlushBlock();
                }
            }
        }

        private void WriteStored(ReadOnlySpan<byte> data)
        {
            while (!data.IsEmpty)
            {
                int count = Math.Min(StepLength, data.Length);
                _writer._checkpoint.Check();
                _sink.Write(data[..count]);
                data = data[count..];
            }
        }

        /// <summary>
        /// Passes the full or final block to the encoder, or to the sink when the entry is stored. The first block decides by its signature whether
        /// an entry with <see cref="IncompressibleContentPolicy.Store"/> is stored (FR-PKG-056); the encoder is created with the first block it
        /// gets, so empty entries never have one.
        /// </summary>
        private void FlushBlock()
        {
            _writer._checkpoint.Check();
            if (_sniff)
            {
                _sniff = false;
                if (IncompressibleContent.HasIncompressibleSignature(_block!.Span[..Math.Min(_blockFill, IncompressibleContent.SignatureLength)]))
                {
                    _level = 0;
                }
            }

            if (_level == 0)
            {
                WriteStored(_block!.Span[.._blockFill]);
            }
            else
            {
                _deflate ??= new DeflateStream(
                    _sink,
                    new ZLibCompressionOptions { CompressionLevel = _level, CompressionStrategy = ZLibCompressionStrategy.Default },
                    leaveOpen: true);
                _deflate.Write(_block!.Span[.._blockFill]);
            }

            _blockFill = 0;
        }

        private void Complete()
        {
            try
            {
                // An entry shorter than one block is still in the block; flushing it settles the method (signature check) before the method is read.
                if (_blockFill > 0)
                {
                    FlushBlock();
                }

                if (_size > 0 && _level != 0)
                {
                    // Disposing the encoder writes the final block into the sink.
                    _deflate!.Dispose();
                    _deflate = null;
                }
            }
            catch
            {
                _writer.Fault();
                throw;
            }

            // FR-PKG-057: empty entries are stored with CRC 0 and sizes 0 (Method reads the size).
            if (_streamingSink is { } sink)
            {
                _writer.CommitStreamingEntry(this, sink, ZipChecksum.Finish(_crc), _size);
            }
            else
            {
                _writer.CommitEntry(this, Method, ZipChecksum.Finish(_crc), _size);
            }
        }

        private void Release()
        {
            // An encoder that is still here belongs to an abandoned entry; what it still writes must not reach the output.
            _streamingSink?.Discard();
            _deflate?.Dispose();
            _deflate = null;
            _block?.Dispose();
            _block = null;
        }
    }
}
