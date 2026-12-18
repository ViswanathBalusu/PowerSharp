// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>
/// The decrypting transform of one encrypted entry: the seam where the cipher of the entry plugs into <see cref="OdfEntryDecryptor"/>
/// (FR-ODP-341, FR-ODP-345). The decryptor derives the key and hands the key and the vector of the entry to an
/// <see cref="OdfEntryCipherFactory"/>; the transform keeps the chaining state between calls, so that an entry is decrypted in chunks.
/// </summary>
/// <remarks>
/// A transform is used by one thread, for one entry, and is disposed with it; it clears its key material when it is disposed.
/// </remarks>
internal interface IOdfEntryCipher : IDisposable
{
    /// <summary>
    /// Gets the block size in bytes of a cipher whose plaintext ends with padding that its last byte counts (16 for AES in CBC mode), or zero for a
    /// cipher that keeps the length of the data (Blowfish in CFB mode). With padding, every call but the last of an entry gets a whole number of
    /// blocks, and the decryptor removes the padding itself.
    /// </summary>
    int PaddingBlockBytes { get; }

    /// <summary>Decrypts the next bytes of the entry; the chaining state moves on.</summary>
    /// <param name="ciphertext">The next bytes of the ciphertext, in order. Their number is a multiple of <see cref="PaddingBlockBytes"/> when that is not zero.</param>
    /// <param name="plaintext">Receives the plaintext; it is as long as <paramref name="ciphertext"/> and does not overlap it.</param>
    void Decrypt(ReadOnlySpan<byte> ciphertext, Span<byte> plaintext);
}

/// <summary>Creates the transform of an entry from its key and its initialisation vector; the transform copies both.</summary>
/// <param name="key">The derived key: 16 bytes for Blowfish, 32 for AES-256. The decryptor clears it after the call.</param>
/// <param name="initialisationVector">The vector of <c>manifest:initialisation-vector</c>: 8 bytes for Blowfish, 16 for AES.</param>
/// <returns>The transform, which the decryptor disposes.</returns>
internal delegate IOdfEntryCipher OdfEntryCipherFactory(ReadOnlySpan<byte> key, ReadOnlySpan<byte> initialisationVector);

/// <summary>AES-256 in cipher-block-chaining mode without padding: the padding is the business of the stream that holds back the last block (FR-ODP-343).</summary>
internal sealed class OdfAesCbcEntryCipher : IOdfEntryCipher
{
    private const int BlockBytes = 16;

    private readonly Aes _aes;
    private readonly byte[] _chain = new byte[BlockBytes];

    /// <summary>Initializes a new instance.</summary>
    /// <param name="key">The 32-byte key; it is copied into the cipher.</param>
    /// <param name="initialisationVector">The 16-byte vector.</param>
    /// <exception cref="ArgumentException">The vector is not 16 bytes long.</exception>
    /// <exception cref="CryptographicException">The key is not a valid AES key.</exception>
    internal OdfAesCbcEntryCipher(ReadOnlySpan<byte> key, ReadOnlySpan<byte> initialisationVector)
    {
        if (initialisationVector.Length != BlockBytes)
        {
            throw new ArgumentException("The initialisation vector of AES in CBC mode must be 16 bytes long.", nameof(initialisationVector));
        }

        _aes = Aes.Create();
        _aes.SetKey(key);
        initialisationVector.CopyTo(_chain);
    }

    /// <inheritdoc />
    public int PaddingBlockBytes => BlockBytes;

    /// <inheritdoc />
    public void Decrypt(ReadOnlySpan<byte> ciphertext, Span<byte> plaintext)
    {
        if (ciphertext.IsEmpty)
        {
            return;
        }

        // The vector of the next chunk is the last block of this one, which is read before the plaintext is written.
        Span<byte> next = stackalloc byte[BlockBytes];
        ciphertext[^BlockBytes..].CopyTo(next);
        _ = _aes.DecryptCbc(ciphertext, _chain, plaintext, PaddingMode.None);
        next.CopyTo(_chain);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _aes.Dispose();
        CryptographicOperations.ZeroMemory(_chain);
    }
}
