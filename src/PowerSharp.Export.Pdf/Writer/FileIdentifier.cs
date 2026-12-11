// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// The deterministic file identifier of unencrypted output (spec 27 FR-PDF-029, section 6.3): the MD5 digest of every byte written before
/// the cross-reference section, computed incrementally while the file is written, so the output never has to be read back or held in
/// memory and a non-seekable destination works (FR-PDF-038). Both entries of the trailer's <c>/ID</c> are this one digest, so identical
/// input gives an identical identifier and any change of content changes it (FR-PDF-007).
/// </summary>
/// <remarks>
/// <para>
/// Usage: wrap the destination with <see cref="CreateStream"/>, give the wrapper to the <see cref="CountingOutput"/>, write the document up
/// to the last object, and call <see cref="GetIdentifier(CountingOutput, Span{byte})"/> immediately before
/// <see cref="PdfFileStructure.WriteTrailer"/>, passing the result as the identifier. At that point the output's position is where the
/// cross-reference section starts, and the call checks that the digest has seen every byte up to it.
/// </para>
/// <para>
/// The digest comes from <see cref="IncrementalHash"/> where the platform has MD5 and from <see cref="ManagedMd5"/> where it throws
/// <see cref="PlatformNotSupportedException"/> (browser-wasm) or <see cref="CryptographicException"/> (a FIPS-enforcing host); both give the
/// same bytes. Encrypted output does not use this class: its identifier is fixed before the first object (FR-PDF-029, FR-PDF-375).
/// </para>
/// </remarks>
internal sealed class FileIdentifier : IDisposable
{
    private readonly IncrementalHash? _platform;
    private readonly ManagedMd5? _managed;
    private long _hashedLength;

    /// <summary>Creates an identifier over zero bytes, with the platform MD5 where there is one.</summary>
    public FileIdentifier()
        : this(forceManaged: false)
    {
    }

    /// <summary>Creates an identifier over zero bytes.</summary>
    /// <param name="forceManaged"><see langword="true"/> to use <see cref="ManagedMd5"/> even where the platform has MD5; tests use it to exercise the fallback.</param>
    internal FileIdentifier(bool forceManaged)
    {
        if (!forceManaged)
        {
            try
            {
                _platform = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            }
            catch (PlatformNotSupportedException)
            {
                // browser-wasm and similar hosts have no MD5 (FR-PDF-029); fall through to the managed digest.
            }
            catch (CryptographicException)
            {
                // A host that enforces FIPS refuses MD5; the identifier is not a security feature, so the managed digest is fine.
            }
        }

        if (_platform is null)
        {
            _managed = new ManagedMd5();
        }
    }

    /// <summary>Gets a value that tells whether the managed digest is in use because the platform has no MD5 (or because it was forced).</summary>
    public bool UsesManagedMd5 => _managed is not null;

    /// <summary>Gets the number of bytes the digest has seen so far.</summary>
    public long HashedLength => _hashedLength;

    /// <summary>
    /// Wraps a destination so that every byte written to it also feeds the digest. The wrapper is write-only and forward-only
    /// (<see cref="Stream.CanSeek"/> is <see langword="false"/>); it neither closes nor disposes the destination.
    /// </summary>
    /// <param name="destination">The real destination; it must be writable.</param>
    /// <returns>The stream to give to <see cref="CountingOutput"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is not writable.</exception>
    public Stream CreateStream(Stream destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("The destination stream must be writable.", nameof(destination));
        }

        return new HashingStream(this, destination);
    }

    /// <summary>Feeds bytes to the digest.</summary>
    /// <param name="data">The bytes.</param>
    /// <exception cref="ObjectDisposedException">The identifier is disposed.</exception>
    public void Append(ReadOnlySpan<byte> data)
    {
        if (_platform is not null)
        {
            _platform.AppendData(data);
        }
        else
        {
            ManagedMd5 managed = _managed ?? throw new ObjectDisposedException(nameof(FileIdentifier));
            managed.Append(data);
        }

        _hashedLength += data.Length;
    }

    /// <summary>Gets the digest of the bytes seen so far; more bytes can follow.</summary>
    /// <param name="destination">Receives <see cref="PdfFileStructure.FileIdentifierLength"/> bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than 16 bytes.</exception>
    /// <exception cref="ObjectDisposedException">The identifier is disposed.</exception>
    public void GetIdentifier(Span<byte> destination)
    {
        if (destination.Length < PdfFileStructure.FileIdentifierLength)
        {
            throw new ArgumentException("The file identifier needs 16 bytes.", nameof(destination));
        }

        if (_platform is not null)
        {
            _ = _platform.GetCurrentHash(destination);
        }
        else
        {
            (_managed ?? throw new ObjectDisposedException(nameof(FileIdentifier))).GetCurrentHash(destination);
        }
    }

    /// <summary>
    /// Flushes the output and returns the identifier of every byte before the cross-reference section, which must start at the output's
    /// current position. Call it directly before <see cref="PdfFileStructure.WriteTrailer"/>.
    /// </summary>
    /// <param name="output">The output whose destination came from <see cref="CreateStream"/>; nothing may have been written after the last object.</param>
    /// <param name="destination">Receives <see cref="PdfFileStructure.FileIdentifierLength"/> bytes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than 16 bytes.</exception>
    /// <exception cref="InvalidOperationException">The digest has not seen exactly the bytes the output has written, so the output does not write through this identifier's stream.</exception>
    public void GetIdentifier(CountingOutput output, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.Flush();
        if (output.Position != _hashedLength)
        {
            throw new InvalidOperationException(
                "The identifier has hashed " + _hashedLength.ToString(CultureInfo.InvariantCulture) + " bytes but the output has written " +
                output.Position.ToString(CultureInfo.InvariantCulture) + "; the output must write through the stream of CreateStream from its first byte.");
        }

        GetIdentifier(destination);
    }

    /// <summary>Releases the platform hash.</summary>
    public void Dispose()
    {
        _platform?.Dispose();
    }

    // The write-only pass-through stream: the destination gets the bytes first, then the digest, so a failed write is never hashed.
    private sealed class HashingStream(FileIdentifier owner, Stream inner) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException("The stream is not seekable.");

        public override long Position
        {
            get => throw new NotSupportedException("The stream is not seekable.");
            set => throw new NotSupportedException("The stream is not seekable.");
        }

        public override void Flush()
        {
            inner.Flush();
        }

        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            return inner.FlushAsync(cancellationToken);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException("The stream is not seekable.");
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException("The stream is not seekable.");
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            inner.Write(buffer);
            owner.Append(buffer);
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
            owner.Append(buffer.Span);
        }
    }
}
