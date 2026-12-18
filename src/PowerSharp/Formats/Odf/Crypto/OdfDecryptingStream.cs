// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Security.Cryptography;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>
/// The plaintext of one encrypted entry as a forward-only stream (FR-ODP-343, FR-ODP-344): it reads the ciphertext in chunks, decrypts a chunk at
/// a time through an <see cref="IOdfEntryCipher"/>, removes the padding, and holds the first 1,024 bytes of the decrypted, still compressed data
/// back until their checksum has been compared with the one of the manifest.
/// </summary>
/// <remarks>
/// <para>
/// Padding is judged by its count byte only, as XML Encryption allows: the last byte of the last block says how many bytes to drop (1 to the
/// block size), and the bytes before it are not looked at. To know which block is the last one, a cipher with padding keeps its last decrypted
/// block back until more ciphertext shows up or the source ends.
/// </para>
/// <para>
/// The checksum covers the first 1,024 bytes of the plaintext without its padding, or the whole plaintext when that is shorter. Nothing is
/// handed on before the checksum is judged, so a wrong password never feeds garbage to the inflater. A mismatch, and also padding that cannot
/// be right while the checksum is still unjudged, is a mismatch of the checksum (<see cref="OdfEntryDecryptor"/> decides whether that is a wrong
/// password or a damaged entry); an entry without a checksum type is not judged at all. A ciphertext that ends inside a block, or that has no
/// block, is a damaged entry (PS3208) whatever the password. The key material in the buffers is cleared when the stream is disposed.
/// </para>
/// </remarks>
internal sealed class OdfDecryptingStream : Stream
{
    private readonly OdfEntryDecryptor _owner;
    private readonly Stream _source;
    private readonly IOdfEntryCipher _cipher;
    private readonly OdfEncryptionData _data;
    private readonly string _partName;
    private readonly int _chunk;
    private readonly int _holdBack;
    private readonly bool _verifyOnly;
    private readonly byte[] _ciphertext;
    private readonly byte[] _plaintext;
    private CancellationCheckpoint _checkpoint;
    private int _position;
    private int _end;
    private int _length;
    private bool _headDone;
    private bool _headMatched;
    private bool _badPadding;
    private bool _finished;
    private bool _closed;

    internal OdfDecryptingStream(
        OdfEntryDecryptor owner,
        Stream source,
        IOdfEntryCipher cipher,
        OdfEncryptionData data,
        string partName,
        OperationScope scope,
        int chunkBytes,
        bool verifyOnly)
    {
        _owner = owner;
        _source = source;
        _cipher = cipher;
        _data = data;
        _partName = partName;
        _chunk = chunkBytes;
        _holdBack = cipher.PaddingBlockBytes;
        _verifyOnly = verifyOnly;
        _ciphertext = new byte[chunkBytes];
        _plaintext = new byte[OdfEncryptionData.ChecksumCoverage + chunkBytes + _holdBack];
        _checkpoint = scope.CreateCheckpoint(1);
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

    /// <summary>
    /// Reads and decrypts as much of the entry as the checksum needs and compares the checksum, without throwing for a mismatch: the check of a
    /// candidate password (FR-ODP-343). An entry without a checksum type has nothing to compare and counts as a match.
    /// </summary>
    /// <returns><see langword="true"/> when the checksum matches or the entry has none.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The ciphertext has no block or ends inside one (PS3208).</exception>
    internal bool TryVerifyHead()
    {
        _ = Fill();
        return _headMatched;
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

        if (!Fill())
        {
            return 0;
        }

        int count = Math.Min(buffer.Length, _end - _position);
        _plaintext.AsSpan(_position, count).CopyTo(buffer);
        _position += count;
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
            CryptographicOperations.ZeroMemory(_plaintext);
            CryptographicOperations.ZeroMemory(_ciphertext);
            _cipher.Dispose();
            _source.Dispose();
        }

        base.Dispose(disposing);
    }

    // Makes plaintext available: false at the end of the entry. The plaintext of [_position, _end) is final: it is not padding and the
    // checksum has been judged.
    private bool Fill()
    {
        if (_position < _end)
        {
            return true;
        }

        if (_finished)
        {
            return false;
        }

        // What the last fill kept back (the last block of a padded cipher) moves to the front of the buffer.
        int held = _length - _end;
        if (held > 0)
        {
            _plaintext.AsSpan(_end, held).CopyTo(_plaintext);
        }

        _length = held;
        _position = 0;
        _end = 0;
        bool ended = false;
        while (true)
        {
            _checkpoint.Check();
            int read = _source.ReadAtLeast(_ciphertext.AsSpan(0, _chunk), _chunk, throwOnEndOfStream: false);
            if (read > 0)
            {
                if (_holdBack != 0 && read % _holdBack != 0)
                {
                    _owner.ThrowCorrupt(_partName, "The encrypted entry ends inside a block.");
                }

                _cipher.Decrypt(_ciphertext.AsSpan(0, read), _plaintext.AsSpan(_length, read));
                _length += read;
            }

            if (read < _chunk)
            {
                ended = true;
                break;
            }

            _end = _length - _holdBack;
            if (_headDone || _end >= OdfEncryptionData.ChecksumCoverage)
            {
                break;
            }
        }

        if (ended)
        {
            EndOfCiphertext();
        }

        if (!_headDone)
        {
            JudgeHead();
        }

        return _end > _position;
    }

    // The source is exhausted: the last block is the padded one. A padding byte that cannot be right is a wrong password as long as the
    // checksum is still to be judged, and damage afterwards.
    private void EndOfCiphertext()
    {
        _finished = true;
        if (_holdBack != 0)
        {
            if (_length < _holdBack)
            {
                _owner.ThrowCorrupt(_partName, "The encrypted entry has no data block.");
            }

            int padding = _plaintext[_length - 1];
            if (padding < 1 || padding > _holdBack)
            {
                if (_headDone)
                {
                    _owner.ThrowCorrupt(_partName, "The padding of the encrypted entry is not valid.");
                }

                _badPadding = true;
            }
            else
            {
                _length -= padding;
            }
        }

        _end = _length;
    }

    private void JudgeHead()
    {
        _headDone = true;
        if (_data.ChecksumKind == OdfChecksumKind.None)
        {
            // Nothing tells a wrong password from damage here; a check of a candidate password has nothing to compare and accepts it.
            if (_badPadding && !_verifyOnly)
            {
                _owner.ThrowCorrupt(_partName, "The padding of the encrypted entry is not valid.");
            }

            _headMatched = true;
            return;
        }

        _headMatched = !_badPadding && ChecksumMatches();
        if (_headMatched)
        {
            _owner.ConfirmPassword();
        }
        else if (!_verifyOnly)
        {
            _owner.ThrowChecksumMismatch(_partName);
        }
    }

    private bool ChecksumMatches()
    {
        int window = Math.Min(OdfEncryptionData.ChecksumCoverage, _end);
        ReadOnlySpan<byte> head = _plaintext.AsSpan(0, window);
        Span<byte> hash = stackalloc byte[32];
#pragma warning disable CA5350 // The sha1-1k and SHA1/1K checksum types of the ODF manifest are SHA-1 by definition; the checksum only tells a wrong password from a right one.
        int written = _data.ChecksumKind == OdfChecksumKind.Sha256First1K ? SHA256.HashData(head, hash) : SHA1.HashData(head, hash);
#pragma warning restore CA5350
        return CryptographicOperations.FixedTimeEquals(hash[..written], _data.Checksum.AsSpan());
    }
}
