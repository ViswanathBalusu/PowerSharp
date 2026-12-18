// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>
/// The ciphertext of one entry as a forward-only stream (FR-ODP-346): it reads the plaintext in chunks, compresses it with raw DEFLATE, pads
/// and encrypts the compressed bytes with AES-256 in cipher-block-chaining mode, and hands the ciphertext on. While it runs it counts the
/// plaintext (<see cref="PlainLength"/>, the <c>manifest:size</c>) and keeps the first 1,024 bytes of the compressed data, whose SHA-256 is the
/// checksum of the manifest (<see cref="Checksum"/>).
/// </summary>
/// <remarks>
/// <para>
/// The stream is the pull form of the pipeline on purpose: the blob store reads a source to its end and stores what it read, in memory or in a
/// temporary file, so an entry of any size is encrypted in chunks. The size and the checksum are known only when the stream has been read to its
/// end, which is when the manifest can be written (the manifest lists them before the entry is written to the archive).
/// </para>
/// <para>
/// The padding is PKCS#7: one to sixteen bytes, each holding the count, so that an entry whose compressed size is a multiple of 16 gets a whole
/// block of padding. The stream owns the source and the key material; <see cref="Dispose(bool)"/> clears every buffer that held plaintext,
/// compressed data or the chaining value, and disposes the cipher. The key that the caller passes is copied into the cipher, and the caller
/// clears its own copy.
/// </para>
/// </remarks>
internal sealed class OdfEncryptingStream : Stream
{
    /// <summary>The size of the chunks in which the plaintext is read: 16 KiB.</summary>
    internal const int ChunkBytes = 16 * 1024;

    private const int BlockBytes = 16;

    private readonly Stream _source;
    private readonly Aes _aes;
    private readonly byte[] _chain = new byte[BlockBytes];
    private readonly byte[] _input = new byte[ChunkBytes];
    private readonly byte[] _carry = new byte[BlockBytes];
    private readonly byte[] _head = new byte[OdfEncryptionData.ChecksumCoverage];
    private readonly MemoryStream _compressed = new(ChunkBytes + OdfEncryptionData.ChecksumCoverage);
    private readonly DeflateStream _deflate;
    private readonly OperationScope _scope;
    private readonly string _partName;
    private CancellationCheckpoint _checkpoint;
    private byte[] _work = new byte[ChunkBytes + (2 * BlockBytes)];
    private byte[] _output = new byte[ChunkBytes + (2 * BlockBytes)];
    private int _carryLength;
    private int _headLength;
    private int _outputPosition;
    private int _outputEnd;
    private long _plainLength;
    private byte[]? _checksum;
    private bool _finished;
    private bool _closed;

    /// <summary>Initializes a stream over the plaintext of an entry.</summary>
    /// <param name="source">The plaintext, read from its current position to its end; the stream disposes it.</param>
    /// <param name="key">The 32-byte key of the entry; it is copied into the cipher.</param>
    /// <param name="initialisationVector">The 16-byte vector of the entry.</param>
    /// <param name="compressionLevel">The level of raw DEFLATE, from 0 (stored blocks) to 9.</param>
    /// <param name="partName">The name of the entry, already sanitized, for the location of a failure.</param>
    /// <param name="scope">The operation scope: limits and cancellation.</param>
    /// <exception cref="ArgumentException">The vector is not 16 bytes long.</exception>
    /// <exception cref="CryptographicException">The key is not a valid AES key.</exception>
    internal OdfEncryptingStream(Stream source, ReadOnlySpan<byte> key, ReadOnlySpan<byte> initialisationVector, int compressionLevel, string partName, OperationScope scope)
    {
        if (initialisationVector.Length != BlockBytes)
        {
            throw new ArgumentException("The initialisation vector of AES in CBC mode must be 16 bytes long.", nameof(initialisationVector));
        }

        _source = source;
        _partName = partName;
        _scope = scope;
        _checkpoint = scope.CreateCheckpoint(1);
        _aes = Aes.Create();
        try
        {
            _aes.SetKey(key);
            initialisationVector.CopyTo(_chain);
            var options = new ZLibCompressionOptions { CompressionLevel = compressionLevel, CompressionStrategy = ZLibCompressionStrategy.Default };
            _deflate = new DeflateStream(_compressed, options, leaveOpen: true);
        }
        catch
        {
            _aes.Dispose();
            CryptographicOperations.ZeroMemory(_chain);
            throw;
        }
    }

    /// <summary>Gets the number of plaintext bytes that were read so far: the size of the entry once the stream has been read to its end.</summary>
    internal long PlainLength => _plainLength;

