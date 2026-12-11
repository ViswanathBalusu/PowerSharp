// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// The storage of one blob in a <see cref="BlobStore"/>: an <see cref="IBlobSource"/> that the store releases when it is disposed.
/// After that every use fails with <see cref="ObjectDisposedException"/>.
/// </summary>
internal abstract class BlobBacking : IBlobSource, IDisposable
{
    private int _disposed;

    /// <summary>Gets where the bytes are kept.</summary>
    public abstract BlobBackingKind Kind { get; }

    /// <inheritdoc />
    public abstract long Length { get; }

    /// <summary>Gets a value that tells whether <see cref="Dispose"/> was called.</summary>
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>
    /// Gets or sets the counters of the store that owns the blob, or <see langword="null"/> before the store published it. The store
    /// sets it once, before the blob can be found.
    /// </summary>
    internal BlobStoreMetrics? Metrics { get; set; }

    /// <inheritdoc />
    public Stream OpenRead()
    {
        ThrowIfDisposed();
        Stream stream = OpenReadCore();
        return Metrics is { } metrics ? new CountedReadStream(stream, metrics, Kind) : stream;
    }

    /// <inheritdoc />
    public virtual bool TryGetMemory(out ReadOnlyMemory<byte> memory)
    {
        memory = default;
        return false;
    }

    /// <summary>Releases the storage. Calling it again has no effect.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            Release();
        }
    }

    /// <summary>Opens a new stream over the content; the source is not disposed.</summary>
    protected abstract Stream OpenReadCore();

    /// <summary>Releases the storage; called once.</summary>
    protected abstract void Release();

    /// <summary>Throws <see cref="ObjectDisposedException"/> when the source was released.</summary>
    protected void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
    }
}
