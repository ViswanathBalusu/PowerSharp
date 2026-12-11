// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// The store of the binary content of a presentation (spec 01 section 6.5, FR-ARC-040, FR-ARC-041): images, media, OLE data, fonts and
/// preserved binary parts, addressed by <see cref="BlobId"/> (the SHA-256 of the content) so that equal content is stored once.
/// </summary>
/// <remarks>
/// <para>
/// A blob has one of three backings (<see cref="BlobBackingKind"/>): a range of the source package that is read on demand and takes
/// no memory (<see cref="AddRange(Func{Stream}, long, long)"/>), a byte array in memory, or a temporary file. Content that the store
/// copies (<see cref="Add(ReadOnlySpan{byte})"/>, <see cref="Add(Stream, CancellationToken)"/>) goes to memory while the resident
/// bytes stay within <see cref="BlobStoreOptions.MaxInMemoryBytes"/>; what does not fit is written to a temporary file when
/// <see cref="BlobStoreOptions.AllowTemporaryFiles"/> is <see langword="true"/>, and otherwise the call fails with
/// <see cref="ResourceLimitExceededException"/> (PS0511, limit <see cref="LimitIds.MemoryBudgetBytes"/>, configured value
/// <see cref="BlobStoreOptions.MaxInMemoryBytes"/>) after it reported the diagnostic. A blob is never moved from memory to a file
/// later, so the policy applies when a blob is added.
/// </para>
/// <para>
/// A blob that is already in the store is not stored again: the second <c>Add</c> of the same content returns the same id and keeps
/// the first backing, and nothing is written for the copy. (With temporary files not allowed, a duplicate that is read from a stream that cannot be rewound is only recognised at its end, so it counts against the memory budget while it is read.) A stream of unknown length is held in pieces while it is read and joined
/// into one array when it ends, so that one blob takes up to twice its size in memory for a moment; a stream of known length is read
/// into an array of its size.
/// </para>
/// <para>
/// The store owns its temporary files (it keeps its own <see cref="TemporaryFileRegistry"/>, because the blobs outlive the
/// operation that added them). They are created with <see cref="FileOptions.DeleteOnClose"/> and are also deleted explicitly, and
/// <see cref="Dispose"/> removes them all. A file whose copy fails is deleted at once, so a failed <c>Add</c> leaves nothing behind.
/// Names depend only on a counter (spec 05 section 6.8), and the library neither starts a process nor uses the network.
/// </para>
/// <para>
/// All members are thread-safe. The sources that the store returns are valid until the store is disposed; after that using one fails
/// with <see cref="ObjectDisposedException"/>.
/// </para>
/// </remarks>
public sealed class BlobStore : IDisposable
{
    private const int CopyBufferSize = 81_920;
    private const string TemporaryFileNamePrefix = "powersharp-blob";

    private readonly Lock _gate = new();
    private readonly Dictionary<BlobId, BlobBacking> _blobs = [];
    private readonly TemporaryFileRegistry _registry;
    private readonly DiagnosticsReporter _diagnostics;
    private long _memoryBytes;
    private long _temporaryFileBytes;
    private int _temporaryFileCount;
    private bool _disposed;
    private IReadOnlyList<Exception> _cleanupFailures = [];

    /// <summary>Initializes an empty store.</summary>
    /// <param name="options">The policy of the store, or <see langword="null"/> for <see cref="BlobStoreOptions.Default"/>.</param>
    /// <param name="diagnostics">
    /// The reporter that receives the diagnostic of a blob that cannot be stored, or <see langword="null"/> for one that discards
    /// diagnostics (the exception is thrown either way).
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid (see <see cref="BlobStoreOptions.Validate"/>).</exception>
    public BlobStore(BlobStoreOptions? options = null, DiagnosticsReporter? diagnostics = null)
    {
        options ??= BlobStoreOptions.Default;
        options.Validate();
        Options = options;
        _diagnostics = diagnostics ?? DiagnosticsOptions.Default.CreateReporter();
        _registry = new TemporaryFileRegistry(options.TemporaryDirectory);
    }

