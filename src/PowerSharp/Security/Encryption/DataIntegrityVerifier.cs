// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// Verifies the data integrity of an agile encrypted package: an HMAC over the whole <c>EncryptedPackage</c> stream that the <c>dataIntegrity</c> element of
/// the descriptor carries, encrypted with the key of the package (spec 32 sections 4.2 and 6.1, FR-SEC-027, FR-SEC-028, FR-SEC-029; [MS-OFFCRYPTO] 2.3.4.14).
/// </summary>
/// <remarks>
/// <para>
/// The HMAC key and the HMAC value are decrypted with the key of the package and, as the initialization vector, the hash of the <c>keyData</c> salt followed
/// by the block key of the purpose (0x5FB2AD010CB9E1F6 for the key, 0xA0677F02B22C8433 for the value), cut to the block size and chained as <c>keyData</c>
/// says; each decrypted value is cut to the hash size. The HMAC uses the hash of <c>keyData</c> and covers every byte of the stream, the 8-byte
/// <c>StreamSize</c> at its start and anything after the last segment included. It is computed incrementally as <see cref="EncryptedPackageReader"/> offers
/// the bytes (<see cref="Append"/>, once each, in order), so that no more than one segment is held, and is compared with the decrypted value in constant time
/// when <see cref="Complete"/> is called.
/// </para>
/// <para>
/// A mismatch is PS3202 as a <see cref="CorruptDocumentException"/>; when <c>AllowIntegrityFailure</c> is set (<c>allowIntegrityFailure</c> of
/// <see cref="Create"/>) the same diagnostic is reported as a warning and the package is accepted. A descriptor without <c>dataIntegrity</c> has nothing to
/// verify: <see cref="Create"/> reports PS3209 (warning) and returns <see langword="null"/>, which the reader takes as no check (FR-SEC-028). The HMAC key,
/// the expected value and every buffer that held a decrypted value are cleared as soon as the value is no longer needed or the verifier is disposed
/// (FR-SEC-232). The key buffer of the caller is not kept.
/// </para>
/// </remarks>
internal sealed class DataIntegrityVerifier : IEncryptedPackageIntegrity, IDisposable
{
    private const string EncryptedPackagePartName = "EncryptedPackage";
    private const string EncryptionInfoPartName = "EncryptionInfo";
    private const int AesBlockBytes = 16;
    private const int CfbFeedbackBits = 8;

    private readonly IncrementalHash _hmac;
    private readonly byte[] _expected;
    private readonly OperationScope _scope;
    private readonly bool _allowFailure;
    private bool _disposed;

    private DataIntegrityVerifier(IncrementalHash hmac, byte[] expected, OperationScope scope, bool allowFailure)
    {
        _hmac = hmac;
        _expected = expected;
        _scope = scope;
        _allowFailure = allowFailure;
    }

    /// <summary>Gets the block key of <c>encryptedHmacKey</c>: 0x5FB2AD010CB9E1F6 (FR-SEC-027).</summary>
    internal static ReadOnlySpan<byte> HmacKeyBlockKey => [0x5F, 0xB2, 0xAD, 0x01, 0x0C, 0xB9, 0xE1, 0xF6];

    /// <summary>Gets the block key of <c>encryptedHmacValue</c>: 0xA0677F02B22C8433 (FR-SEC-027).</summary>
    internal static ReadOnlySpan<byte> HmacValueBlockKey => [0xA0, 0x67, 0x7F, 0x02, 0xB2, 0x2C, 0x84, 0x33];

