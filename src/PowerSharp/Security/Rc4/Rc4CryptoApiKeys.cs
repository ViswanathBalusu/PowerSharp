// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Rc4;

/// <summary>
/// The key derivation and the password verifier of RC4 CryptoAPI encryption (spec 32 section 4.5, FR-SEC-071, FR-SEC-072, FR-SEC-232;
/// [MS-OFFCRYPTO] 2.3.5.2, 2.3.5.5 and 2.3.5.6).
/// </summary>
/// <remarks>
/// <para>
/// The password hash is <c>H0 = SHA-1(salt ‖ UTF-16LE(password))</c>. It is not iterated ([MS-OFFCRYPTO] 2.3.5.2: "the hash MUST NOT be iterated"; the
/// 50,000 iterations belong to standard encryption, 2.3.4.7). The key of a block is the first <c>KeySize</c> / 8 bytes of
/// <c>SHA-1(H0 ‖ LE32(block))</c>; a 40-bit key is extended with 88 zero bits to 128 bits, so it is 16 bytes long. One <c>H0</c> serves every block of a
/// document, which is why <see cref="DeriveBaseHash"/> and <see cref="DeriveKey(ReadOnlySpan{byte}, uint, int)"/> are separate: a persist-object
/// decryptor keeps <c>H0</c> and derives a key per persist identifier.
/// </para>
/// <para>
/// The password is accepted when one RC4 stream with the key of block 0 decrypts the encrypted verifier and then the encrypted verifier hash without
/// being reset, and the SHA-1 of the decrypted verifier equals the decrypted hash, compared in constant time. Every buffer that holds the password or a
/// hash or key derived from it is cleared before the method that made it returns (FR-SEC-232); the arrays that are returned belong to the caller.
/// </para>
/// </remarks>
internal static class Rc4CryptoApiKeys
{
    /// <summary>The size of a SHA-1 hash, which is also the size of <c>H0</c> and of the decrypted verifier hash.</summary>
    internal const int HashBytes = 20;

    /// <summary>The length in bytes of the key of a 40-bit session: the 5 bytes of the hash and 11 zero bytes ([MS-OFFCRYPTO] 2.3.5.2).</summary>
    internal const int ExtendedKeyBytes = 16;

    /// <summary>The key size in bits that is extended with zero bytes.</summary>
    internal const int ExtendedKeyBits = 40;

    /// <summary>
    /// Derives <c>H0</c>, the hash of the salt and the password that every block key is made from (FR-SEC-071).
    /// </summary>
    /// <param name="salt">The salt of the verifier.</param>
    /// <param name="password">The password as UTF-16 code units, without normalization (FR-SEC-005).</param>
    /// <returns>The 20-byte hash; the caller clears it.</returns>
    internal static byte[] DeriveBaseHash(ReadOnlySpan<byte> salt, ReadOnlySpan<char> password)
    {
        byte[] passwordBytes = new byte[password.Length * 2];
        Span<byte> digest = stackalloc byte[HashBytes];
        try
        {
            for (int i = 0; i < password.Length; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(passwordBytes.AsSpan(i * 2), password[i]);
            }

            using (var incremental = IncrementalHash.CreateHash(HashAlgorithmName.SHA1))
            {
                incremental.AppendData(salt);
                incremental.AppendData(passwordBytes);
                incremental.GetHashAndReset(digest);
            }

            return digest.ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            CryptographicOperations.ZeroMemory(digest);
        }
    }

    /// <summary>Gets the length in bytes of the RC4 key for a key size: <paramref name="keyBits"/> / 8, and 16 for 40 bits (FR-SEC-071).</summary>
    /// <param name="keyBits">The key size in bits: 40 to 128 in multiples of 8 (the 0 of a file is read as 40 before it gets here).</param>
    /// <returns>The length of the key in bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="keyBits"/> is not 40 to 128 in multiples of 8.</exception>
    internal static int KeyLength(int keyBits)
    {
        if (keyBits is < CryptSessionReader.DefaultKeyBits or > CryptSessionReader.MaxKeyBits || keyBits % 8 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(keyBits), "The key size must be 40 to 128 bits in multiples of 8.");
        }