    /// <summary>Gets a value indicating whether the stream has produced all of the ciphertext, so that <see cref="Checksum"/> is final.</summary>
    internal bool IsFinished => _finished && _outputPosition == _outputEnd;

    /// <summary>
    /// Gets the SHA-256 of the first 1,024 bytes of the compressed data, or of all of it when it is shorter: the checksum of the manifest
    /// (FR-ODP-343, FR-ODP-346).
    /// </summary>
    /// <exception cref="InvalidOperationException">The compressed data has not been produced to its end yet.</exception>
    internal byte[] Checksum => _checksum ?? throw new InvalidOperationException("The checksum is known after the stream has been read to its end.");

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

        while (_outputPosition == _outputEnd)
        {
            if (_finished)
            {
                return 0;
            }

            Step();
        }

        int count = Math.Min(buffer.Length, _outputEnd - _outputPosition);
        _output.AsSpan(_outputPosition, count).CopyTo(buffer);
        _outputPosition += count;
        return count;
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
            _deflate.Dispose();
            _aes.Dispose();
            _source.Dispose();
            ClearCompressed();
            _compressed.Dispose();
            CryptographicOperations.ZeroMemory(_input);
            CryptographicOperations.ZeroMemory(_work);
            CryptographicOperations.ZeroMemory(_output);
            CryptographicOperations.ZeroMemory(_carry);
            CryptographicOperations.ZeroMemory(_chain);
            CryptographicOperations.ZeroMemory(_head);
        }

        base.Dispose(disposing);
    }

    // Reads one chunk of the plaintext and turns it into ciphertext, or finishes the entry when the plaintext is at its end.
    private void Step()
    {
        _checkpoint.Check();
        _outputPosition = 0;
        _outputEnd = 0;
        int read = _source.Read(_input, 0, ChunkBytes);
        if (read > 0)
        {
            _plainLength += read;
            long limit = _scope.Limits.MaxEntryUncompressedBytes;
            if (_plainLength > limit)
            {
                _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEntryUncompressedBytes, limit, _plainLength, new DiagnosticLocation(PartName: _partName));
            }

            _deflate.Write(_input, 0, read);
            Encrypt(final: false);
            return;
        }

        // The end of the compressed data (the last block of DEFLATE) is written by closing the compressor.
        _deflate.Dispose();
        Encrypt(final: true);
        _checksum = SHA256.HashData(_head.AsSpan(0, _headLength));
        _finished = true;
    }

    // Encrypts what the compressor has produced since the last call, together with the bytes that the last call kept back (fewer than a block).
    // The last call pads the data to a whole number of blocks.
    private void Encrypt(bool final)
    {
        ReadOnlySpan<byte> fresh = _compressed.GetBuffer().AsSpan(0, (int)_compressed.Length);
        if (_headLength < _head.Length)
        {
            int take = Math.Min(_head.Length - _headLength, fresh.Length);
            fresh[..take].CopyTo(_head.AsSpan(_headLength));
            _headLength += take;
        }

        int total = _carryLength + fresh.Length;
        EnsureCapacity(ref _work, total + BlockBytes);
        _carry.AsSpan(0, _carryLength).CopyTo(_work);
        fresh.CopyTo(_work.AsSpan(_carryLength));
        int encrypted;
        if (final)
        {
            int padding = BlockBytes - (total % BlockBytes);
            _work.AsSpan(total, padding).Fill((byte)padding);
            encrypted = total + padding;
            _carryLength = 0;
        }
        else
        {
            encrypted = total - (total % BlockBytes);
            _carryLength = total - encrypted;
            _work.AsSpan(encrypted, _carryLength).CopyTo(_carry);
        }

        ClearCompressed();
        if (encrypted == 0)
        {
            return;
        }

        EnsureCapacity(ref _output, encrypted);
        _ = _aes.EncryptCbc(_work.AsSpan(0, encrypted), _chain, _output.AsSpan(0, encrypted), PaddingMode.None);
        _output.AsSpan(encrypted - BlockBytes, BlockBytes).CopyTo(_chain);
        _outputPosition = 0;
        _outputEnd = encrypted;
    }

    private void ClearCompressed()
    {
        CryptographicOperations.ZeroMemory(_compressed.GetBuffer().AsSpan(0, (int)_compressed.Length));
        _compressed.SetLength(0);
    }

    private static void EnsureCapacity(ref byte[] array, int needed)
    {
        if (array.Length >= needed)
        {
            return;
        }

        byte[] grown = new byte[Math.Max(needed, array.Length * 2)];
        CryptographicOperations.ZeroMemory(array);
        array = grown;
    }
}
