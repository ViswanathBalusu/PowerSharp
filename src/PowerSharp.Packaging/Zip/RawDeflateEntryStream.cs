// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The decompressed bytes of one entry whose compressed bytes are the raw range of its data (FR-PKG-012): a <see cref="DeflateStream"/> over
/// the range, or the entry stream of a <see cref="ZipArchive"/> over the single-entry archive of a Deflate64 entry, with a failure of the
/// decompressor turned into the library's exception.
/// </summary>
/// <remarks>
/// <para>
/// The decompressors of the runtime report corrupt data as <see cref="InvalidDataException"/>. This wrapper reports PS0610 through the
/// diagnostics of the operation and throws <see cref="CorruptDocumentException"/> that names the part, as every failure of a read does
/// (FR-DIA-112, FR-PKG-527); the wrapper is faulted afterwards, so every later read throws the same exception without reporting again.
/// A chapter 6 code for corrupt compressed data does not exist, so PS0610 (<c>CorruptZipStructure</c>, "entry ranges are inconsistent") is the
/// nearest one (reported as a specification gap).
/// </para>
/// <para>
/// The wrapper owns the decompressor and, when given, a second resource that must outlive it (the <see cref="ZipArchive"/> of a Deflate64
/// entry); both are disposed with it, the decompressor first. It reads and allocates exactly what the decompressor does.
/// </para>
/// </remarks>
internal sealed class RawDeflateEntryStream : Stream
{
    private readonly Stream _decompressed;
    private readonly IDisposable? _owner;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly DiagnosticLocation _location;
    private bool _closed;
    private CorruptDocumentException? _failure;

    /// <summary>Initializes a wrapper.</summary>
    /// <param name="decompressed">The decompressor output; disposed with this stream.</param>
    /// <param name="owner">A resource that <paramref name="decompressed"/> reads through and that is disposed after it, or <see langword="null"/>.</param>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="location">The entry that is read, for the diagnostic and the exception.</param>
    public RawDeflateEntryStream(Stream decompressed, IDisposable? owner, DiagnosticsReporter diagnostics, DiagnosticLocation location)
    {
        _decompressed = decompressed;
        _owner = owner;
        _diagnostics = diagnostics;
        _location = location;
    }

    /// <summary>Creates the wrapper of a Deflate decompressor over the compressed bytes of a raw range.</summary>
    /// <param name="compressed">The compressed bytes; disposed with the result.</param>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="location">The entry that is read.</param>
    /// <returns>The stream of the decompressed bytes.</returns>
    public static RawDeflateEntryStream OverDeflate(Stream compressed, DiagnosticsReporter diagnostics, DiagnosticLocation location)
    {
        return new RawDeflateEntryStream(new DeflateStream(compressed, CompressionMode.Decompress, leaveOpen: false), null, diagnostics, location);
    }

    /// <inheritdoc />
    public override bool CanRead => !_closed;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException("The stream has no length.");

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException("The stream is not seekable.");
        set => throw new NotSupportedException("The stream is not seekable.");
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        ThrowIfFaulted();
        try
        {
            return _decompressed.Read(buffer);
        }
        catch (InvalidDataException exception)
        {
            Fail(exception);
            return 0;
        }
    }

    /// <inheritdoc />
    public override int ReadByte()
    {
        Span<byte> one = stackalloc byte[1];
        return Read(one) == 0 ? -1 : one[0];
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

#pragma warning disable RS0027 // The override keeps the optional token of Stream; the overload with an array has more parameters.
    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        ThrowIfFaulted();
        try
        {
            return await _decompressed.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException exception)
        {
            Fail(exception);
            return 0;
        }
    }
#pragma warning restore RS0027

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException("The stream is not seekable.");
    }

    /// <inheritdoc />
    public override void SetLength(long value)
    {
        throw new NotSupportedException("The stream is read-only.");
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("The stream is read-only.");
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_closed)
        {
            _closed = true;
            try
            {
                _decompressed.Dispose();
            }
            finally
            {
                _owner?.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private void ThrowIfFaulted()
    {
        if (_failure is not null)
        {
            ExceptionDispatchInfo.Throw(_failure);
        }
    }

    [DoesNotReturn]
    private void Fail(InvalidDataException inner)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.CorruptZipStructure;
        var exception = new CorruptDocumentException(descriptor.Code, "The compressed data of a ZIP entry is corrupt.", _location, inner);
        _failure = exception;
        _diagnostics.ReportAndThrow(descriptor, exception, _location);
    }
}
