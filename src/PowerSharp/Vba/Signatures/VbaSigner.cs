// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Formats.Asn1;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Vba.Dir;

namespace PowerSharp.Vba.Signatures;

/// <summary>One new signature of a project.</summary>
/// <param name="Scheme">The scheme.</param>
/// <param name="Data">The <c>DigSigBlob</c>: the bytes of the stream or the part.</param>
internal sealed record VbaNewSignature(VbaSignatureScheme Scheme, byte[] Data);

/// <summary>A signed project.</summary>
/// <param name="Project">The compound file without any signature stream.</param>
/// <param name="HadStreams">Whether the project came with signature streams, which <paramref name="Project"/> no longer has.</param>
/// <param name="Signatures">The new signatures.</param>
internal sealed record VbaSignedProject(byte[] Project, bool HadStreams, IReadOnlyList<VbaNewSignature> Signatures)
{
    /// <summary>Puts the signatures into the project as streams, as a binary file has them.</summary>
    /// <param name="scope">The operation.</param>
    /// <returns>The compound file.</returns>
    internal byte[] WithStreams(OperationScope scope)
    {
        using var file = CompoundFile.Open(new MemoryStream(Project, writable: false), scope);
        foreach (VbaNewSignature signature in Signatures)
        {
            file.Root.AddStream(VbaSignatureLocator.StreamOf(signature.Scheme)).SetContent(signature.Data);
        }

        return VbaSigner.Save(file, scope);
    }
}

/// <summary>
/// Signs a VBA project (T33.11.01, FR-VBA-126): the content hash of the agile and of the V3 scheme over the project as it is written (<see cref="VbaContentHasher"/>), each in a PKCS #7
/// signature with an <c>SpcIndirectDataContentV2</c>, inside a <c>DigSigBlob</c> with the certificate ([MS-OSHARED] 2.3.2).
/// </summary>
/// <remarks>
/// <para>
/// <b>No legacy signature.</b> The security considerations of [MS-OSHARED] for VBA signatures require an MD5 hash of the project in the first scheme, whatever algorithm signs it. New
/// signatures use SHA-256 or stronger, so that scheme is not written.
/// </para>
/// <para>
/// <b>Not an <c>OCTET STRING</c>.</b> <c>SignedCms</c> wraps the content of a new signature as CMS does; PKCS #7, which the format names, has the structure itself there. So the
/// structure is written here, and only the signature value comes from <see cref="SignatureAlgorithmSelector"/>.
/// </para>
/// <para>
/// <b>Open questions.</b> No signature that Office made was available, and none of these was opened in PowerPoint. Three points of the text have more than one reading:
/// the values of the <c>PROJECT</c> stream are hashed without their quotation marks (see <see cref="VbaContentHasher"/>); <c>SigDataV1Serialized</c> is DER, as its section says,
/// although its sizes and offsets look like those of a packed structure; and they count whole DER elements.
/// </para>
/// </remarks>
internal static class VbaSigner
{
    private const string SignedDataOid = "1.2.840.113549.1.7.2";
    private const string SpcIndirectDataOid = "1.3.6.1.4.1.311.2.1.4";
    private const string SigFormatDescriptorOid = "1.3.6.1.4.1.311.2.1.31";
    private const string ContentTypeOid = "1.2.840.113549.1.9.3";
    private const string MessageDigestOid = "1.2.840.113549.1.9.4";
    private const string CodeSigningOid = "1.3.6.1.5.5.7.3.3";
    private const uint StoreFileType = 0x54524543;
    private const uint StoreCertificateId = 0x20;

    private static readonly VbaSignatureScheme[] s_schemes = [VbaSignatureScheme.Agile, VbaSignatureScheme.V3];

    /// <summary>Checks that a request can be carried out.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The method that signs.</returns>
    /// <exception cref="ArgumentException">The certificate has no private key that can sign, or may not sign code; the message names it.</exception>
    internal static XmlSignatureMethod RequireSignable(VbaSignatureRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        X509Certificate2 certificate = request.Certificate;
        if (!certificate.HasPrivateKey)
        {
            throw SignatureAlgorithmSelector.Refused(certificate, "has no accessible private key");
        }

        if (!VbaSignatureVerifier.MayBeUsedFor(certificate, CodeSigningOid, isRequired: false))
        {
            throw SignatureAlgorithmSelector.Refused(certificate, "may not sign code, so no program would accept its signature of a VBA project");
        }

        return SignatureAlgorithmSelector.Select(certificate, SignatureAlgorithmChoice.Auto, request.Hash);
    }