        return keyBits == ExtendedKeyBits ? ExtendedKeyBytes : keyBits / 8;
    }

    /// <summary>
    /// Derives the RC4 key of a block: the first <paramref name="keyBits"/> / 8 bytes of SHA-1(<c>H0</c> ‖ LE32(block)), with a 40-bit key extended by
    /// zero bytes to 128 bits (FR-SEC-071).
    /// </summary>
    /// <param name="baseHash">The 20-byte <c>H0</c> that <see cref="DeriveBaseHash"/> returned.</param>
    /// <param name="block">The block number: 0 for the verifier, the persist identifier for a persist object.</param>
    /// <param name="keyBits">The key size in bits: 40 to 128 in multiples of 8.</param>
    /// <returns>The key; the caller clears it.</returns>
    /// <exception cref="ArgumentException"><paramref name="baseHash"/> is not 20 bytes long.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="keyBits"/> is not 40 to 128 in multiples of 8.</exception>
    internal static byte[] DeriveKey(ReadOnlySpan<byte> baseHash, uint block, int keyBits)
    {
        byte[] key = new byte[KeyLength(keyBits)];
        DeriveKey(baseHash, block, keyBits, key);
        return key;
    }

    /// <summary>Derives the RC4 key of a block into a buffer, so that a decryptor can re-key one cipher per persist object without allocating (FR-SEC-071).</summary>
    /// <param name="baseHash">The 20-byte <c>H0</c> that <see cref="DeriveBaseHash"/> returned.</param>
    /// <param name="block">The block number.</param>
    /// <param name="keyBits">The key size in bits: 40 to 128 in multiples of 8.</param>
    /// <param name="destination">Receives the key; it is exactly <see cref="KeyLength"/> bytes long, and the caller clears it.</param>
    /// <exception cref="ArgumentException"><paramref name="baseHash"/> is not 20 bytes long, or <paramref name="destination"/> is not <see cref="KeyLength"/> bytes long.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="keyBits"/> is not 40 to 128 in multiples of 8.</exception>
    internal static void DeriveKey(ReadOnlySpan<byte> baseHash, uint block, int keyBits, Span<byte> destination)
    {
        if (baseHash.Length != HashBytes)
        {
            throw new ArgumentException("The base hash must be 20 bytes long.", nameof(baseHash));
        }

        int length = KeyLength(keyBits);
        if (destination.Length != length)
        {
            throw new ArgumentException("The destination must be as long as the key.", nameof(destination));
        }

        Span<byte> input = stackalloc byte[HashBytes + sizeof(uint)];
        Span<byte> digest = stackalloc byte[HashBytes];
        try
        {
            baseHash.CopyTo(input);
            BinaryPrimitives.WriteUInt32LittleEndian(input[HashBytes..], block);
            Sha1(input, digest);
            destination.Clear();
            digest[..Math.Min(length, keyBits / 8)].CopyTo(destination);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(input);
            CryptographicOperations.ZeroMemory(digest);
        }
    }

    /// <summary>
    /// Checks a block-0 key against the verifier of the session: one RC4 stream decrypts the verifier and then its hash, and the SHA-1 of the verifier is
    /// compared with the decrypted hash in constant time (FR-SEC-072).
    /// </summary>
    /// <param name="session">The session that holds the encrypted verifier and the encrypted verifier hash.</param>
    /// <param name="key">The key of block 0 that <see cref="DeriveKey(ReadOnlySpan{byte}, uint, int)"/> returned.</param>
    /// <returns><see langword="true"/> when the key is the right one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="session"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty or longer than 256 bytes.</exception>
    internal static bool VerifyKey(CryptSessionInfo session, ReadOnlySpan<byte> key)
    {
        ArgumentNullException.ThrowIfNull(session);
        Span<byte> buffer = stackalloc byte[CryptSessionReader.VerifierSize + CryptSessionReader.VerifierHashSize];
        Span<byte> expected = stackalloc byte[HashBytes];
        try
        {
            session.EncryptedVerifier.AsSpan().CopyTo(buffer);
            session.EncryptedVerifierHash.AsSpan().CopyTo(buffer[CryptSessionReader.VerifierSize..]);
            using (var cipher = new Ciphers.Rc4(key))
            {
                cipher.Process(buffer);
            }

            Sha1(buffer[..CryptSessionReader.VerifierSize], expected);
            return CryptographicOperations.FixedTimeEquals(expected, buffer[CryptSessionReader.VerifierSize..]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            CryptographicOperations.ZeroMemory(expected);
        }
    }

    /// <summary>Verifies a password against the session and returns <c>H0</c>, from which every block key is derived (FR-SEC-071, FR-SEC-072).</summary>
    /// <param name="session">The session that was read from the <c>CryptSession10Container</c>.</param>
    /// <param name="password">The password as UTF-16 code units, without normalization (FR-SEC-005).</param>
    /// <returns>The 20-byte <c>H0</c>, which the caller clears, or <see langword="null"/> when the password is not the right one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="session"/> is <see langword="null"/>.</exception>
    internal static byte[]? TryUnlock(CryptSessionInfo session, ReadOnlySpan<char> password)
    {
        ArgumentNullException.ThrowIfNull(session);
        byte[] baseHash = DeriveBaseHash(session.Salt.AsSpan(), password);
        Span<byte> key = stackalloc byte[ExtendedKeyBytes];
        try
        {
            Span<byte> blockKey = key[..KeyLength(session.KeyBits)];
            DeriveKey(baseHash, 0, session.KeyBits, blockKey);
            if (VerifyKey(session, blockKey))
            {
                byte[] accepted = baseHash;
                baseHash = [];
                return accepted;
            }

            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(baseHash);
        }
    }

#pragma warning disable CA5350 // [MS-OFFCRYPTO] 2.3.5.2 fixes RC4 CryptoAPI to SHA-1; this is support for files that Office wrote and for writing them on request.
    private static void Sha1(ReadOnlySpan<byte> data, Span<byte> destination)
    {
        _ = SHA1.HashData(data, destination);
    }
#pragma warning restore CA5350
}

