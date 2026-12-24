// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Manifest;

namespace PowerSharp.Provenance.Signing;

/// <summary>
/// Creates COSE_Sign1 signatures (RFC 9052 section 4.2) the way C2PA uses them for claims: a tagged (18) four-element
/// array whose protected header holds the algorithm (<c>alg</c>, label 1) and the certificate chain (<c>x5chain</c>,
/// label 33, RFC 9360), whose unprotected header is empty and whose payload is <see langword="null"/> because the claim
/// travels in its own box (detached content, RFC 9052 section 4.1).
/// </summary>
/// <remarks>
/// The signature is computed over the <c>Sig_structure</c> <c>["Signature1", protected, external_aad, payload]</c> with
/// an empty external AAD. A trusted timestamp (<c>sigTst2</c>, RFC 3161) is optional in C2PA; it is requested from a
/// caller-supplied <see cref="ITimestampClient"/> through <see cref="CreateClaimSigner"/>
/// (FR-ENH-167) and goes into the unprotected header. Verification is part of the validator (S40.23).
/// </remarks>
public static class CoseSign1
{
    /// <summary>The CBOR tag of COSE_Sign1.</summary>
    public const ulong Tag = 18;

    /// <summary>The COSE header label of the signature algorithm.</summary>
    public const long AlgorithmLabel = 1;

    /// <summary>The COSE header label of the X.509 certificate chain (<c>x5chain</c>).</summary>
    public const long X5ChainLabel = 33;

    private const string SignatureContext = "Signature1";
    private const string CounterSignatureContext = "CounterSignature";
    private const int MinimumRsaSignatureLength = 256;

    /// <summary>Signs a payload and returns a tagged COSE_Sign1 that does not contain the payload.</summary>
    /// <param name="signer">The signer that supplies the algorithm, the certificate chain and the signature.</param>
    /// <param name="payload">The payload to sign; for a C2PA claim signature, the encoded claim.</param>
    /// <returns>The encoded COSE_Sign1 (CBOR tag 18) with a null payload.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The signer reports an unknown algorithm or an empty chain, or returns a signature of the wrong form (for example an
    /// ASN.1 DER ECDSA signature instead of the fixed-length <c>r || s</c>).
    /// </exception>
    public static byte[] SignDetached(IProvenanceSigner signer, ReadOnlySpan<byte> payload)
    {
        return SignParts(signer, payload, null).Encode();
    }

    /// <summary>
    /// Adapts a signer to the <see cref="ClaimSigner"/> delegate of <see cref="ManifestStoreWriter"/>: each claim becomes
    /// the detached payload of a COSE_Sign1 signed through <paramref name="signer"/>.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <param name="timestampClient">
    /// The caller's time-stamp client, or <see langword="null"/> for no time-stamp (and no network access). With a client,
    /// each signature is sent to it for an RFC 3161 time-stamp, which goes into the unprotected header as <c>sigTst2</c> (FR-ENH-167).
    /// </param>
    /// <returns>A delegate that holds references to <paramref name="signer"/> and <paramref name="timestampClient"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signer"/> is <see langword="null"/>.</exception>
    public static ClaimSigner CreateClaimSigner(IProvenanceSigner signer, ITimestampClient? timestampClient = null)
    {
        ArgumentNullException.ThrowIfNull(signer);
        return claim => SignParts(signer, claim, timestampClient).Encode();
    }

    /// <summary>Signs a payload and, when a client is given, time-stamps the signature.</summary>
    internal static CoseSignatureParts SignParts(IProvenanceSigner signer, ReadOnlySpan<byte> payload, ITimestampClient? timestampClient)
    {
        ArgumentNullException.ThrowIfNull(signer);
        ProvenanceSigningAlgorithm algorithm = signer.Algorithm;
        byte[] protectedHeader = CreateProtectedHeader(signer);
        byte[] toBeSigned = EncodeSignatureStructure(protectedHeader, payload);
        byte[]? signature = signer.Sign(toBeSigned);
        ValidateSignature(algorithm, signature);
        byte[]? token = timestampClient is null ? null : RequestTimestamp(timestampClient, algorithm, protectedHeader, signature);
        return new CoseSignatureParts(protectedHeader, signature, token);
    }

    /// <summary>
    /// Creates parts with the real protected header and an all-zero signature of the size the algorithm gives (for RSA,
    /// that of a 2048-bit key, the smallest allowed), without calling the key operation: a placeholder that is as large
    /// as the signature will be, for reserving space.
    /// </summary>
    internal static CoseSignatureParts CreatePlaceholderParts(IProvenanceSigner signer)
    {
        ArgumentNullException.ThrowIfNull(signer);
        ProvenanceSigningAlgorithm algorithm = signer.Algorithm;
        byte[] protectedHeader = CreateProtectedHeader(signer);
        int length = GetFixedSignatureLength(algorithm);
        return new CoseSignatureParts(protectedHeader, new byte[length == 0 ? MinimumRsaSignatureLength : length], null);
    }

    private static byte[] CreateProtectedHeader(IProvenanceSigner signer)
    {
        long algorithmId = GetCoseAlgorithmId(signer.Algorithm);
        IReadOnlyList<ReadOnlyMemory<byte>> chain = signer.CertificateChain
            ?? throw new InvalidOperationException("The signer has no certificate chain.");
        return EncodeProtectedHeader(algorithmId, chain);
    }

