// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PowerSharp.Provenance.Signing;

/// <summary>
/// An <see cref="IProvenanceSigner"/> over a caller's <see cref="X509Certificate2"/> that has a private key (FR-ENH-166,
/// FR-ENH-403). The key stays where the platform keeps it: each signature asks the certificate for a key handle
/// (<c>GetECDsaPrivateKey</c> or <c>GetRSAPrivateKey</c>), signs and releases the handle. The key is never exported,
/// copied or stored, and nothing in the API takes raw key bytes.
/// </summary>
/// <remarks>
/// The signer does not own the certificates: the caller disposes them after the last signature. Keys that live in a
/// hardware module or a key vault work the same way as long as the platform exposes them through the certificate;
/// otherwise implement <see cref="IProvenanceSigner"/> directly.
/// </remarks>
public sealed class X509ProvenanceSigner : IProvenanceSigner
{
    private const string EcdsaP256 = "1.2.840.10045.3.1.7";
    private const string EcdsaP384 = "1.3.132.0.34";
    private const string EcdsaP521 = "1.3.132.0.35";
    private const string CurveRule = "ECDSA keys must use the curve P-256, P-384 or P-521.";
    private const int MinimumRsaKeySize = 2048;

    private readonly X509Certificate2 _certificate;
    private readonly bool _isEcdsa;
    private readonly HashAlgorithmName _hash;
    private readonly ReadOnlyMemory<byte>[] _chain;

    /// <summary>Initializes a signer.</summary>
    /// <param name="certificate">The signing certificate. It must have an ECDSA key on P-256, P-384 or P-521, or an RSA key of at least 2048 bits, with a private key available.</param>
    /// <param name="intermediateCertificates">The intermediate certificates between the signing certificate and the trust anchor, nearest the signing certificate first; <see langword="null"/> for none. Do not include the trust anchor.</param>
    /// <param name="algorithm">
    /// The algorithm, or <see langword="null"/> to choose by key: <see cref="ProvenanceSigningAlgorithm.ES256"/>,
    /// <see cref="ProvenanceSigningAlgorithm.ES384"/> or <see cref="ProvenanceSigningAlgorithm.ES512"/> by curve, and
    /// <see cref="ProvenanceSigningAlgorithm.PS256"/> for RSA. An ECDSA key allows only the algorithm of its curve; an RSA
    /// key allows any of the three PS algorithms.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="certificate"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The certificate has no private key, an unsupported key, or a key that does not fit <paramref name="algorithm"/>.</exception>
    public X509ProvenanceSigner(
        X509Certificate2 certificate,
        IEnumerable<X509Certificate2>? intermediateCertificates = null,
        ProvenanceSigningAlgorithm? algorithm = null)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        _certificate = certificate;

        ProvenanceSigningAlgorithm chosen;
        using (ECDsa? publicEcdsa = GetEcdsaPublicKey(certificate))
        {
            if (publicEcdsa is not null)
            {
                _isEcdsa = true;
                chosen = ChooseEcdsaAlgorithm(publicEcdsa, algorithm);
                using ECDsa? privateEcdsa = certificate.GetECDsaPrivateKey();
                RequirePrivateKey(privateEcdsa is not null);
            }
            else
            {
                using RSA? publicRsa = certificate.GetRSAPublicKey();
                if (publicRsa is null)
                {
                    throw new ArgumentException("The certificate must have an ECDSA or an RSA key.", nameof(certificate));
                }

                chosen = ChooseRsaAlgorithm(publicRsa, algorithm);
                using RSA? privateRsa = certificate.GetRSAPrivateKey();
                RequirePrivateKey(privateRsa is not null);
            }
        }

        Algorithm = chosen;
        _hash = GetHashAlgorithm(chosen);

        List<ReadOnlyMemory<byte>> chain = [certificate.RawData];
        if (intermediateCertificates is not null)
        {
            foreach (X509Certificate2 intermediate in intermediateCertificates)
            {
                ArgumentNullException.ThrowIfNull(intermediate, nameof(intermediateCertificates));
                chain.Add(intermediate.RawData);
            }
        }

