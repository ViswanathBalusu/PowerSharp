// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Export.Pdf.Signing;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// The certificate that signs a file and what signs with its key: the key itself, or a callback to a hardware module or a service that has it (FR-PDF-463).
/// </summary>
/// <remarks>An RSA key signs with PKCS #1 v1.5, and a key on the curves P-256, P-384 and P-521 with ECDSA. The caller keeps the certificates and disposes them.</remarks>
public sealed class PdfSigner
{
    private readonly Func<ReadOnlyMemory<byte>, HashAlgorithmName, CancellationToken, ValueTask<byte[]>> _signDigest;

    private PdfSigner(X509Certificate2 certificate, X509Certificate2Collection? chain, Func<ReadOnlyMemory<byte>, HashAlgorithmName, CancellationToken, ValueTask<byte[]>> signDigest)
    {
        Certificate = certificate;
        _signDigest = signDigest;
        var certificates = new List<X509Certificate2> { certificate };
        foreach (X509Certificate2 issuer in chain ?? [])
        {
            if (!certificates.Contains(issuer))
            {
                certificates.Add(issuer);
            }
        }

        Certificates = certificates;
        RequireDigest = CheckDigest;
        SignDocument = static (signer, writer, ct) => signer.SignAsync(writer.Revision!, writer.SignaturePlaces, writer.SignatureFields!, ct);
        CheckDigest(HashAlgorithmName.SHA256);
    }

    /// <summary>Gets the certificate that signs.</summary>
    public X509Certificate2 Certificate { get; }

    /// <summary>Gets the certificates that the signature carries, the one that signs first.</summary>
    internal IReadOnlyList<X509Certificate2> Certificates { get; }

    /// <summary>Gets what checks that the key can sign with a hash. It throws an <see cref="ArgumentException"/> when the hash is not SHA-256, SHA-384 or SHA-512, or the key is of another kind or too short.</summary>
    /// <remarks>
    /// The export reaches the code that signs only through this member and <see cref="SignDocument"/>. A trimmed app that never makes a signer
    /// then leaves out the X.509 and CMS code of .NET, which is a large part of what the export adds to it (NFR-PDF-008).
    /// </remarks>
    internal Action<HashAlgorithmName> RequireDigest { get; }

    /// <summary>Gets what signs the finished file of a writer. A delegate for the reason that <see cref="RequireDigest"/> states.</summary>
    internal Func<PdfDocumentSigner, PdfDocumentWriter, CancellationToken, ValueTask<ByteRangePatcher>> SignDocument { get; }

    /// <summary>Creates a signer with a key on this computer.</summary>
    /// <param name="certificateWithPrivateKey">The certificate, with its RSA or ECDSA key.</param>
    /// <param name="chain">The certificates of its issuers, which the signature carries, or <see langword="null"/>.</param>
    /// <returns>The signer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="certificateWithPrivateKey"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The certificate has no private key, or its key cannot sign.</exception>
    public static PdfSigner FromCertificate(X509Certificate2 certificateWithPrivateKey, X509Certificate2Collection? chain = null)
    {
        ArgumentNullException.ThrowIfNull(certificateWithPrivateKey);
        return certificateWithPrivateKey.HasPrivateKey
            ? new PdfSigner(certificateWithPrivateKey, chain, (digest, hash, _) => new ValueTask<byte[]>(SignWithKey(certificateWithPrivateKey, digest.Span, hash)))
            : throw new ArgumentException("The certificate has no private key. A key that is elsewhere signs through FromCallback.", nameof(certificateWithPrivateKey));
    }

    /// <summary>Creates a signer whose key is elsewhere.</summary>
    /// <param name="certificate">The certificate; only its public key is read.</param>
    /// <param name="chain">The certificates of its issuers, which the signature carries, or <see langword="null"/>.</param>
    /// <param name="signDigest">
    /// Signs a digest that was made with the given hash. It returns the PKCS #1 v1.5 signature of an RSA key, or the DER <c>ECDSA-Sig-Value</c> of an elliptic-curve key.
    /// </param>
    /// <returns>The signer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="certificate"/> or <paramref name="signDigest"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The key of the certificate cannot sign.</exception>
    public static PdfSigner FromCallback(X509Certificate2 certificate, X509Certificate2Collection? chain, Func<ReadOnlyMemory<byte>, HashAlgorithmName, CancellationToken, ValueTask<byte[]>> signDigest)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(signDigest);
        return new PdfSigner(certificate, chain, signDigest);
    }

    /// <summary>Signs a digest and checks the signature with the certificate, so that a file never has one that does not verify.</summary>
    /// <param name="digest">The digest.</param>
    /// <param name="hash">The hash that made it.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns>The signature.</returns>
    /// <exception cref="CryptographicException">The key failed, or the signature is not one of the certificate's key.</exception>
    internal async ValueTask<byte[]> SignAsync(byte[] digest, HashAlgorithmName hash, CancellationToken ct)
    {
        byte[]? signature = await _signDigest(digest, hash, ct).ConfigureAwait(false);
        return signature is not null && Verifies(digest, signature, hash)
            ? signature
            : throw new CryptographicException("The signature that the signer returned does not verify with the public key of its certificate.");
    }

    private static byte[] SignWithKey(X509Certificate2 certificate, ReadOnlySpan<byte> digest, HashAlgorithmName hash)
    {
        using RSA? rsa = certificate.GetRSAPrivateKey();
        if (rsa is not null)
        {
            return rsa.SignHash(digest, hash, RSASignaturePadding.Pkcs1);
        }

        using ECDsa key = certificate.GetECDsaPrivateKey() ?? throw new CryptographicException("The private key of the certificate cannot be used.");
        return key.SignHash(digest, DSASignatureFormat.Rfc3279DerSequence);
    }

    private void CheckDigest(HashAlgorithmName hash)
    {
        _ = SignatureAlgorithmSelector.Select(Certificate, PowerSharp.Security.SignatureAlgorithmChoice.Auto, hash);
    }

    private bool Verifies(byte[] digest, byte[] signature, HashAlgorithmName hash)
    {
        using RSA? rsa = Certificate.GetRSAPublicKey();
        if (rsa is not null)
        {
            return rsa.VerifyHash(digest, signature, hash, RSASignaturePadding.Pkcs1);
        }

        using ECDsa? key = Certificate.GetECDsaPublicKey();
        return key is not null && key.VerifyHash(digest, signature, DSASignatureFormat.Rfc3279DerSequence);
    }
}