    private static byte[] RequestTimestamp(
        ITimestampClient client,
        ProvenanceSigningAlgorithm algorithm,
        byte[] protectedHeader,
        byte[] signature)
    {
        // C2PA "Time-stamps", version 2: the payload is the whole serialized bstr of the signature (major type and length
        // included), the stamped value is the hash of the RFC 9052 section 4.4 ToBeSigned with context CounterSignature,
        // and the hash is the one of the claim signature where possible.
        byte[] payload = CborCodec.Encode(CborValue.FromByteString(signature));
        byte[] toBeSigned = CborCodec.Encode(
            CborValue.CreateArray(
            [
                CborValue.FromText(CounterSignatureContext),
                CborValue.FromByteString(protectedHeader),
                CborValue.FromByteString(ReadOnlyMemory<byte>.Empty),
                CborValue.FromByteString(payload),
            ]));

        (HashAlgorithmName name, string oid, byte[] digest) = algorithm switch
        {
            ProvenanceSigningAlgorithm.ES256 or ProvenanceSigningAlgorithm.PS256 => (HashAlgorithmName.SHA256, "2.16.840.1.101.3.4.2.1", SHA256.HashData(toBeSigned)),
            ProvenanceSigningAlgorithm.ES384 or ProvenanceSigningAlgorithm.PS384 => (HashAlgorithmName.SHA384, "2.16.840.1.101.3.4.2.2", SHA384.HashData(toBeSigned)),
            _ => (HashAlgorithmName.SHA512, "2.16.840.1.101.3.4.2.3", SHA512.HashData(toBeSigned)),
        };

        byte[]? token = client.GetTimestampToken(new TimestampRequest(name, oid, digest));
        if (token is null || token.Length < 2 || token[0] != 0x30)
        {
            throw new InvalidOperationException("The time-stamp client must return a DER-encoded RFC 3161 TimeStampToken (a CMS ContentInfo, which starts with a SEQUENCE).");
        }

        return token;
    }

    /// <summary>Gets the COSE algorithm identifier of an algorithm (RFC 9053 tables 1 and 4: -7, -35, -36, -37, -38, -39).</summary>
    internal static long GetCoseAlgorithmId(ProvenanceSigningAlgorithm algorithm)
    {
        return algorithm switch
        {
            ProvenanceSigningAlgorithm.ES256 => -7,
            ProvenanceSigningAlgorithm.ES384 => -35,
            ProvenanceSigningAlgorithm.ES512 => -36,
            ProvenanceSigningAlgorithm.PS256 => -37,
            ProvenanceSigningAlgorithm.PS384 => -38,
            ProvenanceSigningAlgorithm.PS512 => -39,
            _ => throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"The signer reports an unknown algorithm ({(int)algorithm}).")),
        };
    }

    /// <summary>Gets the length of an ECDSA signature in IEEE P1363 form, or 0 for the RSA algorithms (the length is the modulus length).</summary>
    internal static int GetFixedSignatureLength(ProvenanceSigningAlgorithm algorithm)
    {
        return algorithm switch
        {
            ProvenanceSigningAlgorithm.ES256 => 64,
            ProvenanceSigningAlgorithm.ES384 => 96,
            ProvenanceSigningAlgorithm.ES512 => 132,
            _ => 0,
        };
    }

    private static byte[] EncodeProtectedHeader(long algorithmId, IReadOnlyList<ReadOnlyMemory<byte>> chain)
    {
        if (chain.Count == 0)
        {
            throw new InvalidOperationException("The signer has no certificate chain; C2PA signatures need at least the signing certificate.");
        }

        // RFC 9360: a single certificate is a byte string, several are an array of byte strings, signing certificate first.
        CborValue x5chain;
        if (chain.Count == 1)
        {
            ReadOnlyMemory<byte> only = chain[0];
            ValidateCertificate(only);
            x5chain = CborValue.FromByteString(only);
        }
        else
        {
            List<CborValue> certificates = new(chain.Count);
            foreach (ReadOnlyMemory<byte> certificate in chain)
            {
                ValidateCertificate(certificate);
                certificates.Add(CborValue.FromByteString(certificate));
            }

            x5chain = CborValue.CreateArray(certificates);
        }

        // The codec orders the map keys (1 before 33), so the bytes are deterministic.
        return CborCodec.Encode(
            CborValue.CreateMap(
            [
                new KeyValuePair<CborValue, CborValue>(CborValue.FromInteger(AlgorithmLabel), CborValue.FromInteger(algorithmId)),
                new KeyValuePair<CborValue, CborValue>(CborValue.FromInteger(X5ChainLabel), x5chain),
            ]));
    }

    private static void ValidateCertificate(ReadOnlyMemory<byte> certificate)
    {
        // A DER certificate is a SEQUENCE (0x30).
        if (certificate.IsEmpty || certificate.Span[0] != 0x30)
        {
            throw new InvalidOperationException("The certificate chain must hold DER-encoded X.509 certificates.");
        }
    }

    internal static byte[] EncodeSignatureStructure(byte[] protectedHeader, ReadOnlySpan<byte> payload)
    {
        // RFC 9052 section 4.4: ["Signature1", body_protected, external_aad, payload].
        return CborCodec.Encode(
            CborValue.CreateArray(
            [
                CborValue.FromText(SignatureContext),
                CborValue.FromByteString(protectedHeader),
                CborValue.FromByteString(ReadOnlyMemory<byte>.Empty),
                CborValue.FromByteString(payload.ToArray()),
            ]));
    }

    private static void ValidateSignature(ProvenanceSigningAlgorithm algorithm, byte[]? signature)
    {
        if (signature is null || signature.Length == 0)
        {
            throw new InvalidOperationException("The signer returned no signature.");
        }

        int expected = GetFixedSignatureLength(algorithm);
        if (expected != 0 && signature.Length != expected)
        {
            throw new InvalidOperationException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{algorithm} signatures are {expected} bytes (IEEE P1363 r || s, not ASN.1 DER); the signer returned {signature.Length} bytes."));
        }
    }
}
