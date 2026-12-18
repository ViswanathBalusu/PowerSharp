// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>
/// The last stage of an encrypted entry (FR-ODP-343): the inflated bytes, which the limits of the operation bound, checked against
/// <c>manifest:size</c> as they come. Data that does not inflate is a damaged entry (PS3208); an entry that inflates to more or fewer bytes than
/// the manifest says is damaged too. At the end of the data the rest of the ciphertext is read, so that its padding is judged even when the
/// compressed stream ended before the last byte.
/// </summary>
internal sealed class OdfInflatedEntryStream : Stream
{
    private readonly OdfEntryDecryptor _owner;
    private readonly Stream _inflated;
    private readonly Stream _decrypted;
    private readonly Stream[] _owned;
    private readonly long? _declaredSize;
    private readonly string _partName;
    private long _produced;
    private bool _ended;
    private bool _closed;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="owner">The decryptor that reports failures.</param>
    /// <param name="inflated">The bounded inflater; it is read from.</param>
    /// <param name="decrypted">The decrypting stream under the inflater, which is drained at the end.</param>
    /// <param name="owned">The streams to dispose with this one, outermost first.</param>
    /// <param name="declaredSize"><c>manifest:size</c>, or <see langword="null"/> when the manifest gives none.</param>
    /// <param name="partName">The name of the entry, for the diagnostics.</param>
    internal OdfInflatedEntryStream(OdfEntryDecryptor owner, Stream inflated, Stream decrypted, Stream[] owned, long? declaredSize, string partName)
    {
        _owner = owner;
        _inflated = inflated;
        _decrypted = decrypted;
        _owned = owned;
        _declaredSize = declaredSize;
        _partName = partName;
    }

    /// <summary>Gets the number of inflated bytes that reads returned so far.</summary>
    internal long BytesProduced => _produced;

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
        if (buffer.IsEmpty)
        {
            return 0;
        }

        int read = ReadInflated(buffer);
        if (read > 0)
        {
            _produced += read;
            if (_declaredSize is { } declared && _produced > declared)
            {
                _owner.ThrowCorrupt(_partName, "The entry inflates to more bytes than manifest:size says.");
            }

            return read;
        }

        if (!_ended)
        {
            _ended = true;
            DrainCiphertext();
            if (_declaredSize is { } expected && _produced != expected)
            {
                _owner.ThrowCorrupt(_partName, "The entry inflates to fewer bytes than manifest:size says.");
            }
        }

        return 0;
    }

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
            foreach (Stream stream in _owned)
            {
                stream.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private int ReadInflated(Span<byte> buffer)
    {
        try
        {
            return _inflated.Read(buffer);
        }
        catch (InvalidDataException)
        {
            // What the inflater does not accept: damaged data, or a plaintext that is none because the checksum was not there to say so.
            _owner.ThrowCorrupt(_partName, "The decrypted data of the entry is not a valid DEFLATE stream.");
            return 0;
        }
    }

    // The rest of the ciphertext is a few bytes at most (the inflater reads in blocks, and the padding follows the compressed stream).
    private void DrainCiphertext()
    {
        Span<byte> scratch = stackalloc byte[256];
        while (_decrypted.Read(scratch) > 0)
        {
        }
    }
}
