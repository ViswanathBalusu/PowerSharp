// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;

namespace PowerSharp;

/// <summary>
/// Takes the media that a caller adds from a stream into the blob store of a presentation, according to a <see cref="StreamAccess"/>
/// (spec 05 section 3.6, FR-DIA-295, FR-DIA-296, T05.05.04). The media-adding APIs of chapters 14 and 15 (pictures, audio, video,
/// OLE objects, fonts) call <see cref="Ingest"/> and keep the returned <see cref="BlobId"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="StreamAccess.CopyAndRelease"/> reads the stream from its current position to its end into the store before
/// <see cref="Ingest"/> returns, in memory or in a temporary file as the policy of the store says, so the caller may dispose or
/// reuse the stream at once; a non-seekable stream is allowed. <see cref="StreamAccess.KeepOpen"/> registers the bytes from the
/// current position to the end as a lazy blob that reads from the caller's stream whenever its content is needed (for example when the
/// presentation is saved), and takes no memory in between. It needs a seekable stream and refuses any other with
/// <see cref="ArgumentException"/>. The id of a blob is the SHA-256 of its content, so registering reads the range once, in chunks
/// that are not kept, to compute it; every later read is on demand.
/// </para>
/// <para>
/// While a lazy blob depends on the caller's stream, the caller keeps it open, unmodified and unused by others until the
/// presentation is disposed. The length of the stream is recorded when the media is added and checked before every read of the blob
/// (and during it): a stream whose length changed fails that read with <see cref="CorruptDocumentException"/> and PS0553 instead of
/// delivering mixed content (FR-DIA-296, <see cref="SourceGuard"/>). The stream is never disposed by the library, whatever the
/// access is. Reads of one stream by several blobs are serialised, because the stream has a single position.
/// </para>
/// </remarks>
internal static class MediaIngestion
{
    private const string MediaStreamLabel = "media stream";

    /// <summary>Takes the content of a stream into a blob store.</summary>
    /// <param name="store">The blob store of the presentation.</param>
    /// <param name="stream">The readable stream, taken from its current position to its end. It is not disposed.</param>
    /// <param name="access">What to do with the stream.</param>
    /// <param name="diagnostics">
    /// The reporter that receives PS0553 when a lazy blob finds its stream changed, or <see langword="null"/> for one that discards
    /// diagnostics (the exception is thrown either way).
    /// </param>
    /// <param name="cancellationToken">A token that cancels the copy of <see cref="StreamAccess.CopyAndRelease"/>; the partial copy is discarded.</param>
    /// <returns>The id of the content; the same id as before when the store already had it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="access"/> is not a member of <see cref="StreamAccess"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="stream"/> is not readable, or <paramref name="access"/> is <see cref="StreamAccess.KeepOpen"/> and the stream is not seekable (FR-DIA-295).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="ResourceLimitExceededException">With <see cref="StreamAccess.CopyAndRelease"/>, the content fits neither in memory nor in a temporary file.</exception>
    /// <exception cref="IOException">The stream or the temporary file failed.</exception>
    internal static BlobId Ingest(
        BlobStore store,
        Stream stream,
        StreamAccess access,
        DiagnosticsReporter? diagnostics = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(stream);
        if (!Enum.IsDefined(access))
        {
            throw new ArgumentOutOfRangeException(nameof(access), access, "The value is not a stream access mode.");
        }

        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream is not readable.", nameof(stream));
        }

        if (access == StreamAccess.CopyAndRelease)
        {
            return store.Add(stream, cancellationToken);
        }

        if (!stream.CanSeek)
        {
            throw new ArgumentException("StreamAccess.KeepOpen needs a seekable stream; use StreamAccess.CopyAndRelease for a stream that cannot seek.", nameof(stream));
        }

        ObjectDisposedException.ThrowIf(store.IsDisposed, store);
        long origin = stream.Position;
        long length = Math.Max(0, stream.Length - origin);
        var guard = SourceGuard.ForStream(stream, MediaStreamLabel, diagnostics);
        var lazy = new LazyStream(stream, guard);
        return store.AddRange(guard.Guard(lazy.Open), origin, length);
    }

    /// <summary>Hands out views of one caller stream, which has a single position, one reader at a time.</summary>
    private sealed class LazyStream(Stream inner, SourceGuard guard)
    {
        private readonly Lock _gate = new();

        public long Length => guard.Length;

        public Stream Open()
        {
            return new View(this);
        }

        private int ReadAt(long position, Span<byte> buffer)
        {
            // A read that finds the stream changed fails here, also between the opening of a view and its reads.
            guard.Verify();
            lock (_gate)
            {
                inner.Position = position;
                return inner.Read(buffer);
            }
        }

        /// <summary>A seekable, read-only view with its own position. Disposing it leaves the caller's stream open.</summary>
        private sealed class View(LazyStream owner) : Stream
        {
            private long _position;
            private bool _closed;

            public override bool CanRead => !_closed;

            public override bool CanSeek => !_closed;

            public override bool CanWrite => false;

            public override long Length
            {
                get
                {
                    ObjectDisposedException.ThrowIf(_closed, this);
                    return owner.Length;
                }
            }

            public override long Position
            {
                get
                {
                    ObjectDisposedException.ThrowIf(_closed, this);
                    return _position;
                }

                set
                {
                    ObjectDisposedException.ThrowIf(_closed, this);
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
                ObjectDisposedException.ThrowIf(_closed, this);
                if (buffer.IsEmpty)
                {
                    return 0;
                }

                int read = owner.ReadAt(_position, buffer);
                _position += read;
                return read;
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                ObjectDisposedException.ThrowIf(_closed, this);
                long target = origin switch
                {
                    SeekOrigin.Begin => offset,
                    SeekOrigin.Current => _position + offset,
                    SeekOrigin.End => owner.Length + offset,
                    _ => throw new ArgumentOutOfRangeException(nameof(origin)),
                };
                if (target < 0)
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
                throw new NotSupportedException();
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                throw new NotSupportedException();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _closed = true;
                }

                base.Dispose(disposing);
            }
        }
    }
}