        _chain = [.. chain];
    }

    /// <inheritdoc/>
    public ProvenanceSigningAlgorithm Algorithm { get; }

    /// <inheritdoc/>
    public IReadOnlyList<ReadOnlyMemory<byte>> CertificateChain => _chain;

    /// <inheritdoc/>
    public byte[] Sign(ReadOnlySpan<byte> data)
    {
        if (_isEcdsa)
        {
            using ECDsa key = _certificate.GetECDsaPrivateKey()
                ?? throw new InvalidOperationException("The certificate no longer provides a private key.");

            // COSE wants r || s of fixed length (IEEE P1363), not the ASN.1 DER form of X9.62.
            return key.SignData(data, _hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }

        using RSA rsa = _certificate.GetRSAPrivateKey()
            ?? throw new InvalidOperationException("The certificate no longer provides a private key.");

        // RSASSA-PSS in .NET uses a salt as long as the digest, MGF1 with the same digest, as RFC 9053 section 2.1 requires.
        return rsa.SignData(data, _hash, RSASignaturePadding.Pss);
    }

    private static void RequirePrivateKey(bool available)
    {
        if (!available)
        {
            throw new ArgumentException("The certificate has no private key that this process can use.");
        }
    }

    private static ECDsa? GetEcdsaPublicKey(X509Certificate2 certificate)
    {
        try
        {
            return certificate.GetECDsaPublicKey();
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
        {
            // macOS knows only the curves P-256, P-384 and P-521 and cannot even read a key on another one.
            throw new ArgumentException("The ECDSA key of the certificate cannot be read. " + CurveRule, nameof(certificate), exception);
        }
    }

    private static ProvenanceSigningAlgorithm ChooseEcdsaAlgorithm(ECDsa publicKey, ProvenanceSigningAlgorithm? requested)
    {
        // Public parameters only: this exports no private key material.
        ECCurve curve = publicKey.ExportParameters(false).Curve;
        string? oid = curve.Oid?.Value;
        string? name = curve.Oid?.FriendlyName;
        ProvenanceSigningAlgorithm fitting;
        if (oid == EcdsaP256 || name is "nistP256" or "ECDSA_P256")
        {
            fitting = ProvenanceSigningAlgorithm.ES256;
        }
        else if (oid == EcdsaP384 || name is "nistP384" or "ECDSA_P384")
        {
            fitting = ProvenanceSigningAlgorithm.ES384;
        }
        else if (oid == EcdsaP521 || name is "nistP521" or "ECDSA_P521")
        {
            fitting = ProvenanceSigningAlgorithm.ES512;
        }
        else
        {
            throw new ArgumentException(CurveRule);
        }

        if (requested is { } algorithm && algorithm != fitting)
        {
            throw new ArgumentException($"The key's curve allows only {fitting}, not {algorithm}.");
        }

        return fitting;
    }

    private static ProvenanceSigningAlgorithm ChooseRsaAlgorithm(RSA publicKey, ProvenanceSigningAlgorithm? requested)
    {
        if (publicKey.KeySize < MinimumRsaKeySize)
        {
            throw new ArgumentException("RSA keys must have at least 2048 bits.");
        }

        ProvenanceSigningAlgorithm algorithm = requested ?? ProvenanceSigningAlgorithm.PS256;
        if (algorithm is not (ProvenanceSigningAlgorithm.PS256 or ProvenanceSigningAlgorithm.PS384 or ProvenanceSigningAlgorithm.PS512))
        {
            throw new ArgumentException($"An RSA key signs with PS256, PS384 or PS512, not {algorithm}.");
        }

        return algorithm;
    }

    private static HashAlgorithmName GetHashAlgorithm(ProvenanceSigningAlgorithm algorithm)
    {
        return algorithm switch
        {
            ProvenanceSigningAlgorithm.ES256 or ProvenanceSigningAlgorithm.PS256 => HashAlgorithmName.SHA256,
            ProvenanceSigningAlgorithm.ES384 or ProvenanceSigningAlgorithm.PS384 => HashAlgorithmName.SHA384,
            _ => HashAlgorithmName.SHA512,
        };
    }
}
