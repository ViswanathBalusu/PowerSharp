// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Export.Pdf.Signing;

/// <summary>
/// Builds the CMS of a PAdES signature (spec 27 FR-PDF-463; RFC 5652, ETSI EN 319 122-1): detached <c>SignedData</c> with the certificates of the signer and
/// the signed attributes content-type, message-digest and signing-certificate-v2, and without signing-time, which the signature dictionary has.
/// </summary>
/// <remarks>
/// <see cref="SignedCms"/> hashes its content itself and needs it in one array, so a document of any size is hashed in pieces and the structure is written from its
/// digest. This is also the only way for a key that is elsewhere. <see cref="SignedCms"/> reads the result again for the unsigned attribute, and in the tests.
/// </remarks>
internal static class PadesCmsBuilder
{
    private const string Data = "1.2.840.113549.1.7.1";
    private const string SignedData = "1.2.840.113549.1.7.2";
    private const string ContentType = "1.2.840.113549.1.9.3";
    private const string MessageDigest = "1.2.840.113549.1.9.4";
    private const string SigningCertificateV2 = "1.2.840.113549.1.9.16.2.47";
    private const string SignatureTimestamp = "1.2.840.113549.1.9.16.2.14";
    private const string RsaEncryption = "1.2.840.113549.1.1.1";

    private static readonly Asn1Tag s_context0 = new(TagClass.ContextSpecific, 0);

    /// <summary>Signs a document and builds the CMS.</summary>
    /// <param name="signer">The signer.</param>
    /// <param name="messageDigest">The digest of the signed bytes of the document.</param>
    /// <param name="hash">The hash.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns>The DER <c>ContentInfo</c>, and the signature value in it, which a time-stamp is over.</returns>
    public static async ValueTask<(byte[] Cms, byte[] Signature)> SignAsync(PdfSigner signer, byte[] messageDigest, HashAlgorithmName hash, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(messageDigest);
        byte[] toSign = CryptographicOperations.HashData(hash, WriteAttributes(signer.Certificate, messageDigest, hash, Asn1Tag.SetOf));
        byte[] signature = await signer.SignAsync(toSign, hash, ct).ConfigureAwait(false);
        return (Write(signer, messageDigest, hash, signature), signature);
    }

    /// <summary>Adds the time-stamp over the signature value as an unsigned attribute (FR-PDF-464).</summary>
    /// <param name="cms">The CMS.</param>
    /// <param name="token">The DER time-stamp token.</param>
    /// <returns>The CMS with the token.</returns>
    public static byte[] AddTimestamp(byte[] cms, byte[] token)
    {
        var signed = new SignedCms();
        signed.Decode(cms);
        signed.SignerInfos[0].AddUnsignedAttribute(new AsnEncodedData(new Oid(SignatureTimestamp), token));
        return signed.Encode();
    }

    private static byte[] Write(PdfSigner signer, byte[] messageDigest, HashAlgorithmName hash, byte[] signature)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(SignedData);
            using (writer.PushSequence(s_context0))
            using (writer.PushSequence())
            {
                writer.WriteInteger(1);
                using (writer.PushSetOf())
                {
                    WriteDigestAlgorithm(writer, hash);
                }

                // Detached: the type of the content without the content.
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(Data);
                }

                using (writer.PushSetOf(s_context0))
                {
                    foreach (X509Certificate2 certificate in signer.Certificates)
                    {
                        writer.WriteEncodedValue(certificate.RawDataMemory.Span);
                    }
                }

                using (writer.PushSetOf())
                {
                    WriteSignerInfo(writer, signer.Certificate, messageDigest, hash, signature);
                }
            }
        }

        return writer.Encode();
    }

    private static void WriteSignerInfo(AsnWriter writer, X509Certificate2 certificate, byte[] messageDigest, HashAlgorithmName hash, byte[] signature)
    {
        using (writer.PushSequence())
        {
            writer.WriteInteger(1);
            using (writer.PushSequence())
            {
                writer.WriteEncodedValue(certificate.IssuerName.RawData);
                writer.WriteInteger(certificate.SerialNumberBytes.Span);
            }

            WriteDigestAlgorithm(writer, hash);
            writer.WriteEncodedValue(WriteAttributes(certificate, messageDigest, hash, s_context0));
            using (writer.PushSequence())
            {
                if (certificate.PublicKey.Oid.Value == RsaEncryption)
                {
                    writer.WriteObjectIdentifier(RsaEncryption);
                    writer.WriteNull();
                }
                else
                {
                    writer.WriteObjectIdentifier(Select(hash, "1.2.840.10045.4.3.2", "1.2.840.10045.4.3.3", "1.2.840.10045.4.3.4"));
                }
            }

            writer.WriteOctetString(signature);
        }
    }

    // The signature is over the attributes as a SET OF; the structure has them with a context tag (RFC 5652 section 5.4).
    private static byte[] WriteAttributes(X509Certificate2 certificate, byte[] messageDigest, HashAlgorithmName hash, Asn1Tag tag)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSetOf(tag))
        {
            WriteAttribute(writer, ContentType, static (inner, _) => inner.WriteObjectIdentifier(Data), 0);
            WriteAttribute(writer, MessageDigest, static (inner, digest) => inner.WriteOctetString(digest), messageDigest);
            WriteAttribute(writer, SigningCertificateV2, WriteSigningCertificate, (Certificate: certificate, Hash: hash));
        }

        return writer.Encode();
    }

    private static void WriteAttribute<T>(AsnWriter writer, string type, Action<AsnWriter, T> writeValue, T state)
    {
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(type);
            using (writer.PushSetOf())
            {
                writeValue(writer, state);
            }
        }
    }

    // RFC 5035: SigningCertificateV2 { certs { ESSCertIDv2 { hashAlgorithm DEFAULT sha256, certHash } } }.
    private static void WriteSigningCertificate(AsnWriter writer, (X509Certificate2 Certificate, HashAlgorithmName Hash) signer)
    {
        using (writer.PushSequence())
        using (writer.PushSequence())
        using (writer.PushSequence())
        {
            if (signer.Hash != HashAlgorithmName.SHA256)
            {
                WriteDigestAlgorithm(writer, signer.Hash);
            }

            writer.WriteOctetString(CryptographicOperations.HashData(signer.Hash, signer.Certificate.RawDataMemory.Span));
        }
    }

    private static void WriteDigestAlgorithm(AsnWriter writer, HashAlgorithmName hash)
    {
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(Select(hash, "2.16.840.1.101.3.4.2.1", "2.16.840.1.101.3.4.2.2", "2.16.840.1.101.3.4.2.3"));
        }
    }

    private static string Select(HashAlgorithmName hash, string sha256, string sha384, string sha512)
    {
        return hash == HashAlgorithmName.SHA256 ? sha256 : hash == HashAlgorithmName.SHA384 ? sha384 : sha512;
    }
}
