// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp;

// The blob store of the presentation (spec 01 section 6.5, FR-ARC-040, FR-ARC-041): the binary content of the model, addressed by BlobId.
// The first model content that lives in it is custom XML (T07.05.06); media, fonts, OLE data and the source package follow with their tasks.
public sealed partial class Presentation
{
    private BlobStore? _blobs;

    // For readers (views, lint rules): the store when there is one, because reading must not make it.
    internal BlobStore? BlobsOrNull => Volatile.Read(ref _blobs);

    /// <summary>
    /// Gets the blob store that holds the binary content of the presentation. A presentation made by <c>Create</c> has a store with
    /// the default options, made on first use; a loaded presentation has the store the reader gave it with
    /// <see cref="AdoptBlobStore"/>. The presentation owns the store and releases it, with its temporary files, when it is disposed.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    internal BlobStore Blobs
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            BlobStore? existing = Volatile.Read(ref _blobs);
            if (existing is not null)
            {
                return existing;
            }

            var created = new BlobStore();
            BlobStore? published = Interlocked.CompareExchange(ref _blobs, created, null);
            if (published is null)
            {
                return created;
            }

            created.Dispose();
            return published;
        }
    }

    /// <summary>
    /// Makes <paramref name="store"/> the blob store of the presentation, before any content was added to it; the format readers call it
    /// with the store that holds the lazily read content of the source. The presentation takes ownership and disposes the store.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The presentation has a blob store already.</exception>
    internal void AdoptBlobStore(BlobStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (Interlocked.CompareExchange(ref _blobs, store, null) is not null)
        {
            throw new InvalidOperationException("The presentation has a blob store already.");
        }
    }

    // Called by Dispose: releases the blob store and its temporary files (FR-ARC-041).
    private void DisposeBlobs()
    {
        Volatile.Read(ref _images)?.ReleaseSources();
        Interlocked.Exchange(ref _blobs, null)?.Dispose();
    }
}
