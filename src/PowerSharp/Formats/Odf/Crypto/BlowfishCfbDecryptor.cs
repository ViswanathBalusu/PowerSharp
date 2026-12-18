// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Ciphers;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>
/// Blowfish in cipher feedback mode with a full 8-byte feedback, the legacy cipher of ODF 1.0 and 1.1 (<c>Blowfish CFB</c>: OpenOffice.org 1 to 3 and
/// LibreOffice 3), as the transform that <see cref="OdfEntryDecryptor"/> puts under the inflater of a Blowfish entry (FR-ODP-341, FR-ODP-345).
/// </summary>
/// <remarks>
/// <para>
/// The key derivation is the decryptor's, and it is the same for every cipher of the format: the start key is the hash of the UTF-8 encoded password
/// (SHA-1 for Blowfish, FR-ODP-342) and the key is PBKDF2-HMAC-SHA1 of the start key, the salt and the iteration count of the entry (16 bytes for
/// Blowfish). <see cref="CreateFactory"/> gives it the factory that turns that key and the 8-byte initialisation vector of the entry into this
/// transform, and reports PS2335 (legacy Blowfish read) the first time it does so in an operation.
/// </para>
/// <para>
/// Cipher feedback mode with an 8-byte feedback is what the platform calls CFB64: the keystream block is the Blowfish encryption of the previous ciphertext
/// block (the initialisation vector for the first), and the plaintext is the ciphertext XOR the keystream. The output is as long as the input, with no
/// padding and no alignment to the block size, so <see cref="PaddingBlockBytes"/> is zero and the calls of an entry may have any lengths: the feedback is
/// kept between them. The transform cannot tell a right password from a wrong one; the checksum of the manifest does, which the decryptor checks.
/// Only decryption exists: no writer of the library produces Blowfish (FR-ODP-345).
/// </para>
/// <para>
/// The key is copied into the key schedule of the cipher and the initialisation vector into the feedback register; <see cref="Dispose"/> clears both
/// and the keystream. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class BlowfishCfbDecryptor : IOdfEntryCipher
{
    /// <summary>The size of the initialisation vector in bytes: one Blowfish block.</summary>
    internal const int IvLength = OdfEncryptionData.BlowfishIvLength;

    private const string DeduplicationKey = "legacyBlowfishEncryption";

    private readonly Blowfish _cipher;
    private readonly byte[] _register = new byte[Blowfish.BlockLength];
    private readonly byte[] _keystream = new byte[Blowfish.BlockLength];
    private int _offset;
    private bool _disposed;

    /// <summary>Initializes a decryptor with the key of an entry and its initialisation vector.</summary>
    /// <param name="key">The key, 1 to 56 bytes (16 for ODF); it is copied into the key schedule.</param>
    /// <param name="initialisationVector">The 8-byte initialisation vector; it is copied.</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty or longer than 56 bytes, or <paramref name="initialisationVector"/> is not 8 bytes long.</exception>
    internal BlowfishCfbDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> initialisationVector)
    {
        if (initialisationVector.Length != IvLength)
        {
            throw new ArgumentException("The initialisation vector of Blowfish CFB has 8 bytes.", nameof(initialisationVector));
        }

        _cipher = new Blowfish(key);
        initialisationVector.CopyTo(_register);
    }

    /// <inheritdoc/>
    public int PaddingBlockBytes => 0;

    /// <summary>
    /// Creates the factory that <see cref="OdfEntryDecryptor"/> takes for Blowfish entries: it reports PS2335 (legacy Blowfish read; de-duplicated, so
    /// once per operation however many entries are read) and returns the transform of the entry.
    /// </summary>
    /// <param name="scope">The operation scope that receives the diagnostic.</param>
    /// <returns>The factory; the transforms it creates are disposed by the decryptor.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    internal static OdfEntryCipherFactory CreateFactory(OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return (key, initialisationVector) =>
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.LegacyBlowfishEncryptionRead, deduplicationKey: DeduplicationKey);
            return new BlowfishCfbDecryptor(key, initialisationVector);
        };
    }

    /// <summary>
    /// Decrypts the next bytes of the entry; the first call starts at the first byte, and each call continues where the last one ended, whatever the
    /// lengths of the calls (the feedback is kept between calls).
    /// </summary>
    /// <param name="ciphertext">The next bytes of the ciphertext, of any number.</param>
    /// <param name="plaintext">Receives the plaintext; it is at least as long as <paramref name="ciphertext"/> and either does not overlap it or starts at the same place (in-place use is allowed).</param>
    /// <exception cref="ArgumentException"><paramref name="plaintext"/> is shorter than <paramref name="ciphertext"/>, or overlaps it at another place.</exception>
    /// <exception cref="ObjectDisposedException">The decryptor was disposed.</exception>
    public void Decrypt(ReadOnlySpan<byte> ciphertext, Span<byte> plaintext)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (plaintext.Length < ciphertext.Length)
        {
            throw new ArgumentException("The plaintext buffer is shorter than the ciphertext.", nameof(plaintext));
        }

        if (ciphertext.Overlaps(plaintext, out int elementOffset) && elementOffset != 0)
        {
            throw new ArgumentException("The plaintext buffer overlaps the ciphertext at another place.", nameof(plaintext));
        }

        byte[] register = _register;
        byte[] keystream = _keystream;
        int offset = _offset;
        for (int index = 0; index < ciphertext.Length; index++)
        {
            if (offset == 0)
            {
                _cipher.EncryptBlock(register, keystream);
            }

            // The ciphertext byte is read before the plaintext byte is written, which is what makes in-place decryption right.
            byte cipherByte = ciphertext[index];
            plaintext[index] = (byte)(cipherByte ^ keystream[offset]);
            register[offset] = cipherByte;
            offset = (offset + 1) & (Blowfish.BlockLength - 1);
        }

        _offset = offset;
    }

    /// <summary>Clears the key schedule, the feedback and the keystream; the decryptor is not used afterwards.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cipher.Dispose();
        CryptographicOperations.ZeroMemory(_register);
        CryptographicOperations.ZeroMemory(_keystream);
        _offset = 0;
    }
}
