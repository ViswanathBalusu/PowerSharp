// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using Microsoft.Win32.SafeHandles;

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// A blob that the store wrote to a temporary file. The file is opened with <see cref="FileOptions.DeleteOnClose"/>, which the
/// operating system honours (Windows deletes it when the last handle closes; .NET unlinks it when the handle is released on Unix), and
/// the store also deletes it explicitly through its <see cref="PowerSharp.Primitives.Operations.TemporaryFileRegistry"/>.
/// Readers use positioned reads on the one open handle, so they need no sharing mode and do not disturb each other.
/// </summary>
internal sealed class TemporaryFileBlobBacking : BlobBacking
{
    private readonly FileStream _file;
    private readonly SafeFileHandle _handle;

    public TemporaryFileBlobBacking(FileStream file, long length)
    {
        _file = file;
        _handle = file.SafeFileHandle;
        Length = length;
        Path = file.Name;
    }

    public override BlobBackingKind Kind => BlobBackingKind.TemporaryFile;

    public override long Length { get; }

    /// <summary>Gets the full path of the file.</summary>
    public string Path { get; }

    /// <summary>Reads bytes at a position of the file; returns 0 at its end.</summary>
    /// <exception cref="ObjectDisposedException">The backing was released.</exception>
    public int ReadAt(long position, Span<byte> buffer)
    {
        ThrowIfDisposed();
        return RandomAccess.Read(_handle, buffer, position);
    }

    protected override Stream OpenReadCore()
    {
        return new TemporaryFileReadStream(this);
    }

    protected override void Release()
    {
        _file.Dispose();
    }
}
