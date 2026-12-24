// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Formats.Asn1;
using PowerSharp.Security;

namespace PowerSharp.Vba.Signatures;

/// <summary>The hash of the project that a signature holds ([MS-OSHARED] 2.3.2.4.3).</summary>
/// <param name="AlgorithmOid">The identifier of the hash algorithm.</param>
/// <param name="Digest">The hash.</param>
internal sealed record VbaSignedDigest(string AlgorithmOid, byte[] Digest);

/// <summary>
/// The stored form of a VBA project signature: a <c>DigSigBlob</c> or the <c>DigSigInfoSerialized</c> inside it ([MS-OSHARED] 2.3.2.1 and 2.3.2.2), which holds the
/// CMS signature and a serialized certificate store (2.3.2.5).
/// </summary>
/// <remarks>Nothing here is trusted: a size or offset that does not fit gives no blob, and what is read is checked against the signature afterwards.</remarks>
internal sealed class VbaSignatureBlob
{
    private const int BlobHeaderBytes = 8;
    private const int InfoHeaderBytes = 36;
    private const int MaxStoreCertificates = 16;
    private const uint StoreFileType = 0x54524543;
    private const uint StoreCertificateId = 0x20;

    // SpcAttributeTypeAndOptionalValue.type: a digest, or the descriptor of the second form, whose digest is a structure.
    private const string SecondFormOid = "1.3.6.1.4.1.311.2.1.31";

    private VbaSignatureBlob(ReadOnlyMemory<byte> signature, IReadOnlyList<byte[]> certificates)
    {
        Signature = signature;
        Certificates = certificates;
    }

    /// <summary>Gets the PKCS #7 <c>SignedData</c>.</summary>
    internal ReadOnlyMemory<byte> Signature { get; }

    /// <summary>Gets the certificates of the serialized store, in DER.</summary>
    internal IReadOnlyList<byte[]> Certificates { get; }

    /// <summary>Reads a stored signature.</summary>
    /// <param name="data">The bytes of the stream or part.</param>
    /// <returns>The blob, or <see langword="null"/> when the bytes are not one.</returns>
    internal static VbaSignatureBlob? Read(ReadOnlyMemory<byte> data)
    {
        ReadOnlySpan<byte> bytes = data.Span;
        if (bytes.Length < InfoHeaderBytes)
        {
            return null;
        }

        // The offsets count from the start of the DigSigBlob. A signature that is stored without its header still counts the eight bytes of it.
        bool hasHeader = U32(bytes, 4) == BlobHeaderBytes;
        int info = hasHeader ? BlobHeaderBytes : 0;
        long origin = hasHeader ? 0 : -BlobHeaderBytes;
        if (bytes.Length < info + InfoHeaderBytes)
        {
            return null;
        }

        if (!hasHeader && U32(bytes, 4) == InfoHeaderBytes)
        {
            origin = 0;
        }

        if (Slice(data, origin + U32(bytes, info + 4), U32(bytes, info)) is not { Length: > 0 } signature)
        {
            return null;
        }

        uint storeSize = U32(bytes, info + 8);
        if (storeSize == 0)
        {
            return new VbaSignatureBlob(signature, []);
        }

        return Slice(data, origin + U32(bytes, info + 12), storeSize) is { } store && ReadStore(store.Span) is { } certificates
            ? new VbaSignatureBlob(signature, certificates)
            : null;
    }

    /// <summary>Reads the <c>SpcIndirectDataContent</c> or <c>SpcIndirectDataContentV2</c> that a signature signs.</summary>
    /// <param name="content">The content of the <c>SignedData</c>.</param>
    /// <returns>The digest of the project, or <see langword="null"/> when the content is something else.</returns>
    internal static VbaSignedDigest? ReadDigest(ReadOnlyMemory<byte> content)
    {
        try
        {
            AsnReader root = new AsnReader(content, AsnEncodingRules.BER).ReadSequence();
            AsnReader type = root.ReadSequence();
            string form = type.ReadObjectIdentifier();
            AsnReader info = root.ReadSequence();
            string algorithm = info.ReadSequence().ReadObjectIdentifier();
            byte[] digest = info.ReadOctetString();
            info.ThrowIfNotEmpty();
            root.ThrowIfNotEmpty();
            return string.Equals(form, SecondFormOid, StringComparison.Ordinal) ? ReadSourceHash(digest, algorithm) : new VbaSignedDigest(algorithm, digest);
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    // SigDataV1Serialized. [MS-OSHARED] 2.3.2.4.3.2 calls it DER, and gives it sizes and offsets that only a packed structure of 32-bit numbers needs: both are read. What is read
    // wrongly cannot pass, because the hash that comes out has to be that of the project.
    private static VbaSignedDigest? ReadSourceHash(byte[] data, string algorithm)
    {
        try
        {
            AsnReader fields = new AsnReader(data, AsnEncodingRules.BER).ReadSequence();
            for (int i = 0; i < 6; i++)
            {
                _ = fields.ReadInteger();
            }

            string named = fields.ReadObjectIdentifier();
            byte[]? last = null;
            while (fields.HasData)
            {
                last = fields.ReadOctetString();
            }

            return last is null ? null : new VbaSignedDigest(named, last);
        }
        catch (AsnContentException)
        {
            // Not DER: the packed form below.
        }

        const int Header = 6 * sizeof(uint);
        return data.Length >= Header && Slice(data, U32(data, 20), U32(data, 8)) is { Length: > 0 } hash
            ? new VbaSignedDigest(algorithm, hash.ToArray())
            : null;
    }

    // VBASigSerializedCertStore: the entries up to the end marker; the properties of a certificate are skipped.
    private static List<byte[]>? ReadStore(ReadOnlySpan<byte> store)
    {
        if (store.Length < BlobHeaderBytes || U32(store, 0) != 0 || U32(store, 4) != StoreFileType)
        {
            return null;
        }

        var certificates = new List<byte[]>();
        ReadOnlySpan<byte> rest = store[BlobHeaderBytes..];
        while (rest.Length >= sizeof(uint))
        {
            uint id = U32(rest, 0);
            if (id == 0)
            {
                return certificates;
            }

            const int EntryHeader = 3 * sizeof(uint);
            if (rest.Length < EntryHeader || U32(rest, 8) is var length && length > (uint)(rest.Length - EntryHeader))
            {
                return null;
            }

            if (id == StoreCertificateId)
            {
                if (length > SecurityLimits.MaxCertificateBytes || certificates.Count == MaxStoreCertificates)
                {
                    return null;
                }

                certificates.Add(rest.Slice(EntryHeader, (int)length).ToArray());
            }

            rest = rest[(EntryHeader + (int)length)..];
        }

        return null;
    }

    private static ReadOnlyMemory<byte>? Slice(ReadOnlyMemory<byte> data, long offset, uint length)
    {
        return offset >= 0 && offset <= data.Length && length <= data.Length - offset ? data.Slice((int)offset, (int)length) : null;
    }

    private static uint U32(ReadOnlySpan<byte> data, int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
    }
}
