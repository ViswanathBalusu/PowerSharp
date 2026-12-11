// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// Reads the data of the streams of a compound file, lazily, as blob sources ([MS-CFB] sections 2.1, 2.3, 2.4, 2.7 and 2.8, spec 06
/// section 6.10 steps 5 and 6, FR-PKG-337, FR-PKG-338, FR-PKG-340, FR-PKG-342 and FR-PKG-525).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Open"/> turns a stream entry into an <see cref="IBlobSource"/>: it validates the chain of the stream, which takes a few
/// bytes per sector and reads no stream data, and every <see cref="IBlobSource.OpenRead"/> of the result returns an independent,
/// seekable, read-only stream that reads sectors from the file only as they are asked for. A caller that wants the content in the
/// blob store passes the stream to <c>BlobStore.Add</c>; a caller that only needs a few bytes reads a few sectors.
/// </para>
/// <para>
/// A stream whose size is below the cutoff of 4,096 bytes lives in the mini stream: it is read through the mini FAT in 64-byte
/// mini sectors (<see cref="CfbMiniStream"/>), a stream of 4,096 bytes or more through the FAT in regular sectors. The cutoff is the
/// standard one whatever the header says; a header with another cutoff was reported with PS0670 when it was read. The size that the
/// entry declares is never trusted beyond the chain: the walk of the chain is cut after as many sectors as the size needs, so a
/// longer chain is cut at the size, and a chain that ends sooner is reported with PS0674 and the stream ends where the chain does, so
/// that <see cref="IBlobSource.Length"/> is what can be read. A stream whose chain loops, leaves the file or enters a free, FAT or DIFAT
/// sector fails with <see cref="CorruptDocumentException"/> and PS0671 when it is opened. A stream of size 0 has no chain whatever
/// start sector the entry stores.
/// </para>
/// <para>
/// The size of each stream is checked against <c>MaxCfbStreamBytes</c> before its chain is read, so that a stream that is too large
/// fails with PS0511 and nothing is allocated for it. The streams that are read check the cancellation, the time budget and the abort
/// flag of the operation scope every few sectors.
/// </para>
/// <para>
/// The range lock sector and the user-defined data sectors are ignored (FR-PKG-342) because data is reached only through the sector
/// chains of the directory: the range lock sector of a file above 2 GiB is marked ENDOFCHAIN in the FAT and is in no chain, sectors
/// that nothing refers to are never read, and a chain that does lead to a sector that the FAT marks as free, FAT or DIFAT sector
/// is corrupt.
/// </para>
/// <para>
/// The sector reader keeps one position in the source, so the sources of one reader share a lock; streams of several sources may be
/// read from several threads, and the owner of the reader must not use the sector reader itself meanwhile. The scope must stay usable
/// for as long as streams are read, because it supplies the limits and the cancellation; a stream read after the scope ended still
/// reads, with whatever the scope's token says by then.
/// </para>
/// </remarks>
internal sealed class CfbStreamReader
{
    /// <summary>The size of a mini sector in bytes.</summary>
    internal const int MiniSectorSize = 64;

    /// <summary>The number of sectors between two looks at the cancellation signals.</summary>
    internal const int CheckpointInterval = 32;

    private readonly Lock _gate = new();
    private readonly CfbSectorReader _sectors;
    private readonly CfbFat _fat;
    private readonly CfbDirectoryEntry _root;
    private readonly OperationScope _scope;
    private CfbMiniStream? _mini;

    /// <summary>Initializes a reader of the streams of an opened file.</summary>
    /// <param name="sectors">The sector reader of the file; the reader does not dispose it.</param>
    /// <param name="fat">The FAT of the file.</param>
    /// <param name="root">The root entry, whose stream is the mini stream.</param>
    /// <param name="scope">The operation scope: diagnostics, limits (<c>MaxCfbStreamBytes</c>) and cancellation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="root"/> is not the root storage.</exception>
    public CfbStreamReader(CfbSectorReader sectors, CfbFat fat, CfbDirectoryEntry root, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(sectors);
        ArgumentNullException.ThrowIfNull(fat);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(scope);
        if (!root.IsRoot)
        {
            throw new ArgumentException("The mini stream belongs to the root storage.", nameof(root));
        }

        _sectors = sectors;
        _fat = fat;
        _root = root;
        _scope = scope;
    }

