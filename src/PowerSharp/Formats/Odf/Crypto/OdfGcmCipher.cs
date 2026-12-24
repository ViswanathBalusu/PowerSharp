// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Security.Cryptography;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Security.Kdf;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>
/// AES-256 in Galois/counter mode for ODF package entries, with the Argon2id key derivation that producers pair with it (FR-ODP-347): the
/// layout of an encrypted entry, the derivation of its key under the limits of the operation, and the authenticated encryption itself through
/// <see cref="AesGcm"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout.</b> The 12-byte nonce is the <c>manifest:initialisation-vector</c> of the entry, as for the other ciphers, and is repeated at
/// the start of the data, as XML Encryption 1.1 section 5.2.4 lays an AES-GCM ciphertext out and LibreOffice writes and expects it. The stored bytes of
/// the entry are the nonce, the ciphertext of the raw-DEFLATE compressed file and the 16-byte authentication tag;
/// there is no associated data and no padding. The tag replaces the checksum of the manifest: an entry whose tag does not verify is a wrong
/// password until a password was confirmed, and damage afterwards (FR-ODP-343).
/// </para>
/// <para>
/// <b>Key.</b> The key of an entry is Argon2id (RFC 9106) of the start key (the SHA-256 or SHA-1 of the UTF-8 password, FR-ODP-342) with the salt
/// of the entry, the number of passes, the memory and the lanes of the manifest, and a tag of 32 bytes. Files whose manifest names PBKDF2 with
/// AES-GCM are read with PBKDF2 like the other ciphers. The memory of Argon2id is rented from the buffer pool of the operation, so it counts
/// against <see cref="ResourceLimits.MemoryBudgetBytes"/>, and the number of passes is checked against
/// <see cref="ResourceLimits.MaxEncryptionSpinCount"/>; <see cref="OdfEncryptionData.Check"/> has already refused parameters beyond
/// <see cref="MaxArgon2MemoryKiB"/> and <see cref="MaxArgon2Work"/>, whatever the limits say.
/// </para>
/// <para>
/// <b>Whole entries.</b> <see cref="AesGcm"/> verifies the tag over the whole ciphertext and has no streaming form, and plaintext must not be
/// released before its tag is verified, so an entry is read completely into a buffer of the operation's pool (bounded by
/// <see cref="ResourceLimits.MaxEntryUncompressedBytes"/> and the memory budget), decrypted and verified, and only then inflated. Every buffer
/// that held a key or plaintext is cleared when it is returned.
/// </para>
/// </remarks>
internal static class OdfGcmCipher
{
    /// <summary>The size of the nonce, the <c>manifest:initialisation-vector</c> of an AES-GCM entry: 12 bytes (96 bits, as XML Encryption 1.1 requires).</summary>
    internal const int NonceBytes = OdfEncryptionData.AesGcmIvLength;

    /// <summary>The size of the authentication tag that follows the ciphertext: 16 bytes (128 bits).</summary>
    internal const int TagBytes = 16;

    /// <summary>The size of the key: 32 bytes for AES-256.</summary>
    internal const int KeyBytes = OdfEncryptionData.Aes256KeyLength;

    /// <summary>
    /// The <c>manifest:key-derivation-name</c> of Argon2id that the writer uses: the name of LibreOffice, the producer and consumer of AES-GCM
    /// ODF packages, whose Argon2id parameters are <c>loext:argon2-iterations</c>, <c>loext:argon2-memory</c> and <c>loext:argon2-lanes</c>.
    /// </summary>
    internal const string Argon2idName = "urn:org:documentfoundation:names:experimental:office:manifest:argon2id";

    /// <summary>The largest Argon2id memory that a manifest may ask for, in kibibytes: 4 GiB. More is refused as damaged data.</summary>
    internal const int MaxArgon2MemoryKiB = 4 * 1024 * 1024;

    /// <summary>
    /// The largest work that a manifest may ask of Argon2id: the passes times the memory in kibibytes, which is the number of 1 KiB blocks that
    /// are computed (2^24, about 16 million blocks; the first recommended option of RFC 9106, 2 GiB in one pass, is 2^21).
    /// </summary>
    internal const long MaxArgon2Work = 1L << 24;

