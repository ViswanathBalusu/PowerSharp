// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.IO;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The compressed bytes of one ZIP entry, exactly as the archive stores them, with the method, the CRC-32 and the sizes that describe them:
/// what a writer needs to copy the entry into another archive without decompressing and recompressing it (FR-PKG-014, FR-PKG-067).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Data"/> is a bounded, read-only stream over the compressed range of the entry; it ends after <see cref="CompressedSize"/>
/// bytes and never reads outside the range. It has a position of its own, so it can be read while other entry streams of the same reader are
/// read on other threads. For method 0 (stored) the bytes are the data itself; for method 8 (Deflate) and 9 (Deflate64) they are the
/// compressed stream.
/// </para>
/// <para>
/// Nothing that is read from <see cref="Data"/> has been checked: the CRC-32 is of the <em>uncompressed</em> data and is only verified by
/// reading the entry through <c>OpenEntry</c>. <see cref="IsCrcVerified"/> tells whether the reader has already done that for this entry and
/// found the CRC-32 correct; a consumer that copies an entry whose CRC-32 is not verified verifies it once before it trusts the values (T06.01.08).
/// </para>
/// <para>
/// Disposing the entry disposes <see cref="Data"/>.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class RawZipEntry : IDisposable
{
    private readonly Action<RawZipEntry>? _onDisposed;
    private bool _disposed;

    internal RawZipEntry(
        string name,
        ushort method,
        uint crc32,
        long compressedSize,
        long uncompressedSize,
        bool isCrcVerified,
        Stream data,
        Action<RawZipEntry>? onDisposed)
    {
        Name = name;
        Method = method;
        Crc32 = crc32;
        CompressedSize = compressedSize;
        UncompressedSize = uncompressedSize;
        IsCrcVerified = isCrcVerified;
        Data = data;
        _onDisposed = onDisposed;
    }

    /// <summary>Gets the item name of the entry, as the archive spells it.</summary>
    public string Name { get; }

    /// <summary>Gets the compression method: 0 stored, 8 Deflate, 9 Deflate64.</summary>
    public ushort Method { get; }

    /// <summary>Gets the CRC-32 of the uncompressed data that the central directory declares.</summary>
    public uint Crc32 { get; }

    /// <summary>Gets the size of the compressed data in bytes, the length of <see cref="Data"/>.</summary>
    public long CompressedSize { get; }

    /// <summary>Gets the uncompressed size that the central directory declares.</summary>
    public long UncompressedSize { get; }

    /// <summary>
    /// Gets a value indicating whether the reader had already read this entry to its end through <c>OpenEntry</c> with CRC verification on, and
    /// the CRC-32 matched, when this object was created.
    /// </summary>
    public bool IsCrcVerified { get; }

    /// <summary>Gets the stream of the compressed bytes. It is owned by this object and disposed with it.</summary>
    public Stream Data { get; }

    /// <summary>Releases <see cref="Data"/> and its view of the source.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            Data.Dispose();
        }
        finally
        {
            _onDisposed?.Invoke(this);
        }
    }
}
