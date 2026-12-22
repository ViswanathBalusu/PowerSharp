// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// One certificate key encryptor of an agile <c>EncryptionInfo</c> ([MS-OFFCRYPTO] 2.3.4.10): the certificate, the intermediate (package) key
/// encrypted with its public key, and the HMAC of the certificate with that key. None of them is secret.
/// </summary>
/// <param name="Certificate">The <c>X509Certificate</c>: the DER bytes.</param>
/// <param name="EncryptedKeyValue">The <c>encryptedKeyValue</c>.</param>
/// <param name="CertVerifier">The <c>certVerifier</c>: the HMAC of <paramref name="Certificate"/> with the hash of <c>keyData</c>.</param>
internal sealed record AgileCertificateKeyEncryptor(
    ImmutableArray<byte> Certificate,
    ImmutableArray<byte> EncryptedKeyValue,
    ImmutableArray<byte> CertVerifier);

/// <summary>
/// Creates and opens certificate key encryptors (spec 32 FR-SEC-030, T32.17.01): the package key encrypted for the holder of a certificate, so
/// that a package opens with a caller-supplied private key instead of the password.
/// </summary>
/// <remarks>
/// <para>
/// Open question: the RSA padding. [MS-OFFCRYPTO] 2.3.4.10 says only that <c>encryptedKeyValue</c> is the intermediate key encrypted with the public
/// key of <c>X509Certificate</c>; neither it nor the product behavior notes name a padding. PKCS #1 v1.5 is a provisional default that no observed
/// file confirms, so interoperability of certificate encryptors with other producers is unproven.
/// </para>
/// <para>A wrong key is told apart by the <c>certVerifier</c>, compared in constant time. Only RSA certificates can be used.</para>
/// </remarks>
internal static class CertificateKeyEncryptor
{
    private const string EncryptionInfoName = "EncryptionInfo";
    private const string EncryptedPackageName = "EncryptedPackage";

    /// <summary>Encrypts the package key for a certificate.</summary>
    /// <param name="certificate">An RSA certificate; only its public key is used.</param>
    /// <param name="packageKey">The key of the package.</param>
    /// <param name="hash">The hash of <c>keyData</c>.</param>
    /// <returns>The key encryptor.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="certificate"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The certificate has no RSA public key or is larger than the certificates that are read.</exception>
    internal static AgileCertificateKeyEncryptor Create(X509Certificate2 certificate, ReadOnlySpan<byte> packageKey, EncryptionHashAlgorithm hash)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (certificate.RawData.Length > SecurityLimits.MaxCertificateBytes)
        {
            throw new ArgumentException("The certificate is too large for a key encryptor.", nameof(certificate));
        }

        using RSA rsa = certificate.GetRSAPublicKey()
            ?? throw new ArgumentException("A certificate key encryptor needs a certificate with an RSA public key.", nameof(certificate));
        byte[] key = packageKey.ToArray();
        try
        {
            byte[] encrypted = rsa.Encrypt(key, RSAEncryptionPadding.Pkcs1);
            byte[] der = certificate.RawData;
            byte[] verifier = CryptographicOperations.HmacData(AgileCipherFactory.NameOf(hash), key, der);
            return new AgileCertificateKeyEncryptor([.. der], [.. encrypted], [.. verifier]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>Finds the package key that the private key of a certificate opens.</summary>
    /// <param name="info">The agile descriptor.</param>
    /// <param name="certificate">The certificate with its RSA private key.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The package key, which the caller clears, or <see langword="null"/> when no certificate key encryptor of the package accepts the certificate.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The certificate has no RSA private key.</exception>
    internal static byte[]? TryUnlock(AgileEncryptionInfo info, X509Certificate2 certificate, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(scope);
        using RSA rsa = certificate.GetRSAPrivateKey()
            ?? throw new ArgumentException("The certificate has no RSA private key.", nameof(certificate));
        AgileCipherFactory.RequireSupported(info.KeyData, scope);
        byte[] der = certificate.RawData;
        foreach (AgileCertificateKeyEncryptor encryptor in info.CertificateKeyEncryptors)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            if (!CryptographicOperations.FixedTimeEquals(encryptor.Certificate.AsSpan(), der))
            {
                continue;
            }

            byte[]? key = null;
            try
            {
                key = rsa.Decrypt(encryptor.EncryptedKeyValue.AsSpan().ToArray(), RSAEncryptionPadding.Pkcs1);
                if (key.Length == info.KeyData.KeyBits / 8
                    && CryptographicOperations.FixedTimeEquals(
                        CryptographicOperations.HmacData(AgileCipherFactory.NameOf(info.KeyData.Hash), key, der),
                        encryptor.CertVerifier.AsSpan()))
                {
                    byte[] result = key;
                    key = null;
                    return result;
                }
            }
            catch (CryptographicException)
            {
                // The value was not encrypted for this key.
            }
            finally
            {
                if (key is not null)
                {
                    CryptographicOperations.ZeroMemory(key);
                }
            }
        }

        return null;
    }

    /// <summary>Decrypts an agile encrypted package with a certificate, checking its data integrity.</summary>
    /// <param name="source">The compound file; it is read and not closed.</param>
    /// <param name="certificate">The certificate with its RSA private key.</param>
    /// <param name="blobs">The store that receives the package.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The identifier of the plaintext package in <paramref name="blobs"/>.</returns>
    /// <exception cref="Primitives.Diagnostics.UnsupportedFormatException">The package is not agile, or the certificate opens none of its key encryptors (PS3207).</exception>
    /// <exception cref="Primitives.Diagnostics.CorruptDocumentException">The container is damaged (PS3208) or the integrity check failed (PS3202).</exception>
    internal static BlobId Decrypt(Stream source, X509Certificate2 certificate, BlobStore blobs, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(scope);
        using var file = CompoundFile.Open(source, scope);
        CfbStreamEntry infoEntry = file.Root.GetStream(EncryptionInfoName)
            ?? throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, "The compound file has no EncryptionInfo stream.", structural: true);

        byte[] bytes = new byte[(int)Math.Min(infoEntry.Length, SecurityLimits.MaxEncryptionInfoBytes + 1L)];
        using (Stream stream = infoEntry.OpenRead())
        {
            int read = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            bytes = bytes[..read];
        }

        AgileEncryptionInfo info = EncryptionInfoReader.Read(bytes, scope).Agile
            ?? throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm, "A certificate opens agile encryption only.", structural: false);
        byte[] key = TryUnlock(info, certificate, scope)
            ?? throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm, "No certificate key encryptor of the package accepts the certificate.", structural: false);
        try
        {
            CfbStreamEntry package = file.Root.GetStream(EncryptedPackageName)
                ?? throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, "The compound file has no EncryptedPackage stream.", structural: true, EncryptedPackageName);
            using var integrity = DataIntegrityVerifier.Create(info, key, scope);
            using Stream encrypted = package.OpenRead();
            return EncryptedPackageReader.DecryptAgile(encrypted, info, key, blobs, scope, integrity: integrity);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
