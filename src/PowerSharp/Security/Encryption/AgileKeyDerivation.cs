// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// The key derivation and the password verifier of agile encryption (spec 32 section 4.2 and section 6.1, FR-SEC-023, FR-SEC-024, FR-SEC-025,
/// FR-SEC-232; [MS-OFFCRYPTO] 2.3.4.11 and 2.3.4.13).
/// </summary>
/// <remarks>
/// <para>
/// The password is hashed with the salt of the password key encryptor, the hash is iterated <c>spinCount</c> times with a 32-bit little-endian
/// iterator in front of it, and a key for one purpose is the hash of the iterated hash and a block key, cut to <c>keyBits</c> / 8 bytes or padded
/// to it with 0x36. The password is accepted when the hash of the decrypted verifier input equals the decrypted verifier hash, compared in constant
/// time; the key of the package is then the decrypted <c>encryptedKeyValue</c> cut to the key size of <c>keyData</c>.
/// </para>
/// <para>
/// Every buffer that holds the password, a hash derived from it, a key or a decrypted value is cleared before the method that made it returns
/// (FR-SEC-232). The returned arrays belong to the caller, who clears them. This class decrypts only AES with CBC or CFB chaining and hashes SHA-1,
/// SHA-256, SHA-384 and SHA-512 (FR-SEC-021): anything else is PS3207, which the algorithm matrix of T32.01.06 extends to 3DES. The spin count is
/// checked against the <c>MaxEncryptionSpinCount</c> limit before the first hash (FR-SEC-230), and cancellation is observed while it iterates.
/// </para>
/// </remarks>
internal static class AgileKeyDerivation
{
    /// <summary>The longest hash that is supported (SHA-512) in bytes.</summary>
    internal const int MaxHashBytes = 64;

    private const string EncryptionInfoPartName = "EncryptionInfo";
    private const byte PaddingByte = 0x36;
    private const int CancellationMask = (1 << 14) - 1;
    private const int CfbFeedbackBits = 8;

    /// <summary>Gets the block key of <c>encryptedVerifierHashInput</c>: 0xFEA7D2763B4B9E79 (FR-SEC-024).</summary>
    internal static ReadOnlySpan<byte> VerifierHashInputBlockKey => [0xFE, 0xA7, 0xD2, 0x76, 0x3B, 0x4B, 0x9E, 0x79];

    /// <summary>Gets the block key of <c>encryptedVerifierHashValue</c>: 0xD7AA0F6D3061344E (FR-SEC-024).</summary>
    internal static ReadOnlySpan<byte> VerifierHashValueBlockKey => [0xD7, 0xAA, 0x0F, 0x6D, 0x30, 0x61, 0x34, 0x4E];

    /// <summary>Gets the block key of <c>encryptedKeyValue</c>: 0x146E0BE7ABACD0D6 (FR-SEC-025).</summary>
    internal static ReadOnlySpan<byte> KeyValueBlockKey => [0x14, 0x6E, 0x0B, 0xE7, 0xAB, 0xAC, 0xD0, 0xD6];

    /// <summary>
    /// Derives the iterated hash of a password: H0 = H(salt ‖ UTF-16LE password), then Hn = H(iterator ‖ Hn-1) for <c>spinCount</c> iterations
    /// with the iterator counting from 0 as a 32-bit little-endian value (FR-SEC-023).
    /// </summary>
    /// <param name="encryptor">The password key encryptor: salt, hash and spin count.</param>
    /// <param name="password">The password as UTF-16 code units, without normalization (FR-SEC-005).</param>
    /// <param name="scope">The operation scope: the spin-count limit, diagnostics and cancellation.</param>
    /// <returns>The hash, of the hash size of the encryptor; the caller clears it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="encryptor"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The hash is not SHA-1, SHA-256, SHA-384 or SHA-512 (PS3207).</exception>
    /// <exception cref="ResourceLimitExceededException">The spin count is above <see cref="ResourceLimits.MaxEncryptionSpinCount"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static byte[] DeriveIteratedHash(AgilePasswordKeyEncryptor encryptor, ReadOnlySpan<char> password, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(encryptor);
        ArgumentNullException.ThrowIfNull(scope);
        AgileCipherParameters parameters = encryptor.Parameters;
        RequireSupportedHash(parameters.Hash, scope);
        long limit = scope.Limits.MaxEncryptionSpinCount;
        if (encryptor.SpinCount > limit)
        {
            scope.Diagnostics.ThrowLimitExceeded(
                LimitIds.MaxEncryptionSpinCount,
                limit,
                encryptor.SpinCount,
                new DiagnosticLocation(PartName: EncryptionInfoPartName));
        }

