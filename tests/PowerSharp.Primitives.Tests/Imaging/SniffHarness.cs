// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Primitives.Tests;

/// <summary>A read-only stream over a buffer that counts the bytes read and can pretend not to seek.</summary>
internal sealed class ReadCountingStream : Stream
{
    private readonly MemoryStream _inner;
    private readonly bool _seekable;

    internal ReadCountingStream(byte[] data, bool seekable)
    {
        _inner = new MemoryStream(data, writable: false);
        _seekable = seekable;
    }

    /// <summary>Gets the number of bytes returned by <see cref="Read(byte[], int, int)"/> so far.</summary>
    internal long BytesRead { get; private set; }

    /// <summary>Gets the highest stream position reached by a read.</summary>
    internal long FurthestPosition { get; private set; }

    public override bool CanRead => true;

    public override bool CanSeek => _seekable;

    public override bool CanWrite => false;

    public override long Length => _seekable ? _inner.Length : throw new NotSupportedException();

    public override long Position
    {
        get => _seekable ? _inner.Position : throw new NotSupportedException();

        set
        {
            if (!_seekable)
            {
                throw new NotSupportedException();
            }

            _inner.Position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int read = _inner.Read(buffer, offset, count);
        BytesRead += read;
        FurthestPosition = Math.Max(FurthestPosition, _inner.Position);
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        return _seekable ? _inner.Seek(offset, origin) : throw new NotSupportedException();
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
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Runs the three entry points of the sniffer on the same bytes.</summary>
internal static class SniffHarness
{
    /// <summary>Identifies from a span; null when the sniffer says no.</summary>
    internal static ImageInfo? Span(byte[] data, SniffOptions? options = null)
    {
        return ImageSniffer.TryIdentifyWithOptions(data, out ImageInfo? info, options) ? info : null;
    }

    /// <summary>Identifies from a stream that seeks (or does not); null when the sniffer says no.</summary>
    internal static ImageInfo? Stream(byte[] data, bool seekable, SniffOptions? options = null)
    {
        using ReadCountingStream stream = new(data, seekable);
        return ImageSniffer.TryIdentify(stream, out ImageInfo? info, options) ? info : null;
    }

    /// <summary>
    /// Identifies from a span and from a seekable stream, asserts that both agree, and returns the result; the non-seekable stream
    /// must agree as well unless <paramref name="streamMayDiffer"/> is set (it cannot reach data behind skipped bytes).
    /// </summary>
    internal static ImageInfo? Identify(byte[] data, SniffOptions? options = null, bool streamMayDiffer = false)
    {
        ImageInfo? fromSpan = Span(data, options);
        Assert.AreEqual(fromSpan, Stream(data, seekable: true, options), "seekable stream differs from span");
        if (!streamMayDiffer)
        {
            Assert.AreEqual(fromSpan, Stream(data, seekable: false, options), "non-seekable stream differs from span");
        }

        return fromSpan;
    }

    /// <summary>Like <see cref="Identify"/> but the sniffer must succeed.</summary>
    internal static ImageInfo Read(byte[] data, SniffOptions? options = null, bool streamMayDiffer = false)
    {
        ImageInfo? info = Identify(data, options, streamMayDiffer);
        Assert.IsNotNull(info, "TryIdentify returned false");
        return info;
    }
}
