// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// A write-only, forward-only pass-through stream that keeps the SHA-256 digest of every byte written through it (spec 27 FR-PDF-286): the
/// content digest that an export extension reads covers the bytes written so far. The destination gets the bytes first, then the digest, so
/// a failed write is never hashed. The stream neither closes nor disposes the destination.
/// </summary>
internal sealed class RunningSha256Stream : Stream
{
    /// <summary>The length of the digest, in bytes.</summary>
    public const int DigestLength = 32;

    private readonly Stream _inner;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private long _hashedLength;

    /// <summary>Creates the stream over a destination.</summary>
    /// <param name="inner">The destination; it must be writable.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="inner"/> is not writable.</exception>
    public RunningSha256Stream(Stream inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        if (!inner.CanWrite)
        {
            throw new ArgumentException("The destination stream must be writable.", nameof(inner));
        }

        _inner = inner;
    }

    /// <summary>Gets the number of bytes the digest has seen.</summary>
    public long HashedLength => _hashedLength;

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException("The stream is not seekable.");

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException("The stream is not seekable.");
        set => throw new NotSupportedException("The stream is not seekable.");
    }

    /// <summary>Gets the digest of the bytes seen so far; more bytes can follow.</summary>
    /// <param name="destination">Receives <see cref="DigestLength"/> bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than 32 bytes.</exception>
    public void GetDigest(Span<byte> destination)
    {
        if (destination.Length < DigestLength)
        {
            throw new ArgumentException("The digest needs 32 bytes.", nameof(destination));
        }

        _ = _hash.GetCurrentHash(destination);
    }

    /// <inheritdoc/>
    public override void Flush()
    {
        _inner.Flush();
    }

    /// <inheritdoc/>
    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        return _inner.FlushAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException("The stream is not seekable.");
    }

    /// <inheritdoc/>
    public override void SetLength(long value)
    {
        throw new NotSupportedException("The stream is not seekable.");
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        Write(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        _inner.Write(buffer);
        _hash.AppendData(buffer);
        _hashedLength += buffer.Length;
    }

    /// <inheritdoc/>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        _hash.AppendData(buffer.Span);
        _hashedLength += buffer.Length;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hash.Dispose();
        }

        base.Dispose(disposing);
    }
}