    /// <summary>Signs a project.</summary>
    /// <param name="project">The compound file of the project, as it is to be written. Signatures that it has are left out.</param>
    /// <param name="request">The request.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The project and its signatures.</returns>
    /// <exception cref="ArgumentException">The request cannot be carried out.</exception>
    /// <exception cref="CorruptDocumentException">The project cannot be read, so there is no hash of its content.</exception>
    internal static VbaSignedProject Sign(byte[] project, VbaSignatureRequest request, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scope);
        XmlSignatureMethod method = RequireSignable(request);
        using Stream stream = new MemoryStream(project, writable: false);
        using var file = CompoundFile.Open(stream, scope);
        bool hadStreams = RemoveStreams(file.Root);
        VbaProjectStorage? storage = VbaProjectReader.Map(file, stream);
        if (storage is null)
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.DirRecordOverrunsStream;
            var location = new DiagnosticLocation(PartName: DirStreamReader.DefaultPartName);
            scope.Diagnostics.ReportAndThrow(
                descriptor,
                new CorruptDocumentException(descriptor.Code, "The compound file has no VBA storage with a dir stream, so there is no VBA project to sign.", location),
                location);
        }

        var signatures = new List<VbaNewSignature>(s_schemes.Length);
        foreach (VbaSignatureScheme scheme in s_schemes)
        {
            // The last reading of the scheme is the one without quotation marks; the agile scheme has one.
            byte[] digest = VbaContentHasher.Compute(storage, scheme, request.Hash, scope).Digests[^1];
            signatures.Add(new VbaNewSignature(scheme, BuildBlob(BuildSignedData(BuildContent(digest, method.Digest), request.Certificate, method), request.Certificate.RawData)));
        }

        return new VbaSignedProject(hadStreams ? Save(file, scope) : project, hadStreams, signatures);
    }

    /// <summary>Writes a compound file to memory.</summary>
    /// <param name="file">The file.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Save(CompoundFile file, OperationScope scope)
    {
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static bool RemoveStreams(CfbStorage root)
    {
        var names = new List<string>();
        foreach (CfbEntry entry in root.Entries)
        {
            if (entry is CfbStreamEntry && VbaSignatureLocator.SchemeOfStream(entry.Name) is not null)
            {
                names.Add(entry.Name);
            }
        }

        foreach (string name in names)
        {
            _ = root.Remove(name);
        }

        return names.Count > 0;
    }

    // SpcIndirectDataContentV2 ([MS-OSHARED] 2.3.2.4.3.2).
    private static byte[] BuildContent(byte[] digest, DigestAlgorithm algorithm)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(SigFormatDescriptorOid);
                using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
                {
                    writer.WriteOctetString(BuildFormatDescriptor());
                }
            }

            using (writer.PushSequence())
            {
                WriteAlgorithm(writer, OidOf(algorithm), hasNull: true);
                writer.WriteOctetString(BuildSourceHash(digest, OidOf(algorithm)));
            }
        }

        return writer.Encode();
    }

    // SigFormatDescriptorV1: its own size, version 1, format 1. Three numbers of one byte each have 11 bytes with the header.
    private static byte[] BuildFormatDescriptor()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(11);
            writer.WriteInteger(1);
            writer.WriteInteger(1);
        }

        return writer.Encode();
    }

    // SigDataV1Serialized: the sizes and offsets of the three fields that follow them. All are below 128, so each number has 3 bytes and the header of the sequence 2.
    private static byte[] BuildSourceHash(byte[] digest, string oid)
    {
        const int Header = 2;
        const int Numbers = 6 * 3;
        var identifier = new AsnWriter(AsnEncodingRules.DER);
        identifier.WriteObjectIdentifier(oid);
        int identifierSize = identifier.GetEncodedLength();
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(identifierSize);
            writer.WriteInteger(0);
            writer.WriteInteger(Header + digest.Length);
            writer.WriteInteger(Header + Numbers);
            writer.WriteInteger(0);
            writer.WriteInteger(Header + Numbers + identifierSize + Header);
            writer.WriteObjectIdentifier(oid);
            writer.WriteOctetString([]);
            writer.WriteOctetString(digest);
        }

        return writer.Encode();
    }

    // SignedData of PKCS #7 with the constraints of [MS-OSHARED] 2.3.2.4.1 and 2.3.2.4.2.
    private static byte[] BuildSignedData(byte[] content, X509Certificate2 certificate, XmlSignatureMethod method)
    {
        string digestOid = OidOf(method.Digest);
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(SignedDataOid);
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
            using (writer.PushSequence())
            {
                writer.WriteInteger(1);
                using (writer.PushSetOf())
                {
                    WriteAlgorithm(writer, digestOid, hasNull: true);
                }

                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(SpcIndirectDataOid);
                    using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
                    {
                        writer.WriteEncodedValue(content);
                    }
                }

                using (writer.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 0)))
                {
                    writer.WriteEncodedValue(certificate.RawData);
                }

                using (writer.PushSetOf())
                {
                    WriteSignerInfo(writer, content, certificate, method, digestOid);
                }
            }
        }

        return writer.Encode();
    }

    private static void WriteSignerInfo(AsnWriter writer, byte[] content, X509Certificate2 certificate, XmlSignatureMethod method, string digestOid)
    {
        // PKCS #7 section 9.3: the digest is over the content without its tag and length, and the signature over the attributes as a SET.
        _ = AsnDecoder.ReadEncodedValue(content, AsnEncodingRules.DER, out int offset, out int length, out _);
        byte[] attributes = BuildAttributes(method.Digest.HashData(content.AsSpan(offset, length).ToArray()));
        byte[] value = SignatureAlgorithmSelector.Sign(certificate, method, method.Digest.HashData(attributes));
        using (writer.PushSequence())
        {
            writer.WriteInteger(1);
            using (writer.PushSequence())
            {
                writer.WriteEncodedValue(certificate.IssuerName.RawData);
                writer.WriteInteger(certificate.SerialNumberBytes.Span);
            }

            WriteAlgorithm(writer, digestOid, hasNull: true);

            // In the SignerInfo the SET has the implicit tag [0].
            byte[] tagged = [.. attributes];
            tagged[0] = 0xA0;
            writer.WriteEncodedValue(tagged);
            bool isEcdsa = method.Kind == SignatureKeyKind.Ecdsa;
            WriteAlgorithm(writer, isEcdsa ? EcdsaOidOf(method.Digest) : SignatureAlgorithms.RsaOid, hasNull: !isEcdsa);
            writer.WriteOctetString(isEcdsa ? ToDer(value) : value);
        }
    }

    private static byte[] BuildAttributes(byte[] digest)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSetOf())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(ContentTypeOid);
                using (writer.PushSetOf())
                {
                    writer.WriteObjectIdentifier(SpcIndirectDataOid);
                }
            }

            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(MessageDigestOid);
                using (writer.PushSetOf())
                {
                    writer.WriteOctetString(digest);
                }
            }
        }

        return writer.Encode();
    }

    // XML signatures have r and s one after the other, CMS has them in a sequence (RFC 5753 section 7.2).
    private static byte[] ToDer(byte[] value)
    {
        int half = value.Length / 2;
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(new BigInteger(value.AsSpan(0, half), isUnsigned: true, isBigEndian: true));
            writer.WriteInteger(new BigInteger(value.AsSpan(half), isUnsigned: true, isBigEndian: true));
        }

        return writer.Encode();
    }

    // DigSigBlob with a DigSigInfoSerialized ([MS-OSHARED] 2.3.2.1 and 2.3.2.2). The offsets count from the start of the blob.
    private static byte[] BuildBlob(byte[] signature, byte[] certificate)
    {
        const int BlobHeader = 8;
        const int Fixed = 9 * sizeof(uint);

        // VBASigSerializedCertStore: version, type, one certificate without properties, the end marker of 12 bytes.
        const int StoreFrame = (2 * sizeof(uint)) + (3 * sizeof(uint)) + 12;

        // Two empty strings end the structure, each one null character.
        const int Strings = 2 * sizeof(char);
        int signatureOffset = BlobHeader + Fixed;
        int storeOffset = signatureOffset + signature.Length;
        int storeSize = StoreFrame + certificate.Length;
        int nameOffset = storeOffset + storeSize;
        int infoSize = (Fixed + signature.Length + storeSize + Strings + 3) & ~3;
        byte[] blob = new byte[BlobHeader + infoSize];
        Write(0, infoSize);
        Write(4, BlobHeader);
        Write(8, signature.Length);
        Write(12, signatureOffset);
        Write(16, storeSize);
        Write(20, storeOffset);
        Write(28, nameOffset);
        Write(40, nameOffset + sizeof(char));
        signature.CopyTo(blob, signatureOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(blob.AsSpan(storeOffset + 4), StoreFileType);
        BinaryPrimitives.WriteUInt32LittleEndian(blob.AsSpan(storeOffset + 8), StoreCertificateId);
        Write(storeOffset + 12, 1);
        Write(storeOffset + 16, certificate.Length);
        certificate.CopyTo(blob, storeOffset + 20);
        return blob;

        void Write(int offset, int value)
        {
            BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(offset), value);
        }
    }

    private static void WriteAlgorithm(AsnWriter writer, string oid, bool hasNull)
    {
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(oid);
            if (hasNull)
            {
                writer.WriteNull();
            }
        }
    }

    private static string OidOf(DigestAlgorithm algorithm)
    {
        return algorithm.SizeInBytes switch { 32 => "2.16.840.1.101.3.4.2.1", 48 => "2.16.840.1.101.3.4.2.2", _ => "2.16.840.1.101.3.4.2.3" };
    }

    private static string EcdsaOidOf(DigestAlgorithm algorithm)
    {
        return algorithm.SizeInBytes switch { 32 => "1.2.840.10045.4.3.2", 48 => "1.2.840.10045.4.3.3", _ => "1.2.840.10045.4.3.4" };
    }
}