/// <summary>
/// The verifier of the password of an RC4 CryptoAPI encrypted PPT (FR-SEC-072): it implements <see cref="IPasswordVerifier"/> on top of
/// <see cref="Rc4CryptoApiKeys"/>, keeps the <c>H0</c> that the accepted password derives, so that the persist-object decryptor derives the key of each
/// persist identifier from it, and reports PS3201 when it is opened (FR-SEC-079).
/// </summary>
/// <remarks>
/// The session is read by <see cref="CryptSessionReader"/> from the <c>CryptSession10Container</c> persist object, which the PPT reader finds through the
/// user-edit chain, so the verifier is created by the decryptor that <c>PersistObjectStore</c> drives and not found from a bare stream. <c>H0</c> is
/// cleared when the next password is verified and when the verifier is disposed.
/// </remarks>
internal sealed class Rc4PasswordVerifier : IPasswordVerifier
{
    private readonly CryptSessionInfo _session;
    private byte[]? _baseHash;
    private bool _disposed;

    /// <summary>Initializes a verifier of the session of a PPT and reports PS3201 (legacy encryption without integrity).</summary>
    /// <param name="session">The session that <see cref="CryptSessionReader"/> read.</param>
    /// <param name="scope">The operation scope, which receives the PS3201 diagnostic.</param>
    /// <exception cref="ArgumentNullException"><paramref name="session"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    internal Rc4PasswordVerifier(CryptSessionInfo session, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(scope);
        _session = session;
        scope.Diagnostics.Report(DiagnosticDescriptors.WeakLegacyEncryptionReadOrWritten, new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName));
    }

    /// <summary>Gets the key size in bits of the session, with the 0 of the file read as 40.</summary>
    internal int KeyBits => _session.KeyBits;

    /// <summary>Gets a value that says whether <see cref="Verify"/> accepted a password and the verifier still holds its <c>H0</c>.</summary>
    internal bool IsUnlocked => _baseHash is not null;

    /// <summary>
    /// Derives the RC4 key of a block from the <c>H0</c> of the accepted password (FR-SEC-071, FR-SEC-074).
    /// </summary>
    /// <param name="block">The block number: the persist identifier of a persist object.</param>
    /// <param name="destination">Receives the key; it is <see cref="Rc4CryptoApiKeys.KeyLength"/> of <see cref="KeyBits"/> bytes long, and the caller clears it.</param>
    /// <exception cref="ObjectDisposedException">The verifier is disposed.</exception>
    /// <exception cref="InvalidOperationException">No password was accepted.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> has the wrong length.</exception>
    internal void DeriveKey(uint block, Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        byte[] baseHash = _baseHash ?? throw new InvalidOperationException("No password has been accepted.");
        Rc4CryptoApiKeys.DeriveKey(baseHash, block, _session.KeyBits, destination);
    }

    /// <inheritdoc/>
    public bool Verify(SecretValue password)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(password);
        ReadOnlySpan<char> characters = password.AsSpan();
        ClearBaseHash();
        _baseHash = Rc4CryptoApiKeys.TryUnlock(_session, characters);
        return _baseHash is not null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _disposed = true;
        ClearBaseHash();
    }

    private void ClearBaseHash()
    {
        if (_baseHash is { } hash)
        {
            CryptographicOperations.ZeroMemory(hash);
            _baseHash = null;
        }
    }
}