        int size = parameters.HashSize;
        Span<byte> buffer = stackalloc byte[sizeof(uint) + MaxHashBytes];
        Span<byte> digest = stackalloc byte[MaxHashBytes];
        byte[] passwordBytes = new byte[password.Length * 2];
        try
        {
            for (int i = 0; i < password.Length; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(passwordBytes.AsSpan(i * 2), password[i]);
            }

            using (var incremental = IncrementalHash.CreateHash(NameOf(parameters.Hash)))
            {
                incremental.AppendData(parameters.Salt.AsSpan());
                incremental.AppendData(passwordBytes);
                incremental.GetHashAndReset(digest);
            }

            digest[..size].CopyTo(buffer[sizeof(uint)..]);
            for (uint i = 0; i < encryptor.SpinCount; i++)
            {
                if ((i & CancellationMask) == 0)
                {
                    scope.Cancellation.ThrowIfCancellationRequested();
                }

                BinaryPrimitives.WriteUInt32LittleEndian(buffer, i);
                HashData(parameters.Hash, buffer[..(sizeof(uint) + size)], digest);
                digest[..size].CopyTo(buffer[sizeof(uint)..]);
            }

            return buffer.Slice(sizeof(uint), size).ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            CryptographicOperations.ZeroMemory(buffer);
            CryptographicOperations.ZeroMemory(digest);
        }
    }

    /// <summary>
    /// Derives the key for one purpose: H(iterated hash ‖ block key), cut to <paramref name="keyBytes"/> or padded with 0x36 up to it (FR-SEC-023).
    /// </summary>
    /// <param name="iteratedHash">The result of <see cref="DeriveIteratedHash"/>.</param>
    /// <param name="blockKey">The block key of the purpose.</param>
    /// <param name="hash">The hash algorithm; one of SHA-1, SHA-256, SHA-384 and SHA-512.</param>
    /// <param name="keyBytes">The key size in bytes: <c>keyBits</c> / 8.</param>
    /// <returns>The key; the caller clears it.</returns>
    /// <exception cref="ArgumentException">The hash is not supported or a size is out of range.</exception>
    internal static byte[] DeriveKey(ReadOnlySpan<byte> iteratedHash, ReadOnlySpan<byte> blockKey, EncryptionHashAlgorithm hash, int keyBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(keyBytes, 1);
        if (iteratedHash.Length > MaxHashBytes || blockKey.Length > MaxHashBytes)
        {
            throw new ArgumentException("The hash and the block key must not be longer than 64 bytes.", nameof(iteratedHash));
        }

        Span<byte> buffer = stackalloc byte[iteratedHash.Length + blockKey.Length];
        Span<byte> digest = stackalloc byte[MaxHashBytes];
        try
        {
            iteratedHash.CopyTo(buffer);
            blockKey.CopyTo(buffer[iteratedHash.Length..]);
            int written = HashData(hash, buffer, digest);
            return Fit(digest[..written], keyBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            CryptographicOperations.ZeroMemory(digest);
        }
    }

    /// <summary>Cuts a value to <paramref name="size"/> bytes or pads it with 0x36 up to <paramref name="size"/> (FR-SEC-023, the initialization vector of the key encryptor).</summary>
    /// <param name="value">The value.</param>
    /// <param name="size">The size of the result in bytes.</param>
    /// <returns>A new array of <paramref name="size"/> bytes.</returns>
    internal static byte[] Fit(ReadOnlySpan<byte> value, int size)
    {
        byte[] result = new byte[size];
        if (value.Length >= size)
        {
            value[..size].CopyTo(result);
        }
        else
        {
            value.CopyTo(result);
            result.AsSpan(value.Length).Fill(PaddingByte);
        }

        return result;
    }

    /// <summary>
    /// Verifies a password against the key encryptor and returns the key of the package (FR-SEC-024, FR-SEC-025). The verifier is decrypted
    /// with the keys of its block keys and the salt of the key encryptor as the initialization vector, and compared in constant time.
    /// </summary>
    /// <param name="info">The agile descriptor; its password key encryptor and the key size of its <c>keyData</c> are used.</param>
    /// <param name="password">The password as UTF-16 code units, without normalization (FR-SEC-005).</param>
    /// <param name="scope">The operation scope: the spin-count limit, diagnostics and cancellation.</param>
    /// <returns>The key of the package, which the caller clears, or <see langword="null"/> when the password is not the right one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The descriptor has no password key encryptor, or its cipher, chaining or hash is not supported (PS3207).</exception>
    /// <exception cref="CorruptDocumentException"><c>encryptedKeyValue</c> is shorter than the key of the package (PS3208).</exception>
    /// <exception cref="ResourceLimitExceededException">The spin count is above the limit.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static byte[]? TryUnlock(AgileEncryptionInfo info, ReadOnlySpan<char> password, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(scope);
        AgilePasswordKeyEncryptor encryptor = RequirePasswordEncryptor(info, scope);
        AgileCipherParameters parameters = encryptor.Parameters;
        RequireSupportedCipher(parameters, scope);

        byte[] iteratedHash = DeriveIteratedHash(encryptor, password, scope);
        byte[]? iv = null;
        byte[]? verifierInput = null;
        byte[]? verifierHash = null;
        byte[]? keyValue = null;
        try
        {
            iv = Fit(parameters.Salt.AsSpan(), parameters.BlockSize);
            verifierInput = DecryptValue(iteratedHash, VerifierHashInputBlockKey, parameters, iv, encryptor.EncryptedVerifierHashInput.AsSpan());
            verifierHash = DecryptValue(iteratedHash, VerifierHashValueBlockKey, parameters, iv, encryptor.EncryptedVerifierHashValue.AsSpan());

            // The verifier input is the first saltSize bytes of the plaintext, and the hash the first hashSize bytes (the rest is padding).
            Span<byte> expected = stackalloc byte[MaxHashBytes];
            try
            {
                int written = HashData(parameters.Hash, verifierInput.AsSpan(0, parameters.SaltSize), expected);
                if (!CryptographicOperations.FixedTimeEquals(expected[..written], verifierHash.AsSpan(0, written)))
                {
                    return null;
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(expected);
            }

            int packageKeyBytes = info.KeyData.KeyBits / 8;
            keyValue = DecryptValue(iteratedHash, KeyValueBlockKey, parameters, iv, encryptor.EncryptedKeyValue.AsSpan());
            if (keyValue.Length < packageKeyBytes)
            {
                throw Fail(scope, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, "The encryptedKeyValue is shorter than the key size of keyData.", structural: true);
            }

            return keyValue.AsSpan(0, packageKeyBytes).ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(iteratedHash);
            Clear(iv);
            Clear(verifierInput);
            Clear(verifierHash);
            Clear(keyValue);
        }
    }

    /// <summary>
    /// Returns the password key encryptor of a descriptor, or rejects the descriptor: a package with only certificate or unknown key encryptors cannot be opened
    /// with a password (FR-SEC-030, FR-SEC-031).
    /// </summary>
    /// <param name="info">The agile descriptor.</param>
    /// <param name="scope">The operation scope, which reports the rejection.</param>
    /// <returns>The password key encryptor.</returns>
    /// <exception cref="UnsupportedFormatException">The descriptor has key encryptors, none of them a password one (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The descriptor has no key encryptor at all (PS3208).</exception>
    internal static AgilePasswordKeyEncryptor RequirePasswordEncryptor(AgileEncryptionInfo info, OperationScope scope)
    {
        if (info.PasswordKeyEncryptor is { } encryptor)
        {
            return encryptor;
        }

        bool hasOthers = info.CertificateKeyEncryptorCount > 0 || info.IgnoredKeyEncryptorCount > 0;
        throw Fail(
            scope,
            hasOthers ? DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm : DiagnosticDescriptors.InvalidEncryptionParametersOrStructure,
            hasOthers ? "The agile EncryptionInfo has no password key encryptor." : "The agile EncryptionInfo has no key encryptor.",
            structural: !hasOthers);
    }

    /// <summary>Reports a rejection of the <c>EncryptionInfo</c> and throws it: a <see cref="CorruptDocumentException"/> when it is structural, else an <see cref="UnsupportedFormatException"/>. Callers write <c>throw Fail(...)</c>, so that the compiler sees the end of the path.</summary>
    /// <param name="scope">The operation scope.</param>
    /// <param name="descriptor">PS3207 or PS3208.</param>
    /// <param name="message">The message: fixed words and numbers, no value of the document.</param>
    /// <param name="structural">Whether the stream is damaged rather than unsupported.</param>
    /// <param name="partName">The stream the rejection is about, <c>EncryptionInfo</c> unless it is <c>EncryptedPackage</c>.</param>
    /// <exception cref="CorruptDocumentException"><paramref name="structural"/> is <see langword="true"/>.</exception>
    /// <exception cref="UnsupportedFormatException"><paramref name="structural"/> is <see langword="false"/>.</exception>
    internal static PowerSharpException Fail(OperationScope scope, DiagnosticDescriptor descriptor, string message, bool structural, string partName = EncryptionInfoPartName)
    {
        var location = new DiagnosticLocation(PartName: partName);
        PowerSharpException exception = structural
            ? new CorruptDocumentException(descriptor.Code, message, location, null)
            : new UnsupportedFormatException(descriptor.Code, message, location);
        scope.Diagnostics.ReportAndThrow(descriptor, exception, location);
        return exception;
    }

    private static byte[] DecryptValue(
        ReadOnlySpan<byte> iteratedHash,
        ReadOnlySpan<byte> blockKey,
        AgileCipherParameters parameters,
        ReadOnlySpan<byte> iv,
        ReadOnlySpan<byte> ciphertext)
    {
        byte[] key = DeriveKey(iteratedHash, blockKey, parameters.Hash, parameters.KeyBits / 8);
        try
        {
            using var aes = Aes.Create();
            aes.SetKey(key);
            return parameters.Chaining == EncryptionCipherChaining.Cbc
                ? aes.DecryptCbc(ciphertext, iv, PaddingMode.None)
                : aes.DecryptCfb(ciphertext, iv, PaddingMode.None, CfbFeedbackBits);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    internal static void RequireSupportedCipher(AgileCipherParameters parameters, OperationScope scope)
    {
        if (parameters.Cipher != EncryptionCipherAlgorithm.Aes)
        {
            throw Fail(scope, DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm, "The cipher of the password key encryptor is not AES.", structural: false);
        }

        if (parameters.Chaining is not (EncryptionCipherChaining.Cbc or EncryptionCipherChaining.Cfb))
        {
            throw Fail(scope, DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm, "The chaining of the password key encryptor is not CBC or CFB.", structural: false);
        }

        RequireSupportedHash(parameters.Hash, scope);
    }

    private static void RequireSupportedHash(EncryptionHashAlgorithm hash, OperationScope scope)
    {
        if (hash is not (EncryptionHashAlgorithm.Sha1 or EncryptionHashAlgorithm.Sha256 or EncryptionHashAlgorithm.Sha384 or EncryptionHashAlgorithm.Sha512))
        {
            throw Fail(scope, DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm, "The hash of the password key encryptor is not SHA-1, SHA-256, SHA-384 or SHA-512.", structural: false);
        }
    }

    private static HashAlgorithmName NameOf(EncryptionHashAlgorithm hash)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 => HashAlgorithmName.SHA1,
            EncryptionHashAlgorithm.Sha256 => HashAlgorithmName.SHA256,
            EncryptionHashAlgorithm.Sha384 => HashAlgorithmName.SHA384,
            EncryptionHashAlgorithm.Sha512 => HashAlgorithmName.SHA512,
            _ => throw new ArgumentException("The hash is not supported.", nameof(hash)),
        };
    }

    // The hash of the data in the destination, which is at least as long as the hash; returns the hash size.
#pragma warning disable CA5350 // [MS-OFFCRYPTO] agile encryption allows SHA-1; it is read-only support for files that Office wrote.
    internal static int HashData(EncryptionHashAlgorithm hash, ReadOnlySpan<byte> data, Span<byte> destination)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 => SHA1.HashData(data, destination),
            EncryptionHashAlgorithm.Sha256 => SHA256.HashData(data, destination),
            EncryptionHashAlgorithm.Sha384 => SHA384.HashData(data, destination),
            EncryptionHashAlgorithm.Sha512 => SHA512.HashData(data, destination),
            _ => throw new ArgumentException("The hash is not supported.", nameof(hash)),
        };
    }
