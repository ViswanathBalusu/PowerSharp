// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PowerSharp.Tests.Vba.Signatures;

/// <summary>
/// Builds stored VBA signatures from the text of [MS-OSHARED] 2.3.2, with an ASN.1 writer and not with the CMS classes that the library reads them with. A property that is set
/// makes the signature differ from a good one in that one point.
/// </summary>
internal sealed class VbaTestSigner
{
    internal const string Md5 = "1.2.840.113549.2.5";
    internal const string Sha1 = "1.3.14.3.2.26";
    internal const string Sha256 = "2.16.840.1.101.3.4.2.1";
    internal const string UnknownHash = "1.2.3.4.5";

    private const string SpcIndirectData = "1.3.6.1.4.1.311.2.1.4";
    private const string Data = "1.2.840.113549.1.7.1";

    /// <summary>The time in the countersignature, before the certificate of <see cref="Expired"/> ends.</summary>
    internal static readonly DateTimeOffset StampTime = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>A certificate that may sign code and ended in April 2026.</summary>
    internal static readonly X509Certificate2 Expired = Certificate("CN=PowerSharp Test Expired", new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero), "1.3.6.1.5.5.7.3.3");

    /// <summary>A certificate that may only identify a server.</summary>
    internal static readonly X509Certificate2 ServerOnly = Certificate("CN=PowerSharp Test Server", new DateTimeOffset(2031, 1, 1, 0, 0, 0, TimeSpan.Zero), "1.3.6.1.5.5.7.3.1");

    internal required X509Certificate2 Signer { get; init; }

    internal string ContentHash { get; init; } = Sha256;

    internal string SignerHash { get; init; } = Sha256;

    /// <summary>The second form of the signed content: the structure is DER, or packed numbers when <see cref="IsPacked"/> is set.</summary>
    internal bool IsSecondForm { get; init; }

    internal bool IsPacked { get; init; }

    internal string ContentType { get; init; } = SpcIndirectData;

    internal bool HasAttributes { get; init; } = true;

    internal bool HasCertificate { get; init; } = true;

    internal bool IsValueDamaged { get; init; }

    /// <summary>The certificate of the serialized store, or <see langword="null"/> for no store.</summary>
    internal X509Certificate2? Stored { get; init; }

    internal X509Certificate2? CounterSigner { get; init; }

    internal bool IsCounterDigestWrong { get; init; }

    /// <summary>Makes the attribute with an RFC 3161 token from the signature value.</summary>
    internal Func<byte[], byte[]>? Token { get; init; }

    internal bool HasBlobHeader { get; init; } = true;

    internal byte[] Sign(byte[] digest)
    {
        return Blob(Cms(Content(digest)));
    }

    private byte[] Blob(byte[] cms)
    {
        byte[] store = Stored is null ? [] : Store(Stored.RawData);
        const int Info = 8;
        const int Fixed = 36;
        int signatureOffset = Info + Fixed;
        int storeOffset = signatureOffset + cms.Length;
        int nameOffset = storeOffset + store.Length;
        byte[] info = [.. U32(cms.Length), .. U32(signatureOffset), .. U32(store.Length), .. U32(store.Length == 0 ? 0 : storeOffset), .. U32(0), .. U32(nameOffset), .. U32(0), .. U32(0), .. U32(nameOffset + 2), .. cms, .. store, 0, 0, 0, 0];
        byte[] padding = new byte[(4 - (info.Length % 4)) % 4];
        return HasBlobHeader ? [.. U32(info.Length + padding.Length), .. U32(Info), .. info, .. padding] : info;
    }

    // One property of the certificate, the certificate, the end marker.
    private static byte[] Store(byte[] certificate)
    {
        return [.. U32(0), .. U32(0x54524543), .. U32(3), .. U32(1), .. U32(2), 0xAA, 0xBB, .. U32(0x20), .. U32(1), .. U32(certificate.Length), .. certificate, .. new byte[12]];
    }

    private byte[] Content(byte[] digest)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(IsSecondForm ? "1.3.6.1.4.1.311.2.1.31" : "1.3.6.1.4.1.311.2.1.29");
                using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
                {
                    writer.WriteOctetString([]);
                }
            }

            using (writer.PushSequence())
            {
                Algorithm(writer, ContentHash);
                writer.WriteOctetString(IsSecondForm ? SourceHash(digest) : digest);
            }
        }

        return writer.Encode();
    }

    private byte[] SourceHash(byte[] digest)
    {
        if (IsPacked)
        {
            byte[] name = [.. System.Text.Encoding.ASCII.GetBytes(ContentHash), 0];
            return [.. U32(name.Length), .. U32(0), .. U32(digest.Length), .. U32(24), .. U32(0), .. U32(24 + name.Length), .. name, .. digest];
        }

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            foreach (int number in (int[])[9, 0, digest.Length, 24, 0, 33])
            {
                writer.WriteInteger(number);
            }

            writer.WriteObjectIdentifier(ContentHash);
            writer.WriteOctetString([]);
            writer.WriteOctetString(digest);
        }

        return writer.Encode();
    }

    private byte[] Cms(byte[] content)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier("1.2.840.113549.1.7.2");
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
            using (writer.PushSequence())
            {
                writer.WriteInteger(1);
                using (writer.PushSetOf())
                {
                    Algorithm(writer, SignerHash);
                }

                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(ContentType);
                    using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
                    {
                        if (ContentType == SpcIndirectData)
                        {
                            writer.WriteEncodedValue(content);
                        }
                        else
                        {
                            writer.WriteOctetString(content);
                        }
                    }
                }

                using (writer.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 0)))
                {
                    if (HasCertificate)
                    {
                        writer.WriteEncodedValue(Signer.RawData);
                    }

                    if (CounterSigner is not null)
                    {
                        writer.WriteEncodedValue(CounterSigner.RawData);
                    }
                }

                using (writer.PushSetOf())
                {
                    // PKCS #7 section 9.3: the digest is over the content without its tag and length.
                    AsnDecoder.ReadEncodedValue(content, AsnEncodingRules.DER, out int offset, out int length, out _);
                    writer.WriteEncodedValue(SignerInfo(Signer, SignerHash, Hash(SignerHash, content.AsSpan(offset, length)), ContentType, null, isOuter: true));
                }
            }
        }

        return writer.Encode();
    }

    private byte[] SignerInfo(X509Certificate2 certificate, string hash, byte[] digest, string contentType, DateTimeOffset? time, bool isOuter)
    {
        byte[] attributes = Attributes(digest, contentType, time);
        using RSA key = certificate.GetRSAPrivateKey()!;
        var name = new HashAlgorithmName(hash switch { Md5 => "MD5", Sha1 => "SHA1", _ => "SHA256" });
        bool isSigned = HasAttributes || !isOuter;
        byte[] value = key.SignHash(isSigned ? Hash(hash, attributes) : digest, name, RSASignaturePadding.Pkcs1);
        byte[] countered = Hash(Sha256, value);
        if (isOuter && IsValueDamaged)
        {
            value[5] ^= 1;
        }

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(1);
            using (writer.PushSequence())
            {
                writer.WriteEncodedValue(certificate.IssuerName.RawData);
                writer.WriteInteger(certificate.SerialNumberBytes.Span);
            }

            Algorithm(writer, hash);
            if (isSigned)
            {
                byte[] tagged = [.. attributes];
                tagged[0] = 0xA0;
                writer.WriteEncodedValue(tagged);
            }

            Algorithm(writer, "1.2.840.113549.1.1.1");
            writer.WriteOctetString(value);
            if (isOuter && (CounterSigner is not null || Token is not null))
            {
                using (writer.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 1)))
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(CounterSigner is null ? "1.3.6.1.4.1.311.3.3.1" : "1.2.840.113549.1.9.6");
                    using (writer.PushSetOf())
                    {
                        if (IsCounterDigestWrong)
                        {
                            countered[0] ^= 1;
                        }

                        writer.WriteEncodedValue(CounterSigner is null ? Token!(value) : SignerInfo(CounterSigner, Sha256, countered, Data, StampTime, isOuter: false));
                    }
                }
            }
        }

        return writer.Encode();
    }

    private static byte[] Attributes(byte[] digest, string contentType, DateTimeOffset? time)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSetOf())
        {
            Attribute(writer, "1.2.840.113549.1.9.3", () => writer.WriteObjectIdentifier(contentType));
            Attribute(writer, "1.2.840.113549.1.9.4", () => writer.WriteOctetString(digest));
            if (time is { } stamp)
            {
                Attribute(writer, "1.2.840.113549.1.9.5", () => writer.WriteUtcTime(stamp));
            }
        }

        return writer.Encode();
    }

    private static void Attribute(AsnWriter writer, string oid, Action value)
    {
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(oid);
            using (writer.PushSetOf())
            {
                value();
            }
        }
    }

    private static void Algorithm(AsnWriter writer, string oid)
    {
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(oid);
            writer.WriteNull();
        }
    }

    internal static byte[] Hash(string oid, ReadOnlySpan<byte> data)
    {
#pragma warning disable CA5350, CA5351 // The old schemes are signed with these, and the tests need such signatures.
        return oid switch
        {
            Md5 => MD5.HashData(data),
            Sha1 => SHA1.HashData(data),
            _ => SHA256.HashData(data),
        };
#pragma warning restore CA5350, CA5351
    }

    private static X509Certificate2 Certificate(string name, DateTimeOffset end, string usage)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(name, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], critical: false));
        return request.CreateSelfSigned(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), end);
    }

    private static byte[] U32(int value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }
}