    /// <summary>Gets the policy of the store.</summary>
    public BlobStoreOptions Options { get; }

    /// <summary>
    /// Gets the counters of the payload bytes that this store has handed out, per backing (T01.07.04, NFR-ARC-002). They stay
    /// readable after the store is disposed.
    /// </summary>
    public BlobStoreMetrics Metrics { get; } = new();

    /// <summary>Gets the reporter that the store uses, so that sources that are bound to it report to the same operation.</summary>
    internal DiagnosticsReporter Diagnostics => _diagnostics;

    /// <summary>Gets the number of distinct blobs in the store.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _blobs.Count;
            }
        }
    }

    /// <summary>Gets the bytes of blob content that are resident in memory, or are being read into memory by a running <c>Add</c>.</summary>
    public long MemoryBytes
    {
        get
        {
            lock (_gate)
            {
                return _memoryBytes;
            }
        }
    }

    /// <summary>Gets the bytes of blob content that are in temporary files.</summary>
    public long TemporaryFileBytes
    {
        get
        {
            lock (_gate)
            {
                return _temporaryFileBytes;
            }
        }
    }

    /// <summary>Gets the number of blobs that are in temporary files.</summary>
    public int TemporaryFileCount
    {
        get
        {
            lock (_gate)
            {
                return _temporaryFileCount;
            }
        }
    }

    /// <summary>Gets a value that tells whether <see cref="Dispose"/> was called.</summary>
    public bool IsDisposed
    {
        get
        {
            lock (_gate)
            {
                return _disposed;
            }
        }
    }

    /// <summary>
    /// Gets the files that <see cref="Dispose"/> could not delete, which is empty while the store is in use and normally afterwards.
    /// </summary>
    public IReadOnlyList<Exception> CleanupFailures
    {
        get
        {
            lock (_gate)
            {
                return _cleanupFailures;
            }
        }
    }

    /// <summary>Stores a copy of some bytes.</summary>
    /// <param name="data">The content. Empty content is allowed.</param>
    /// <returns>The id of the content; the same id as before when the store already had it.</returns>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The content does not fit in memory and temporary files are not allowed.
    /// </exception>
    /// <exception cref="IOException">The temporary file could not be created or written.</exception>
    public BlobId Add(ReadOnlySpan<byte> data)
    {
        ThrowIfDisposed();
        var id = BlobId.Compute(data);
        if (Contains(id))
        {
            return id;
        }

        BlobBacking backing;
        if (TryReserveMemory(data.Length))
        {
            try
            {
                backing = new MemoryBlobBacking(data.ToArray());
            }
            catch
            {
                ReleaseMemory(data.Length);
                throw;
            }
        }
        else
        {
            RequireSpillAllowed(data.Length);
            FileStream file = CreateTemporaryFile();
            try
            {
                if (!data.IsEmpty)
                {
                    RandomAccess.Write(file.SafeFileHandle, data, 0);
                }
            }
            catch
            {
                DiscardTemporaryFile(file);
                throw;
            }

            backing = new TemporaryFileBlobBacking(file, data.Length);
        }

        Publish(id, backing);
        return id;
    }

    /// <summary>Stores a copy of the remaining content of a stream, reading it to its end.</summary>
    /// <param name="source">A readable stream, read from its current position. It is not closed.</param>
    /// <param name="cancellationToken">A token that cancels the copy; the partial copy is discarded.</param>
    /// <returns>The id of the content; the same id as before when the store already had it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is not readable.</exception>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The content does not fit in memory and temporary files are not allowed.
    /// </exception>
    /// <exception cref="IOException">The stream or the temporary file failed.</exception>
    public BlobId Add(Stream source, CancellationToken cancellationToken = default)
    {
        ValidateSource(source);
        ThrowIfDisposed();
        long expected = ExpectedLength(source);
        if (MightBeRefused(source, expected))
        {
            long start = source.Position;
            var existing = BlobId.Compute(source);
            source.Position = start;
            if (Contains(existing))
            {
                return existing;
            }
        }

        using Ingest ingest = new(this, expected);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int read = source.Read(buffer, 0, buffer.Length);
                if (read <= 0)
                {
                    break;
                }

                ingest.Append(buffer.AsSpan(0, read));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return ingest.Complete();
    }

    /// <summary>Stores a copy of the remaining content of a stream, reading it to its end.</summary>
    /// <param name="source">A readable stream, read from its current position. It is not closed.</param>
    /// <param name="cancellationToken">A token that cancels the copy; the partial copy is discarded.</param>
    /// <returns>The id of the content; the same id as before when the store already had it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is not readable.</exception>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The content does not fit in memory and temporary files are not allowed.
    /// </exception>
    /// <exception cref="IOException">The stream or the temporary file failed.</exception>
    public async ValueTask<BlobId> AddAsync(Stream source, CancellationToken cancellationToken = default)
    {
        ValidateSource(source);
        ThrowIfDisposed();
        long expected = ExpectedLength(source);
        if (MightBeRefused(source, expected))
        {
            long start = source.Position;
            BlobId existing = await BlobId.ComputeAsync(source, cancellationToken).ConfigureAwait(false);
            source.Position = start;
            if (Contains(existing))
            {
                return existing;
            }
        }

        using Ingest ingest = new(this, expected);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
        try
        {
            while (true)
            {
                int read = await source.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (read <= 0)
                {
                    break;
                }

                ingest.Append(buffer.AsSpan(0, read));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return ingest.Complete();
    }

    /// <summary>
    /// Adds a byte range of the source package as a blob that is read on demand and takes no memory. The range is read once now to
    /// compute its id; use <see cref="AddRange(BlobId, Func{Stream}, long, long)"/> when the id is known.
    /// </summary>
    /// <param name="openSource">
    /// Opens a new readable, seekable stream over the whole source, for example the package file. The store calls it for every read and
    /// disposes the stream it returned, so it must be safe to call from several threads.
    /// </param>
    /// <param name="offset">The position of the first byte of the content in the source.</param>
    /// <param name="length">The number of bytes of the content.</param>
    /// <returns>The id of the content; the same id as before when the store already had it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> or <paramref name="length"/> is negative.</exception>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="IOException">The source cannot be opened or is shorter than the range.</exception>
    public BlobId AddRange(Func<Stream> openSource, long offset, long length)
    {
        ValidateRange(openSource, offset, length);
        ThrowIfDisposed();
        BlobId id;
        using (Stream content = new CountedReadStream(RangeReadStream.Open(openSource, offset, length), Metrics, BlobBackingKind.PackageRange))
        {
            id = BlobId.Compute(content);
        }

        Publish(id, new PackageRangeBlobBacking(openSource, offset, length));
        return id;
    }

    /// <summary>
    /// Adds a byte range of the source package as a blob that is read on demand and takes no memory, under an id that the caller
    /// knows. Nothing is read now, so a load that only registers its media reads no payloads (NFR-ARC-002).
    /// </summary>
    /// <param name="id">
    /// The SHA-256 id of the content. The store trusts it: a wrong id makes the store treat different content as equal.
    /// </param>
    /// <param name="openSource">
    /// Opens a new readable, seekable stream over the whole source. The store calls it for every read and disposes the stream it
    /// returned, so it must be safe to call from several threads.
    /// </param>
    /// <param name="offset">The position of the first byte of the content in the source.</param>
    /// <param name="length">The number of bytes of the content.</param>
    /// <returns><paramref name="id"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is <c>default(BlobId)</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> or <paramref name="length"/> is negative.</exception>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    public BlobId AddRange(BlobId id, Func<Stream> openSource, long offset, long length)
    {
        if (id.IsDefault)
        {
            throw new ArgumentException("The id must not be default(BlobId).", nameof(id));
        }

        ValidateRange(openSource, offset, length);
        ThrowIfDisposed();
        Publish(id, new PackageRangeBlobBacking(openSource, offset, length));
        return id;
    }

    /// <summary>Tells whether the store has a blob.</summary>
    /// <param name="id">The id of the blob.</param>
    /// <returns><see langword="true"/> when the blob is in the store.</returns>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    public bool Contains(BlobId id)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _blobs.ContainsKey(id);
        }
    }

    /// <summary>Gets the source of a blob.</summary>
    /// <param name="id">The id of the blob.</param>
    /// <param name="source">The source, valid until the store is disposed; <see langword="null"/> when there is no such blob.</param>
    /// <returns><see langword="true"/> when the blob is in the store.</returns>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    public bool TryGet(BlobId id, [NotNullWhen(true)] out IBlobSource? source)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_blobs.TryGetValue(id, out BlobBacking? backing))
            {
                source = backing;
                return true;
            }
        }

        source = null;
        return false;
    }

    /// <summary>Gets the source of a blob.</summary>
    /// <param name="id">The id of the blob.</param>
    /// <returns>The source, valid until the store is disposed.</returns>
    /// <exception cref="KeyNotFoundException">The store has no blob with this id.</exception>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    public IBlobSource Get(BlobId id)
    {
        if (!TryGet(id, out IBlobSource? source))
        {
            throw new KeyNotFoundException("The blob store has no blob " + id.ToShortString() + ".");
        }

        return source;
    }

    /// <summary>Gets where a blob is kept.</summary>
    /// <param name="id">The id of the blob.</param>
    /// <param name="kind">The backing of the blob; meaningful only when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the blob is in the store.</returns>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    public bool TryGetBackingKind(BlobId id, out BlobBackingKind kind)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_blobs.TryGetValue(id, out BlobBacking? backing))
            {
                kind = backing.Kind;
                return true;
            }
        }

        kind = default;
        return false;
    }

    /// <summary>Gets the ids of all blobs, in the order of their digests, so that the result does not depend on insertion order.</summary>
    /// <returns>A snapshot of the ids.</returns>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    public IReadOnlyList<BlobId> GetIds()
    {
        BlobId[] ids;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ids = new BlobId[_blobs.Count];
            _blobs.Keys.CopyTo(ids, 0);
        }

        Array.Sort(ids);
        return ids;
    }

    /// <summary>
    /// Releases every blob and deletes the temporary files (FR-ARC-041). Sources that were returned stop working. It does not throw: a
    /// file that cannot be deleted is listed in <see cref="CleanupFailures"/>. Calling it again has no effect.
    /// </summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Cleanup never throws; every failure is recorded in CleanupFailures.")]
    public void Dispose()
    {
        BlobBacking[] backings;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            backings = new BlobBacking[_blobs.Count];
            _blobs.Values.CopyTo(backings, 0);
            _blobs.Clear();
            _memoryBytes = 0;
            _temporaryFileBytes = 0;
            _temporaryFileCount = 0;
        }

        List<Exception> failures = [];
        foreach (BlobBacking backing in backings)
        {
            try
            {
                backing.Dispose();
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }

        failures.AddRange(_registry.DeleteAll());
        lock (_gate)
        {
            _cleanupFailures = failures;
        }
    }

    private static void ValidateSource(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead)
        {
            throw new ArgumentException("The stream is not readable.", nameof(source));
        }
    }

    private static void ValidateRange(Func<Stream> openSource, long offset, long length)
    {
        ArgumentNullException.ThrowIfNull(openSource);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
    }

    private static long ExpectedLength(Stream source)
    {
        if (!source.CanSeek)
        {
            return -1;
        }

        long remaining = source.Length - source.Position;
        return remaining < 0 ? 0 : remaining;
    }

    /// <summary>
    /// Tells whether a stream of known length would be refused for lack of memory with temporary files not allowed. Such a stream is hashed
    /// first when it can be rewound, because the refusal does not apply to content that the store already has.
    /// </summary>
    private bool MightBeRefused(Stream source, long expected)
    {
        if (Options.AllowTemporaryFiles || expected < 0 || !source.CanSeek)
        {
            return false;
        }

        return expected > Array.MaxLength || expected > Options.MaxInMemoryBytes - MemoryBytes;
    }

    private static long SaturatingAdd(long left, long right)
    {
        long sum = unchecked(left + right);
        return sum < left ? long.MaxValue : sum;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
    }

    /// <summary>Reserves bytes of the in-memory budget; returns <see langword="false"/> when they do not fit.</summary>
    internal bool TryReserveMemory(long bytes)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            // _memoryBytes never exceeds the maximum, so the subtraction cannot overflow.
            if (bytes > Options.MaxInMemoryBytes - _memoryBytes)
            {
                return false;
            }

            _memoryBytes += bytes;
            return true;
        }
    }

    internal void ReleaseMemory(long bytes)
    {
        lock (_gate)
        {
            _memoryBytes = bytes > _memoryBytes ? 0 : _memoryBytes - bytes;
        }
    }

    /// <summary>Fails with PS0511 when a blob that does not fit in memory may not go to a file.</summary>
    /// <param name="blobBytes">The size of the blob that does not fit.</param>
    internal void RequireSpillAllowed(long blobBytes)
    {
        if (Options.AllowTemporaryFiles)
        {
            return;
        }

        long observed = SaturatingAdd(MemoryBytes, blobBytes);
        _diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, Options.MaxInMemoryBytes, observed);
    }

    private FileStream CreateTemporaryFile()
    {
        return CreateTemporaryFile(TemporaryFileNamePrefix);
    }

    /// <summary>Creates a temporary file that the store deletes when it is disposed, with a name that starts with a given prefix.</summary>
    internal FileStream CreateTemporaryFile(string namePrefix)
    {
        return _registry.Create(namePrefix, null, FileOptions.DeleteOnClose);
    }

    /// <summary>Closes and deletes a temporary file whose content is not wanted; never throws for a file that cannot be deleted.</summary>
    internal void DiscardTemporaryFile(FileStream file)
    {
        string path = file.Name;
        try
        {
            file.Dispose();
            _registry.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The file stays registered, so Dispose deletes it and reports it if that fails again.
        }
    }

    /// <summary>Adds a finished blob unless the content is already stored; discards the backing in that case.</summary>
    private void Publish(BlobId id, BlobBacking backing)
    {
        bool added = false;
        bool disposed = false;
        lock (_gate)
        {
            if (_disposed)
            {
                disposed = true;
            }
            else if (_blobs.TryAdd(id, backing))
            {
                // Readers find the blob only through the lock, so they see the counters.
                backing.Metrics = Metrics;
                added = true;
                if (backing.Kind == BlobBackingKind.TemporaryFile)
                {
                    _temporaryFileBytes += backing.Length;
                    _temporaryFileCount++;
                }
            }
        }

        if (added)
        {
            if (backing.Kind == BlobBackingKind.TemporaryFile)
            {
                PowerSharpTelemetry.AddBlobSpills();
            }

            return;
        }

        Discard(backing);
        ObjectDisposedException.ThrowIf(disposed, this);
    }

    /// <summary>Releases a backing that was not added, with the memory it reserved and the file it holds.</summary>
    private void Discard(BlobBacking backing)
    {
        switch (backing)
        {
            case MemoryBlobBacking:
                backing.Dispose();
                ReleaseMemory(backing.Length);
                break;
            case TemporaryFileBlobBacking file:
                backing.Dispose();
                try
                {
                    _registry.Delete(file.Path);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Still registered; Dispose retries.
                }

                break;
            default:
                backing.Dispose();
                break;
        }
    }

    /// <summary>
    /// One copy of a stream into the store: it hashes the bytes as they arrive and keeps them in memory while the budget allows, then in
    /// a temporary file. Disposing it before <see cref="Complete"/> gives back the reservation and deletes the file.
    /// </summary>
    private sealed class Ingest : IDisposable
    {
        private readonly BlobStore _store;
        private readonly IncrementalHash _hash;
        private List<byte[]>? _pieces;
        private byte[]? _exact;
        private int _exactFilled;
        private long _reserved;
        private FileStream? _file;
        private long _fileLength;

        public Ingest(BlobStore store, long expectedLength)
        {
            _store = store;
            if (expectedLength < 0)
            {
                _pieces = [];
            }
            else if (expectedLength <= Array.MaxLength && store.TryReserveMemory(expectedLength))
            {
                _reserved = expectedLength;
                _exact = new byte[expectedLength];
            }
            else
            {
                store.RequireSpillAllowed(expectedLength);
                _file = store.CreateTemporaryFile();
            }

            _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        }

        public void Append(ReadOnlySpan<byte> chunk)
        {
            _hash.AppendData(chunk);
            if (_exact is not null)
            {
                int room = _exact.Length - _exactFilled;
                if (chunk.Length <= room)
                {
                    chunk.CopyTo(_exact.AsSpan(_exactFilled));
                    _exactFilled += chunk.Length;
                    return;
                }

                // The stream is longer than it said; carry on in pieces.
                _pieces = [];
                if (_exactFilled > 0)
                {
                    _pieces.Add(_exactFilled == _exact.Length ? _exact : _exact.AsSpan(0, _exactFilled).ToArray());
                }

                _store.ReleaseMemory(_exact.Length - _exactFilled);
                _reserved -= _exact.Length - _exactFilled;
                _exact = null;
            }

            if (_file is null)
            {
                if (_store.TryReserveMemory(chunk.Length))
                {
                    _reserved += chunk.Length;
                    _pieces!.Add(chunk.ToArray());
                    return;
                }

                _store.RequireSpillAllowed(_reserved + chunk.Length);
                MoveToFile();
            }

            RandomAccess.Write(_file!.SafeFileHandle, chunk, _fileLength);
            _fileLength += chunk.Length;
        }

        public BlobId Complete()
        {
            var id = new BlobId(_hash.GetHashAndReset());
            if (_store.Contains(id))
            {
                // Dispose gives back the reservation and deletes the file.
                return id;
            }

            BlobBacking backing;
            if (_file is not null)
            {
                backing = new TemporaryFileBlobBacking(_file, _fileLength);
                _file = null;
            }
            else
            {
                byte[] data = Join();
                if (_reserved != data.Length)
                {
                    _store.ReleaseMemory(_reserved - data.Length);
                }

                backing = new MemoryBlobBacking(data);
                _reserved = 0;
            }

            _store.Publish(id, backing);
            return id;
        }

        public void Dispose()
        {
            _hash.Dispose();
            if (_file is not null)
            {
                _store.DiscardTemporaryFile(_file);
                _file = null;
            }

            if (_reserved > 0)
            {
                _store.ReleaseMemory(_reserved);
                _reserved = 0;
            }

        }

        private byte[] Join()
        {
            if (_exact is not null)
            {
                return _exactFilled == _exact.Length ? _exact : _exact.AsSpan(0, _exactFilled).ToArray();
            }

            List<byte[]> pieces = _pieces!;
            if (pieces.Count == 1)
            {
                return pieces[0];
            }

            long total = 0;
            foreach (byte[] piece in pieces)
            {
                total += piece.Length;
            }

            byte[] joined = new byte[total];
            int offset = 0;
            foreach (byte[] piece in pieces)
            {
                piece.CopyTo(joined, offset);
                offset += piece.Length;
            }

            return joined;
        }

        private void MoveToFile()
        {
            FileStream file = _store.CreateTemporaryFile();
            try
            {
                if (_pieces is not null)
                {
                    foreach (byte[] piece in _pieces)
                    {
                        RandomAccess.Write(file.SafeFileHandle, piece, _fileLength);
                        _fileLength += piece.Length;
                    }
                }
            }
            catch
            {
                _store.DiscardTemporaryFile(file);
                throw;
            }

            _file = file;
            _pieces = null;
            _store.ReleaseMemory(_reserved);
            _reserved = 0;
        }
    }
}
