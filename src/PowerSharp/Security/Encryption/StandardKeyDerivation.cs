// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// The key derivation and the password verifier of standard encryption (spec 32 section 4.3, FR-SEC-041, FR-SEC-042, FR-SEC-044, FR-SEC-232;
/// [MS-OFFCRYPTO] 2.3.4.7 and 2.3.4.9).
/// </summary>
/// <remarks>
/// <para>
/// The password is hashed with the salt of the verifier (SHA-1 of the salt and the UTF-16LE password), the hash is iterated 50,000 times with a
/// 32-bit little-endian iterator in front of it, and the final hash is the SHA-1 of the result and the block number 0. The key is the first
/// <c>KeySize</c> / 8 bytes of X1 ‖ X2, where X1 and X2 are the SHA-1 of the final hash XORed into 64 bytes of 0x36 and of 0x5C. The password is
/// accepted when the SHA-1 of the verifier, decrypted with AES in ECB mode, equals the first 20 bytes of the decrypted verifier hash, compared in
/// constant time.
/// </para>
/// <para>
/// The scheme is fixed to AES and SHA-1 (FR-SEC-040); any other <c>AlgID</c> or <c>AlgIDHash</c> is PS3207. Every buffer that holds the password or a
/// hash or key derived from it is cleared before the method that made it returns (FR-SEC-232); the arrays that are returned belong to the caller.
/// </para>
/// </remarks>
internal static class StandardKeyDerivation
{
    /// <summary>The number of hash iterations that standard encryption fixes ([MS-OFFCRYPTO] 2.3.4.7).</summary>
    internal const int IterationCount = 50_000;

    private const int HashBytes = 20;
    private const int XorBufferBytes = 64;
    private const byte InnerPad = 0x36;
    private const byte OuterPad = 0x5C;
    private const int CancellationMask = (1 << 12) - 1;

    /// <summary>
    /// Derives the final hash of a password for a block number: Hn after 50,000 iterations, then H(Hn ‖ LE32(block)) (FR-SEC-041; the block number is 0 for
    /// the key of the package).
    /// </summary>
    /// <param name="salt">The salt of the verifier.</param>
    /// <param name="password">The password as UTF-16 code units, without normalization (FR-SEC-005).</param>
    /// <param name="block">The block number.</param>
    /// <param name="scope">The operation scope; cancellation is observed while the hash is iterated.</param>
    /// <returns>The 20-byte hash; the caller clears it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static byte[] DeriveFinalHash(ReadOnlySpan<byte> salt, ReadOnlySpan<char> password, uint block, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        Span<byte> buffer = stackalloc byte[sizeof(uint) + HashBytes];
        Span<byte> digest = stackalloc byte[HashBytes];
        byte[] passwordBytes = new byte[password.Length * 2];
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

            digest.CopyTo(buffer[sizeof(uint)..]);
            for (uint i = 0; i < IterationCount; i++)
            {
                if ((i & CancellationMask) == 0)
                {
                    scope.Cancellation.ThrowIfCancellationRequested();
                }

                BinaryPrimitives.WriteUInt32LittleEndian(buffer, i);
                Sha1(buffer, digest);
                digest.CopyTo(buffer[sizeof(uint)..]);
            }

            // H(Hn ‖ block): the iterated hash first, then the block number, so the iterator slot is reused after the hash is moved.
            Span<byte> last = stackalloc byte[HashBytes + sizeof(uint)];
            try
            {
                buffer.Slice(sizeof(uint), HashBytes).CopyTo(last);
                BinaryPrimitives.WriteUInt32LittleEndian(last[HashBytes..], block);
                Sha1(last, digest);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(last);
            }

