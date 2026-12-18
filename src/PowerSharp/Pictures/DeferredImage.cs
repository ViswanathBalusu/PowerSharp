// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Pictures;

/// <summary>
/// The content of a loaded image that nobody has read yet (spec 14 section 6.2.1, FR-IMG-051, spec 21 section 13 question 6): its size, which the package states,
/// and two functions of the loader, one that opens the content where it lies and one that makes its identity.
/// </summary>
/// <remarks>
/// An identity is the SHA-256 of all bytes, which a package does not state, so an image can have one only after its content was read once. The image collection and
/// the handles of the model therefore address an unread image through this object and ask for <see cref="Id"/> only when a caller needs it or when another image has
/// the same size. Both functions need the package of the load to be open; after <see cref="Id"/> was made, the content is in the blob store of the presentation.
/// The members are safe to use from several threads when the functions are.
/// </remarks>
internal sealed class DeferredImage
{
    private readonly Func<Stream> _open;
    private readonly Func<BlobId> _resolve;
    private volatile Resolved? _id;

    /// <summary>Initializes the content of one image part.</summary>
    /// <param name="length">The size of the content in bytes as the package states it.</param>
    /// <param name="open">Opens a new stream over the content, which may be forward only.</param>
    /// <param name="resolve">Puts the content in the blob store of the presentation and gives its identity; it is called again only when it failed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="open"/> or <paramref name="resolve"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    internal DeferredImage(long length, Func<Stream> open, Func<BlobId> resolve)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(resolve);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        Length = length;
        _open = open;
        _resolve = resolve;
    }

    /// <summary>Gets the size of the content in bytes.</summary>
    internal long Length { get; }

    /// <summary>Gets a value indicating whether the identity is known, and the content in the blob store.</summary>
    internal bool IsResolved => _id is not null;

    /// <summary>Gets the identity of the content, reading the content once when it is not known yet.</summary>
    /// <exception cref="CorruptDocumentException">The content cannot be read from the package (PS0610).</exception>
    /// <exception cref="ResourceLimitExceededException">The content does not fit a limit or the blob store.</exception>
    /// <exception cref="ObjectDisposedException">The package or the presentation has been disposed.</exception>
    internal BlobId Id => (_id ??= new Resolved(_resolve())).Id;

    /// <summary>Gets the identity of the content unless the content is damaged, which the package layer reports with PS0610; damaged content is the same as no other content.</summary>
    /// <param name="id">The identity, or <see langword="default"/>.</param>
    /// <returns><see langword="true"/> when the content has an identity.</returns>
    internal bool TryGetId(out BlobId id)
    {
        try
        {
            id = Id;
            return true;
        }
        catch (CorruptDocumentException)
        {
            id = default;
            return false;
        }
    }

    /// <summary>Opens the content where it lies in the package, without making the identity.</summary>
    /// <returns>A readable stream at the start of the content, which may be forward only; the caller disposes it.</returns>
    internal Stream OpenRead()
    {
        return _open();
    }

    private sealed record Resolved(BlobId Id);
}

/// <summary>
/// A seekable view over the first bytes of a forward-only stream, so that a header that is not read strictly from front to back can be read without its whole file
/// (FR-IMG-051). It keeps what it has read, up to a limit; a read beyond the limit gives no bytes and sets <see cref="IsExceeded"/>, which tells the caller that what it
/// found is not reliable.
/// </summary>
internal sealed class HeaderWindowStream : Stream
{
    private const int ReadAhead = 4096;

    private readonly Stream _source;
    private readonly int _limit;
    private byte[] _window = new byte[ReadAhead];
    private int _filled;
    private bool _ended;
    private long _position;

    /// <summary>Initializes the view.</summary>
    /// <param name="source">The stream, at the first byte of the content; disposing the view disposes it.</param>
    /// <param name="length">The size of the content in bytes.</param>
    /// <param name="limit">The largest number of bytes to keep.</param>
    internal HeaderWindowStream(Stream source, long length, int limit)
    {
        _source = source;
        _limit = limit;
        Length = length;
    }

    /// <summary>Gets a value indicating whether bytes beyond the limit were asked for.</summary>
    internal bool IsExceeded { get; private set; }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length { get; }

    public override long Position
    {
        get => _position;
        set
        {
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
        if (buffer.IsEmpty || _position >= Length)
        {
            return 0;
        }

        if (_position + buffer.Length > _limit && Length > _limit)
        {
            // Also a read that reaches over the limit, because its caller may take a short read for the end of the content.
            IsExceeded = true;
        }

        if (_position >= _limit)
        {
            return 0;
        }

        Fill((int)Math.Min(_limit, _position + buffer.Length));
        int available = _filled - (int)_position;
        if (available <= 0)
        {
            return 0;
        }

        int count = Math.Min(available, buffer.Length);
        _window.AsSpan((int)_position, count).CopyTo(buffer);
        _position += count;
        return count;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            _ => Length + offset,
        };
        return _position;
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
            _source.Dispose();
        }

        base.Dispose(disposing);
    }

    // Reads the source until the window holds the first bytes up to a position, or the source ends.
    private void Fill(int end)
    {
        while (_filled < end && !_ended)
        {
            if (_filled == _window.Length)
            {
                Array.Resize(ref _window, (int)Math.Min(_limit, (long)_window.Length * 2));
            }

            int read = _source.Read(_window, _filled, Math.Min(_window.Length - _filled, Math.Max(end - _filled, ReadAhead)));
            _ended = read <= 0;
            _filled += Math.Max(read, 0);
        }
    }
}