    /// <summary>
    /// Opens the data of a stream: checks its size against the limit and follows its sector chain, but reads no stream data.
    /// </summary>
    /// <param name="entry">A stream entry of the directory that was read from the same file.</param>
    /// <returns>
    /// The source of the content; its length is the declared size of the stream, or the length of its chain when that is shorter
    /// (PS0674). Every <see cref="IBlobSource.OpenRead"/> reads from the file on demand.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entry"/> is not a stream.</exception>
    /// <exception cref="CorruptDocumentException">The chain of the stream (or of the mini stream and mini FAT) is not valid (PS0671).</exception>
    /// <exception cref="ResourceLimitExceededException">The stream is larger than <c>MaxCfbStreamBytes</c>, after PS0511 was reported.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public IBlobSource Open(CfbDirectoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!entry.IsStream)
        {
            throw new ArgumentException("Only a stream entry has data.", nameof(entry));
        }

        CancellationCheckpoint checkpoint = _scope.CreateCheckpoint(CheckpointInterval);
        checkpoint.Check();
        long declared = CheckLength(_scope, entry.Id, entry.StreamSize);
        if (declared == 0)
        {
            return new Source(this, null, [], 0, MiniSectorSize);
        }

        lock (_gate)
        {
            bool isMini = entry.StreamSize < CfbConstants.StandardMiniStreamCutoff;
            CfbMiniStream? mini = null;
            CfbChainWalker walker = _fat.Chains;
            int unit = _sectors.SectorSize;
            if (isMini)
            {
                mini = _mini ??= CfbMiniStream.Open(_sectors, _fat, _root, _scope);
                walker = mini.Chains;
                unit = MiniSectorSize;
            }

            long needed = (declared + unit - 1) / unit;
            uint[] chain = ReadChain(walker, entry.StartSector, needed, ref checkpoint);
            long length = declared;
            long available = chain.LongLength * unit;
            if (available < declared)
            {
                length = available;
                ReportShortChain(_scope.Diagnostics, entry.Id);
            }

            return new Source(this, mini, chain, length, unit);
        }
    }

    internal static string EntryPath(int id)
    {
        return string.Create(CultureInfo.InvariantCulture, $"Directory[{id}]");
    }

    internal static long ToLength(ulong size)
    {
        return size > long.MaxValue ? long.MaxValue : (long)size;
    }

    // The size of a stream that a read may use: the declared size when it is within MaxCfbStreamBytes (PS0511 otherwise, unless the
    // action of the limit is to clamp, which the limit does not allow by default).
    internal static long CheckLength(OperationScope scope, int id, ulong size)
    {
        long declared = ToLength(size);
        var location = new DiagnosticLocation(RecordPath: EntryPath(id));
        return scope.Budget.Check(LimitIds.MaxCfbStreamBytes, declared, location) == LimitDecision.Clamp
            ? scope.Limits.MaxCfbStreamBytes
            : declared;
    }

    // The first sectors of a chain, at most max of them, each validated as the walker does; the rest of a longer chain is not looked
    // at. A checkpoint tick per sector keeps a long chain cancellable.
    internal static uint[] ReadChain(CfbChainWalker walker, uint start, long max, ref CancellationCheckpoint checkpoint)
    {
        if (max <= 0)
        {
            return [];
        }

        var sectors = new List<uint>((int)Math.Min(max, 1024));
        foreach (uint sector in walker.Walk(start))
        {
            checkpoint.Tick();
            sectors.Add(sector);
            if (sectors.Count >= max)
            {
                break;
            }
        }

        return sectors.ToArray();
    }

    internal static void ReportShortChain(DiagnosticsReporter diagnostics, int id)
    {
        string path = EntryPath(id);
        diagnostics.Report(DiagnosticDescriptors.CfbShortChain, new DiagnosticLocation(RecordPath: path), deduplicationKey: path);
    }

    // One chain: the unit is a sector, or a mini sector for a stream of the mini stream.
    private void ReadUnit(CfbMiniStream? mini, uint unitNumber, int offset, Span<byte> destination)
    {
        lock (_gate)
        {
            if (mini is null)
            {
                _sectors.Read(unitNumber, offset, destination);
            }
            else
            {
                mini.ReadSector(unitNumber, offset, destination);
            }
        }
    }

    /// <summary>The content of one stream: its chain and the places to read it from.</summary>
    private sealed class Source : IBlobSource
    {
        private readonly CfbStreamReader _reader;
        private readonly CfbMiniStream? _mini;
        private readonly uint[] _chain;

        public Source(CfbStreamReader reader, CfbMiniStream? mini, uint[] chain, long length, int unit)
        {
            _reader = reader;
            _mini = mini;
            _chain = chain;
            Length = length;
            Unit = unit;
        }

        public long Length { get; }

        public int Unit { get; }

        public Stream OpenRead()
        {
            return new ChainStream(this, _reader._scope.CreateCheckpoint(CheckpointInterval));
        }

        // The bytes of one unit of the stream (or part of it), by the number of the unit in the stream.
        public void ReadUnit(long index, int offset, Span<byte> destination)
        {
            _reader.ReadUnit(_mini, _chain[(int)index], offset, destination);
        }
    }

    /// <summary>A read-only, seekable stream over one chain; it holds the position and one cached unit and nothing else.</summary>
    private sealed class ChainStream : Stream
    {
        private readonly Source _source;
        private CancellationCheckpoint _checkpoint;
        private byte[]? _cache;
        private long _cachedUnit = -1;
        private long _position;
        private bool _disposed;

        public ChainStream(Source source, CancellationCheckpoint checkpoint)
        {
            _source = source;
            _checkpoint = checkpoint;
        }

        public override bool CanRead => !_disposed;

        public override bool CanSeek => !_disposed;

        public override bool CanWrite => false;

        public override long Length
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _source.Length;
            }
        }

        public override long Position
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _position;
            }

            set
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            long length = _source.Length;
            int unit = _source.Unit;
            int total = 0;
            while (total < buffer.Length && _position < length)
            {
                _checkpoint.Tick();
                long index = _position / unit;
                int inUnit = (int)(_position - (index * unit));
                int count = (int)Math.Min(Math.Min(buffer.Length - total, unit - inUnit), length - _position);
                Span<byte> target = buffer.Slice(total, count);
                if (count == unit)
                {
                    _source.ReadUnit(index, 0, target);
                }
                else
                {
                    // A part of a unit: read the whole unit once, so that small reads of one unit cost one read of the file.
                    byte[] cache = _cache ??= new byte[unit];
                    if (_cachedUnit != index)
                    {
                        _cachedUnit = -1;
                        _source.ReadUnit(index, 0, cache);
                        _cachedUnit = index;
                    }

                    cache.AsSpan(inUnit, count).CopyTo(target);
                }

                total += count;
                _position += count;
            }

            return total;
        }

        public override int ReadByte()
        {
            Span<byte> one = stackalloc byte[1];
            return Read(one) == 1 ? one[0] : -1;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return ValueTask.FromCanceled<int>(cancellationToken);
            }

            return ValueTask.FromResult(Read(buffer.Span));
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            long basePosition = origin switch
            {
                SeekOrigin.Begin => 0,
                SeekOrigin.Current => _position,
                SeekOrigin.End => _source.Length,
                _ => throw new ArgumentException("The seek origin is not valid.", nameof(origin)),
            };

            long target = basePosition + offset;
            if (target < 0 || (offset > 0 && target < basePosition))
            {
                throw new IOException("An attempt was made to move the position before the beginning of the stream.");
            }

            _position = target;
            return target;
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException("A compound file stream is read-only.");
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException("A compound file stream is read-only.");
        }

        protected override void Dispose(bool disposing)
        {
            _disposed = true;
            _cache = null;
            base.Dispose(disposing);
        }
    }
}