            return digest.ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            CryptographicOperations.ZeroMemory(buffer);
            CryptographicOperations.ZeroMemory(digest);
        }
    }

    /// <summary>
    /// Derives the key from the final hash with the X1/X2 construction: X1 = SHA-1(0x36 × 64 XOR hash), X2 = SHA-1(0x5C × 64 XOR hash), key = the first
    /// <paramref name="keyBits"/> / 8 bytes of X1 ‖ X2 (FR-SEC-041).
    /// </summary>
    /// <param name="finalHash">The 20-byte result of <see cref="DeriveFinalHash"/>.</param>
    /// <param name="keyBits">The key size in bits: 128, 192 or 256.</param>
    /// <returns>The key; the caller clears it.</returns>
    /// <exception cref="ArgumentException"><paramref name="finalHash"/> is not 20 bytes long.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="keyBits"/> is not 128, 192 or 256.</exception>
    internal static byte[] DeriveKey(ReadOnlySpan<byte> finalHash, int keyBits)
    {
        if (finalHash.Length != HashBytes)
        {
            throw new ArgumentException("The final hash must be 20 bytes long.", nameof(finalHash));
        }

        if (keyBits is not (128 or 192 or 256))
        {
            throw new ArgumentOutOfRangeException(nameof(keyBits), "The key size must be 128, 192 or 256 bits.");
        }

        Span<byte> inner = stackalloc byte[XorBufferBytes];
        Span<byte> outer = stackalloc byte[XorBufferBytes];
        Span<byte> x3 = stackalloc byte[2 * HashBytes];
        try
        {
            inner.Fill(InnerPad);
            outer.Fill(OuterPad);
            for (int i = 0; i < HashBytes; i++)
            {
                inner[i] ^= finalHash[i];
                outer[i] ^= finalHash[i];
            }

            Sha1(inner, x3[..HashBytes]);
            Sha1(outer, x3[HashBytes..]);
            return x3[..(keyBits / 8)].ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(inner);
            CryptographicOperations.ZeroMemory(outer);
            CryptographicOperations.ZeroMemory(x3);
        }
    }

    /// <summary>
    /// Checks a key against the verifier of the descriptor: decrypts the verifier and its hash with AES-ECB, and compares SHA-1(verifier) with the first
    /// 20 bytes of the decrypted hash in constant time (FR-SEC-042).
    /// </summary>
    /// <param name="info">The standard descriptor.</param>
    /// <param name="key">The key that <see cref="DeriveKey"/> returned.</param>
    /// <returns><see langword="true"/> when the key is the right one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> is <see langword="null"/>.</exception>
    internal static bool VerifyKey(StandardEncryptionInfo info, ReadOnlySpan<byte> key)
    {
        ArgumentNullException.ThrowIfNull(info);
        byte[]? verifier = null;
        byte[]? verifierHash = null;
        Span<byte> expected = stackalloc byte[HashBytes];
        try
        {
            using var aes = Aes.Create();
            aes.SetKey(key);
#pragma warning disable CA5358 // [MS-OFFCRYPTO] 2.3.4.9 verifies with AES in ECB mode; this is read-only support for files that Office wrote.
            verifier = aes.DecryptEcb(info.EncryptedVerifier.AsSpan(), PaddingMode.None);
            verifierHash = aes.DecryptEcb(info.EncryptedVerifierHash.AsSpan(), PaddingMode.None);
#pragma warning restore CA5358
            Sha1(verifier, expected);
            return CryptographicOperations.FixedTimeEquals(expected, verifierHash.AsSpan(0, HashBytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(expected);
            if (verifier is not null)
            {
                CryptographicOperations.ZeroMemory(verifier);
            }

            if (verifierHash is not null)
            {
                CryptographicOperations.ZeroMemory(verifierHash);
            }
        }
    }

    /// <summary>Verifies a password against the descriptor and returns the key of the package (FR-SEC-041, FR-SEC-042).</summary>
    /// <param name="info">The standard descriptor.</param>
    /// <param name="password">The password as UTF-16 code units, without normalization (FR-SEC-005).</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The key of the package, which the caller clears, or <see langword="null"/> when the password is not the right one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The cipher or the hash of the header is not AES or SHA-1 (PS3207).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static byte[]? TryUnlock(StandardEncryptionInfo info, ReadOnlySpan<char> password, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(scope);
        RequireSupported(info, scope);

        byte[] finalHash = DeriveFinalHash(info.Salt.AsSpan(), password, 0, scope);
        byte[]? key = null;
        try
        {
            key = DeriveKey(finalHash, info.KeySize);
            if (VerifyKey(info, key))
            {
                byte[] accepted = key;
                key = null;
                return accepted;
            }

            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(finalHash);
            if (key is not null)
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }
    }

    /// <summary>Rejects a header whose cipher is not AES or whose hash is not SHA-1 with PS3207 (FR-SEC-040).</summary>
    /// <param name="info">The standard descriptor.</param>
    /// <param name="scope">The operation scope, which reports the rejection.</param>
    /// <exception cref="UnsupportedFormatException">The scheme is not AES with SHA-1 (PS3207).</exception>
    internal static void RequireSupported(StandardEncryptionInfo info, OperationScope scope)
    {
        if (info.Cipher != EncryptionCipherAlgorithm.Aes)
        {
            throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm, "The cipher of the standard EncryptionHeader is not AES.", structural: false);
        }

        if (info.Hash != EncryptionHashAlgorithm.Sha1)
        {
            throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm, "The hash of the standard EncryptionHeader is not SHA-1.", structural: false);
        }
    }

