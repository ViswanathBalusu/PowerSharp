// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

/// <summary>
/// The open file of a presentation that was loaded from a path (spec 01 section 6.5, D-155): a read-only view of the file that can move its content away, so that the
/// presentation can be saved over the file it was loaded from.
/// </summary>
/// <remarks>
/// <para>
/// With <see cref="SourceAccess.KeepOpen"/> the parts that the model does not hold are read from the file long after the load. Windows refuses to replace a file that is
/// open, so a save to the same path calls <see cref="Detach"/> after the new content is complete and before it takes the place of the old one: the content that was loaded
/// goes to the blob store of the presentation, in memory or in a temporary file as its options say, and the file is closed. The position and the length stay the same, so
/// whoever reads through this stream notices nothing.
/// </para>
/// <para>The stream is not thread-safe, like any stream; <see cref="PackageSource"/> serializes its reads. A save is a change of the presentation and is not concurrent with reads.</para>
/// </remarks>
internal sealed class SourceFileStream : Stream
{
    private readonly string _fullPath;
    private Stream _content;

    private SourceFileStream(string fullPath, Stream content)
    {
        _fullPath = fullPath;
        _content = content;
    }

    /// <summary>Gets a value indicating whether the file was closed and its content is read from the blob store.</summary>
    public bool IsDetached { get; private set; }

    /// <inheritdoc/>
    public override bool CanRead => _content.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => _content.CanSeek;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => _content.Length;

    /// <inheritdoc/>
    public override long Position
    {
        get => _content.Position;
        set => _content.Position = value;
    }

    /// <summary>Opens a file for reading; others may read it meanwhile, not write it.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The stream, which owns the file.</returns>
    /// <exception cref="IOException">The file cannot be opened.</exception>
    public static SourceFileStream Open(string path)
    {
        string fullPath = Path.GetFullPath(path);
        return new SourceFileStream(fullPath, new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read));
    }

    /// <summary>Tells whether the stream still holds the file at a path open.</summary>
    /// <param name="fullPath">The full path. It is compared ignoring case on Windows and macOS, whose file systems usually do; a different spelling through a link is not recognized.</param>
    /// <returns><see langword="true"/> when the file is this one and it is open.</returns>
    public bool Holds(string fullPath)
    {
        StringComparison comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return !IsDetached && string.Equals(_fullPath, fullPath, comparison);
    }

    /// <summary>Copies the content into a blob store and closes the file; nothing happens when that was done before.</summary>
    /// <param name="blobs">The blob store of the presentation, which outlives this stream.</param>
    /// <exception cref="PowerSharpException">The content fits neither the memory budget of the store nor a temporary file. The file stays open and the stream keeps working.</exception>
    public void Detach(BlobStore blobs)
    {
        ArgumentNullException.ThrowIfNull(blobs);
        if (IsDetached)
        {
            return;
        }

        long position = _content.Position;
        Stream copy;
        try
        {
            _content.Position = 0;
            copy = blobs.Get(blobs.Add(_content)).OpenRead();
        }
        finally
        {
            _content.Position = position;
        }

        copy.Position = position;
        _content.Dispose();
        _content = copy;
        IsDetached = true;
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        return _content.Read(buffer, offset, count);
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        return _content.Read(buffer);
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        return _content.Seek(offset, origin);
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override void SetLength(long value)
    {
        throw new NotSupportedException("The source of a presentation is read-only.");
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("The source of a presentation is read-only.");
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _content.Dispose();
        }

        base.Dispose(disposing);
    }
}