    /// <summary>
    /// Opens the verifier of a package: decrypts the HMAC key and value of <c>dataIntegrity</c> and starts the HMAC. A descriptor without <c>dataIntegrity</c>
    /// has no verifier; the loader then opens the package with PS3209 (FR-SEC-028).
    /// </summary>
    /// <param name="info">The agile descriptor; its <c>keyData</c> and <c>dataIntegrity</c> are used.</param>
    /// <param name="packageKey">The key of the package that <see cref="AgilePasswordVerifier"/> found, of <c>keyData.keyBits</c> / 8 bytes; it is not kept.</param>
    /// <param name="scope">The operation scope, which receives the diagnostics.</param>
    /// <param name="allowIntegrityFailure"><see langword="true"/> (<c>AllowIntegrityFailure</c>) to report a mismatch as a warning instead of failing (FR-SEC-027).</param>
    /// <returns>The verifier, which the caller disposes, or <see langword="null"/> when the descriptor has no <c>dataIntegrity</c> (after PS3209 was reported).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="packageKey"/> is not as long as the key of <c>keyData</c>.</exception>
    /// <exception cref="UnsupportedFormatException">The cipher, the chaining or the hash of <c>keyData</c> is not supported (PS3207).</exception>
    /// <exception cref="CorruptDocumentException"><c>keyData</c> does not fit AES, or an encrypted value is damaged (PS3208).</exception>
    internal static DataIntegrityVerifier? Create(AgileEncryptionInfo info, ReadOnlySpan<byte> packageKey, OperationScope scope, bool allowIntegrityFailure = false)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(scope);
        AgileCipherParameters keyData = info.KeyData;
        AgileKeyDerivation.RequireSupportedCipher(keyData, scope);
        if (keyData.BlockSize != AesBlockBytes || keyData.KeyBits is not (128 or 192 or 256) || keyData.Salt.IsDefaultOrEmpty)
        {
            throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, "The keyData parameters do not fit AES.", structural: true);
        }

        if (packageKey.Length != keyData.KeyBits / 8)
        {
            throw new ArgumentException("The key of the package must be as long as the key of keyData.", nameof(packageKey));
        }

        if (info.DataIntegrity is not { } integrity)
        {
            scope.Diagnostics.Report(
                DiagnosticDescriptors.EncryptedPackageHasNoIntegrityInformation,
                new DiagnosticLocation(PartName: EncryptionInfoPartName));
            return null;
        }

        int hashSize = keyData.HashSize;
        byte[]? hmacKey = null;
        byte[]? expected = null;
        try
        {
            hmacKey = DecryptValue(keyData, packageKey, HmacKeyBlockKey, integrity.EncryptedHmacKey.AsSpan(), hashSize, scope);
            expected = DecryptValue(keyData, packageKey, HmacValueBlockKey, integrity.EncryptedHmacValue.AsSpan(), hashSize, scope);
            var hmac = IncrementalHash.CreateHMAC(NameOf(keyData.Hash), hmacKey);
            var verifier = new DataIntegrityVerifier(hmac, expected, scope, allowIntegrityFailure);
            expected = null;
            return verifier;
        }
        finally
        {
            Clear(hmacKey);
            Clear(expected);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The verifier decided or was disposed.</exception>
    public void Append(ReadOnlySpan<byte> ciphertext)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _hmac.AppendData(ciphertext);
    }

    /// <inheritdoc/>
    /// <exception cref="CorruptDocumentException">The HMAC of the stream is not the one that <c>dataIntegrity</c> holds, and failures are not allowed (PS3202).</exception>
    /// <exception cref="ObjectDisposedException">The verifier decided or was disposed.</exception>
    public void Complete()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Span<byte> actual = stackalloc byte[AgileKeyDerivation.MaxHashBytes];
        try
        {
            int written = _hmac.GetHashAndReset(actual);
            bool match = written == _expected.Length && CryptographicOperations.FixedTimeEquals(actual[..written], _expected);
            if (!match)
            {
                Mismatch();
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(actual);
            Dispose();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _hmac.Dispose();
        CryptographicOperations.ZeroMemory(_expected);
    }

    // PS3202: an error that fails the package, or a warning when the caller allowed it.
    private void Mismatch()
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.EncryptedPackageIntegrityCheckFailed;
        if (!_allowFailure)
        {
            throw AgileKeyDerivation.Fail(
                _scope,
                descriptor,
                "The HMAC of the EncryptedPackage stream is not the one that dataIntegrity holds.",
                structural: true,
                EncryptedPackagePartName);
        }

        _scope.Diagnostics.Report(new Diagnostic
        {
            Code = descriptor.Code,
            Severity = DiagnosticSeverity.Warning,
            Category = descriptor.Category,
            Message = descriptor.MessageTemplate.Template,
            Location = new DiagnosticLocation(PartName: EncryptedPackagePartName),
        });
    }

    // Decrypts one value of dataIntegrity with the key of the package and the vector of its block key, and cuts it to the hash size.
    private static byte[] DecryptValue(
        AgileCipherParameters keyData,
        ReadOnlySpan<byte> packageKey,
        ReadOnlySpan<byte> blockKey,
        ReadOnlySpan<byte> ciphertext,
        int hashSize,
        OperationScope scope)
    {
        if (ciphertext.IsEmpty || ciphertext.Length % AesBlockBytes != 0 || ciphertext.Length < hashSize)
        {
            throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, "A value of dataIntegrity is not a whole number of blocks or is shorter than the hash.", structural: true);
        }

        Span<byte> input = stackalloc byte[keyData.Salt.Length + blockKey.Length];
        Span<byte> digest = stackalloc byte[AgileKeyDerivation.MaxHashBytes];
        byte[]? iv = null;
        byte[]? plaintext = null;
        try
        {
            keyData.Salt.AsSpan().CopyTo(input);
            blockKey.CopyTo(input[keyData.Salt.Length..]);
            int written = AgileKeyDerivation.HashData(keyData.Hash, input, digest);
            if (written != hashSize)
            {
                throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, "The hashSize of keyData is not the size of its hash.", structural: true);
            }

            iv = AgileKeyDerivation.Fit(digest[..written], keyData.BlockSize);
            using var aes = Aes.Create();
            aes.SetKey(packageKey);
            plaintext = keyData.Chaining == EncryptionCipherChaining.Cbc
                ? aes.DecryptCbc(ciphertext, iv, PaddingMode.None)
                : aes.DecryptCfb(ciphertext, iv, PaddingMode.None, CfbFeedbackBits);
            return plaintext.AsSpan(0, hashSize).ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(input);
            CryptographicOperations.ZeroMemory(digest);
            Clear(iv);
            Clear(plaintext);
        }
    }

    private static HashAlgorithmName NameOf(EncryptionHashAlgorithm hash)
    {
#pragma warning disable CA5350 // [MS-OFFCRYPTO] agile encryption allows SHA-1; it is read-only support for files that Office wrote.
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 => HashAlgorithmName.SHA1,
            EncryptionHashAlgorithm.Sha256 => HashAlgorithmName.SHA256,
            EncryptionHashAlgorithm.Sha384 => HashAlgorithmName.SHA384,
            EncryptionHashAlgorithm.Sha512 => HashAlgorithmName.SHA512,
            _ => throw new ArgumentException("The hash is not supported.", nameof(hash)),
        };
#pragma warning restore CA5350
    }

    private static void Clear(byte[]? bytes)
    {
        if (bytes is not null)
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
