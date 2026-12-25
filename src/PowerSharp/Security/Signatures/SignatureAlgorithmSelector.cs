// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Chooses the algorithm of a new signature from the key and the request (T32.06.02, FR-SEC-141, SR-SEC-011) and computes the signature value.
/// </summary>
/// <remarks>
/// <see cref="SignatureAlgorithmChoice.Auto"/> is RSASSA-PKCS1-v1_5 for an RSA key and ECDSA for a key on P-256, P-384 or P-521, always with the hash
/// of the request. SHA-1 is never chosen, and neither is RSASSA-PSS, which PowerPoint does not accept: a caller asks for it, also for a key that is
/// restricted to it (RFC 8017).
/// </remarks>
internal static class SignatureAlgorithmSelector
{
    // RFC 8017 section 9.2: the DigestInfo of SHA-256, SHA-384 and SHA-512 is 19 bytes longer than the hash, and the padding takes at least 11 bytes.
    private const int Pkcs1Overhead = 30;

    /// <summary>Gets the digest algorithm of a hash.</summary>
    /// <param name="hash">SHA-256, SHA-384 or SHA-512.</param>
    /// <returns>The algorithm.</returns>
    /// <exception cref="ArgumentException">The hash is another one, such as SHA-1.</exception>
    internal static DigestAlgorithm Digest(HashAlgorithmName hash)
    {
        return hash == HashAlgorithmName.SHA256 ? DigestAlgorithm.Sha256
            : hash == HashAlgorithmName.SHA384 ? DigestAlgorithm.Sha384
            : hash == HashAlgorithmName.SHA512 ? DigestAlgorithm.Sha512
            : throw new ArgumentException("A new signature uses SHA-256, SHA-384 or SHA-512.", nameof(hash));
    }

    /// <summary>Chooses the signature method.</summary>
    /// <param name="certificate">The certificate; only its public key is read.</param>
    /// <param name="choice">The algorithm asked for.</param>
    /// <param name="hash">The hash asked for.</param>
    /// <returns>The method.</returns>
    /// <exception cref="ArgumentException">The hash is not one of SHA-2, or the key cannot sign with the algorithm; the message names the certificate.</exception>
    internal static XmlSignatureMethod Select(X509Certificate2 certificate, SignatureAlgorithmChoice choice, HashAlgorithmName hash)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        DigestAlgorithm digest = Digest(hash);
        switch (certificate.PublicKey.Oid.Value)
        {
            case SignatureAlgorithms.RsaOid when choice is SignatureAlgorithmChoice.Auto or SignatureAlgorithmChoice.RsaPkcs1:
                RequireRsaSize(certificate, digest.SizeInBytes + Pkcs1Overhead, 0);
                return new XmlSignatureMethod(
                    digest.SizeInBytes switch { 32 => SignatureAlgorithms.RsaSha256, 48 => SignatureAlgorithms.RsaSha384, _ => SignatureAlgorithms.RsaSha512 },
                    SignatureKeyKind.RsaPkcs1,
                    digest);
            case SignatureAlgorithms.RsaOid when choice == SignatureAlgorithmChoice.RsaPss:
            case SignatureAlgorithms.RsaPssOid when choice == SignatureAlgorithmChoice.RsaPss:
                // RFC 8017 section 9.1.1: the encoded message, one bit shorter than the modulus, holds the hash, a salt of the same length and 2 bytes.
                RequireRsaSize(certificate, (2 * digest.SizeInBytes) + 2, 1);
                return new XmlSignatureMethod(
                    digest.SizeInBytes switch { 32 => SignatureAlgorithms.Sha256RsaMgf1, 48 => SignatureAlgorithms.Sha384RsaMgf1, _ => SignatureAlgorithms.Sha512RsaMgf1 },
                    SignatureKeyKind.RsaPss,
                    digest);
            case SignatureAlgorithms.EcPublicKeyOid when choice is SignatureAlgorithmChoice.Auto or SignatureAlgorithmChoice.Ecdsa:
                if (certificate.PublicKey.EncodedParameters?.RawData is not { } curve || !SignatureAlgorithms.IsSupportedCurve(curve))
                {
                    throw Refused(certificate, "has a key on a curve other than P-256, P-384 and P-521");
                }

                return new XmlSignatureMethod(
                    digest.SizeInBytes switch { 32 => SignatureAlgorithms.EcdsaSha256, 48 => SignatureAlgorithms.EcdsaSha384, _ => SignatureAlgorithms.EcdsaSha512 },
                    SignatureKeyKind.Ecdsa,
                    digest);
            default:
                throw Refused(certificate, FormattableString.Invariant($"has a key that cannot sign with the algorithm {choice}"));
        }
    }

    /// <summary>Signs a hash with the private key of the certificate.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="method">The method that <see cref="Select"/> chose for it.</param>
    /// <param name="hash">The hash, of the digest algorithm of the method.</param>
    /// <returns>The signature value: for ECDSA the concatenation of r and s, as XML Signature 1.1 defines it.</returns>
    /// <exception cref="ArgumentException">The certificate has no private key of the kind.</exception>
    /// <exception cref="CryptographicException">The key refused to sign.</exception>
    internal static byte[] Sign(X509Certificate2 certificate, XmlSignatureMethod method, ReadOnlySpan<byte> hash)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(method);
        if (method.Kind == SignatureKeyKind.Ecdsa)
        {
            using ECDsa ecdsa = certificate.GetECDsaPrivateKey() ?? throw Refused(certificate, "has no accessible private key");
            return ecdsa.SignHash(hash.ToArray(), DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }

        using RSA rsa = certificate.GetRSAPrivateKey() ?? throw Refused(certificate, "has no accessible private key");
        return rsa.SignHash(hash.ToArray(), method.Digest.Name, method.Kind == SignatureKeyKind.RsaPss ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1);
    }

    /// <summary>Makes the exception for a request that cannot be carried out.</summary>
    /// <param name="certificate">The certificate that is named.</param>
    /// <param name="reason">The rest of the sentence that begins with the certificate.</param>
    /// <returns>The exception.</returns>
    internal static ArgumentException Refused(X509Certificate2 certificate, string reason)
    {
        return new ArgumentException(FormattableString.Invariant($"The certificate '{certificate.Subject}' (thumbprint {certificate.Thumbprint}) {reason}. Nothing was written."));
    }

    private static void RequireRsaSize(X509Certificate2 certificate, int neededBytes, int unusedBits)
    {
        using RSA? rsa = certificate.GetRSAPublicKey();
        if (rsa is null || (rsa.KeySize - unusedBits + 7) / 8 < neededBytes)
        {
            throw Refused(certificate, "has an RSA key that is too short for the hash");
        }
    }
}