    /// <summary>
    /// The Argon2id parameters that the writer uses: 3 passes over 64 MiB in 4 lanes, the second recommended option of RFC 9106 section 4 and
    /// the parameters that LibreOffice writes.
    /// </summary>
    internal static readonly Argon2Parameters DefaultArgon2 = new(Iterations: 3, MemoryKiB: 64 * 1024, Lanes: 4);

    /// <summary>Gets a value indicating whether the platform implements AES-GCM; without it, AES-GCM entries are PS2336.</summary>
    internal static bool IsSupported => AesGcm.IsSupported;

    /// <summary>Encrypts the compressed bytes of an entry and appends the tag.</summary>
    /// <param name="key">The 32-byte key.</param>
    /// <param name="nonce">The 12-byte nonce.</param>
    /// <param name="plaintext">The raw-DEFLATE compressed bytes of the entry.</param>
    /// <param name="output">Receives the ciphertext and the tag: <paramref name="plaintext"/> plus 16 bytes long.</param>
    /// <exception cref="ArgumentException">A length is wrong.</exception>
    /// <exception cref="PlatformNotSupportedException">The platform has no AES-GCM.</exception>
    internal static void Seal(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, Span<byte> output)
    {
        RequireLengths(key, nonce);
        if (output.Length != plaintext.Length + TagBytes)
        {
            throw new ArgumentException("The output must be 16 bytes longer than the plaintext.", nameof(output));
        }

        using var aes = new AesGcm(key, TagBytes);
        aes.Encrypt(nonce, plaintext, output[..plaintext.Length], output[plaintext.Length..]);
    }