#pragma warning disable CA5350 // [MS-OFFCRYPTO] 2.3.4.7 fixes standard encryption to SHA-1; this is read-only support for files that Office wrote.
    private static void Sha1(ReadOnlySpan<byte> data, Span<byte> destination)
    {
        _ = SHA1.HashData(data, destination);
    }
#pragma warning restore CA5350
}

/// <summary>
/// The verifier of the password of a standard-encrypted package (FR-SEC-042): it implements <see cref="IPasswordVerifier"/> on top of
/// <see cref="StandardKeyDerivation"/>, keeps the key of the package that the accepted password derives, and reports PS3201 when it is opened (FR-SEC-044).
/// </summary>
/// <remarks>The key is cleared when the next password is verified and when the verifier is disposed.</remarks>
internal sealed class StandardPasswordVerifier : IPasswordVerifier
{
    private readonly StandardEncryptionInfo _info;
    private readonly OperationScope _scope;
    private byte[]? _packageKey;
    private bool _disposed;

    /// <summary>Initializes a verifier of the standard descriptor of a package and reports PS3201 (legacy encryption without integrity).</summary>
    /// <param name="info">The descriptor.</param>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The descriptor does not use AES with SHA-1 (PS3207).</exception>
    internal StandardPasswordVerifier(StandardEncryptionInfo info, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(scope);
        StandardKeyDerivation.RequireSupported(info, scope);
        _info = info;
        _scope = scope;
        scope.Diagnostics.Report(DiagnosticDescriptors.WeakLegacyEncryptionReadOrWritten, new DiagnosticLocation(PartName: "EncryptionInfo"));
    }

    /// <summary>Gets the key of the package after <see cref="Verify"/> accepted a password, else an empty span; valid until the next call or <see cref="Dispose"/>.</summary>
    internal ReadOnlySpan<byte> PackageKey => _packageKey;

    /// <inheritdoc/>
    public bool Verify(SecretValue password)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(password);
        ReadOnlySpan<char> characters = password.AsSpan();
        ClearKey();
        _packageKey = StandardKeyDerivation.TryUnlock(_info, characters, _scope);
        return _packageKey is not null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _disposed = true;
        ClearKey();
    }

    private void ClearKey()
    {
        if (_packageKey is { } key)
        {
            CryptographicOperations.ZeroMemory(key);
            _packageKey = null;
        }
    }
}