#pragma warning restore CA5350

    private static void Clear(byte[]? bytes)
    {
        if (bytes is not null)
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}

/// <summary>
/// The verifier of the password of an agile package (FR-SEC-024): it implements <see cref="IPasswordVerifier"/> on top of <see cref="AgileKeyDerivation"/> and
/// keeps the key of the package that the accepted password derives, so that the key is derived once (spec 32 section 4.1).
/// </summary>
/// <remarks>The key is cleared when the next password is verified and when the verifier is disposed.</remarks>
internal sealed class AgilePasswordVerifier : IPasswordVerifier
{
    private readonly AgileEncryptionInfo _info;
    private readonly OperationScope _scope;
    private byte[]? _packageKey;
    private bool _disposed;

    /// <summary>Initializes a verifier of the agile descriptor of a package.</summary>
    /// <param name="info">The descriptor.</param>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The descriptor has no password key encryptor, or it uses an algorithm that is not supported (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The descriptor has no key encryptor (PS3208).</exception>
    internal AgilePasswordVerifier(AgileEncryptionInfo info, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(scope);
        _ = AgileKeyDerivation.RequirePasswordEncryptor(info, scope);
        _info = info;
        _scope = scope;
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
        _packageKey = AgileKeyDerivation.TryUnlock(_info, characters, _scope);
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