    /// <summary>Verifies the tag of an entry and decrypts it.</summary>
    /// <param name="key">The 32-byte key.</param>
    /// <param name="nonce">The 12-byte nonce.</param>
    /// <param name="payload">The stored bytes: the ciphertext and the 16-byte tag.</param>
    /// <param name="plaintext">Receives the compressed bytes: <paramref name="payload"/> minus 16 bytes long. It is cleared when the tag does not verify.</param>
    /// <returns><see langword="true"/> when the tag verifies; <see langword="false"/> for a wrong key or damaged data.</returns>
    /// <exception cref="ArgumentException">A length is wrong, or <paramref name="payload"/> is shorter than a tag.</exception>
    /// <exception cref="PlatformNotSupportedException">The platform has no AES-GCM.</exception>
    internal static bool TryOpen(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> payload, Span<byte> plaintext)
    {
        RequireLengths(key, nonce);
        if (payload.Length < TagBytes || plaintext.Length != payload.Length - TagBytes)
        {
            throw new ArgumentException("The plaintext must be 16 bytes shorter than the payload, which must hold at least the tag.", nameof(plaintext));
        }

        int length = payload.Length - TagBytes;
        using var aes = new AesGcm(key, TagBytes);
        try
        {
            aes.Decrypt(nonce, payload[..length], payload[length..], plaintext);
            return true;
        }
        catch (AuthenticationTagMismatchException)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            return false;
        }
    }

    /// <summary>
    /// Derives the key of an entry with Argon2id from a start key, with memory rented from the operation: the passes are checked against
    /// <see cref="ResourceLimits.MaxEncryptionSpinCount"/>, the memory is charged to <see cref="ResourceLimits.MemoryBudgetBytes"/>, and the
    /// derivation looks at the cancellation and the time budget of the operation after every slice.
    /// </summary>
    /// <param name="startKey">The start key (the hash of the password).</param>
    /// <param name="salt">The salt of the entry.</param>
    /// <param name="parameters">The parameters, already checked by <see cref="OdfEncryptionData.Check"/>.</param>
    /// <param name="key">Receives the key; 32 bytes.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="partName">The name of the entry, sanitized, for the location of a limit failure; <see langword="null"/> when the key serves the whole package.</param>
    /// <exception cref="ResourceLimitExceededException">The passes or the memory exceed a limit of the operation, or the time budget ran out (PS0511, PS0512).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void DeriveArgon2Key(ReadOnlySpan<byte> startKey, ReadOnlySpan<byte> salt, Argon2Parameters parameters, Span<byte> key, OperationScope scope, string? partName)
    {
        var location = new DiagnosticLocation(PartName: partName);
        _ = scope.Budget.Check(LimitIds.MaxEncryptionSpinCount, parameters.Iterations, location);
        using RentedBuffer<ulong> memory = scope.Buffers.Rent<ulong>(checked((int)parameters.MemoryWords), clearOnReturn: true);
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        Argon2id.DeriveKey(startKey, salt, parameters, key, memory.Span, checkpoint.Check);
    }

    /// <summary>
    /// Reads the stored bytes of an entry to their end into a buffer of the operation's pool: what AES-GCM decrypts in one piece. The size is
    /// bounded by <see cref="ResourceLimits.MaxEntryUncompressedBytes"/> (the stored size of an entry that the archive keeps uncompressed) and the
    /// memory budget.
    /// </summary>
    /// <param name="source">The stored bytes, read from their current position; the caller disposes the stream.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="partName">The name of the entry, sanitized.</param>
    /// <param name="length">Receives the number of bytes that were read: the first bytes of the result.</param>
    /// <returns>The bytes, which the caller disposes; the buffer is cleared when it is returned.</returns>
    /// <exception cref="ResourceLimitExceededException">The entry exceeds the entry limit or the memory budget (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static RentedBuffer<byte> ReadPayload(Stream source, OperationScope scope, string partName, out int length)
    {
        long limit = Math.Min(scope.Limits.MaxEntryUncompressedBytes, Array.MaxLength);
        var location = new DiagnosticLocation(PartName: partName);
        int capacity = 16 * 1024;
        if (source.CanSeek)
        {
            long remaining = Math.Max(0, source.Length - source.Position);
            if (remaining > limit)
            {
                scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEntryUncompressedBytes, scope.Limits.MaxEntryUncompressedBytes, remaining, location);
            }

            capacity = (int)remaining + 1;
        }

        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        RentedBuffer<byte> buffer = scope.Buffers.Rent<byte>(capacity, clearOnReturn: true);
        length = 0;
        try
        {
            while (true)
            {
                checkpoint.Check();
                if (length == buffer.Length)
                {
                    if (length >= limit)
                    {
                        scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEntryUncompressedBytes, scope.Limits.MaxEntryUncompressedBytes, length + 1L, location);
                    }

                    RentedBuffer<byte> grown = scope.Buffers.Rent<byte>((int)Math.Min(limit + 1, (long)length * 2), clearOnReturn: true);
                    buffer.Span.CopyTo(grown.Span);
                    buffer.Dispose();
                    buffer = grown;
                }

                int read = source.Read(buffer.Span[length..]);
                if (read == 0)
                {
                    break;
                }

                length += read;
                if (length > limit)
                {
                    scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEntryUncompressedBytes, scope.Limits.MaxEntryUncompressedBytes, length, location);
                }
            }

            return buffer;
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
    }

    private static void RequireLengths(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce)
    {
        if (key.Length != KeyBytes)
        {
            throw new ArgumentException("The key of AES-256-GCM must be 32 bytes long.", nameof(key));
        }

        if (nonce.Length != NonceBytes)
        {
            throw new ArgumentException("The nonce of AES-GCM must be 12 bytes long.", nameof(nonce));
        }
    }
}

/// <summary>
/// The verified plaintext of an AES-GCM entry (the still compressed bytes) as a forward-only stream that owns its buffer and clears it when it is
/// disposed (FR-ODP-350).
/// </summary>
internal sealed class OdfGcmPlaintextStream : Stream
{
    private readonly RentedBuffer<byte> _buffer;
    private readonly int _length;
    private int _position;
    private bool _closed;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="buffer">The buffer that holds the plaintext; the stream disposes it.</param>
    /// <param name="length">The length of the plaintext: the first bytes of <paramref name="buffer"/>.</param>
    internal OdfGcmPlaintextStream(RentedBuffer<byte> buffer, int length)
    {
        _buffer = buffer;
        _length = length;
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
        int count = Math.Min(buffer.Length, _length - _position);
        _buffer.Span.Slice(_position, count).CopyTo(buffer);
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
            CryptographicOperations.ZeroMemory(_buffer.Span);
            _buffer.Dispose();
        }

        base.Dispose(disposing);
    }
}
