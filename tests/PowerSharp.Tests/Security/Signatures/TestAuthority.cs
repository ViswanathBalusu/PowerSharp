// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// A certification authority that lives for one test: it issues certificates, revocation lists and OCSP responses. The responses are written here after RFC 6960
/// section 4.2.1 and share nothing with the reader under test.
/// </summary>
internal sealed class TestAuthority : IDisposable
{
    internal static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    internal static readonly DateTimeOffset End = new(2028, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly bool _isEc;
    private readonly HashAlgorithmName _hash;
    private readonly List<X509Certificate2> _issued = [];

    internal TestAuthority(string name = "CN=PowerSharp Test Root", bool isEc = false, HashAlgorithmName? hash = null, X509KeyUsageFlags usage = X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign)
    {
        _isEc = isEc;
        _hash = hash ?? HashAlgorithmName.SHA256;
        CertificateRequest request = Request(name);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, critical: true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));
        Root = request.CreateSelfSigned(Start, End);
    }

    internal X509Certificate2 Root { get; }

    internal static byte Good => 0;

    internal static byte Unknown => 2;

    internal X509Certificate2 Issue(string name, byte serial, DateTimeOffset? end = null, params string[] usages)
    {
        CertificateRequest request = Request(name, out AsymmetricAlgorithm key);
        if (usages.Length > 0)
        {
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([.. usages.Select(static usage => new Oid(usage))], critical: true));
        }

        X509SignatureGenerator generator = Generator(out AsymmetricAlgorithm root);
        using (root)
        using (key)
        using (X509Certificate2 bare = request.Create(Root.SubjectName, generator, Start, end ?? End.AddMonths(-6), [serial]))
        {
            X509Certificate2 result = key is RSA rsa ? bare.CopyWithPrivateKey(rsa) : bare.CopyWithPrivateKey((ECDsa)key);
            _issued.Add(result);
            return result;
        }
    }

    /// <summary>A revocation list, with the certificates and the times from which they are revoked.</summary>
    internal byte[] List(DateTimeOffset thisUpdate, DateTimeOffset nextUpdate, params (X509Certificate2 Certificate, DateTimeOffset Time)[] revoked)
    {
        var builder = new CertificateRevocationListBuilder();
        foreach ((X509Certificate2 certificate, DateTimeOffset time) in revoked)
        {
            builder.AddEntry(certificate, time, X509RevocationReason.KeyCompromise);
        }

        X509SignatureGenerator generator = Generator(out AsymmetricAlgorithm root);
        using (root)
        {
            return builder.Build(Root.SubjectName, generator, 1, nextUpdate, _hash, X509AuthorityKeyIdentifierExtension.CreateFromCertificate(Root, true, false), thisUpdate);
        }
    }

    /// <summary>An empty revocation list with an extension, written after RFC 5280 section 5.1.</summary>
    internal byte[] ListWith(string extension, bool critical, DateTimeOffset thisUpdate)
    {
        using AsymmetricAlgorithm key = KeyOf(Root);
        X509SignatureGenerator generator = GeneratorOf(key);
        var data = new AsnWriter(AsnEncodingRules.DER);
        using (data.PushSequence())
        {
            data.WriteInteger(1);
            data.WriteEncodedValue(generator.GetSignatureAlgorithmIdentifier(_hash));
            data.WriteEncodedValue(Root.SubjectName.RawData);
            data.WriteUtcTime(thisUpdate);
            using (data.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
            using (data.PushSequence())
            using (data.PushSequence())
            {
                data.WriteObjectIdentifier(extension);
                if (critical)
                {
                    data.WriteBoolean(true);
                }

                data.WriteOctetString([0x30, 0]);
            }
        }

        byte[] content = data.Encode();
        var list = new AsnWriter(AsnEncodingRules.DER);
        using (list.PushSequence())
        {
            list.WriteEncodedValue(content);
            list.WriteEncodedValue(generator.GetSignatureAlgorithmIdentifier(_hash));
            list.WriteBitString(generator.SignData(content, _hash));
        }

        return list.Encode();
    }

    /// <summary>An OCSP response about a certificate, signed by this authority or by a responder.</summary>
    internal byte[] Response(
        X509Certificate2 certificate, DateTimeOffset thisUpdate, DateTimeOffset? nextUpdate, byte status = 0, DateTimeOffset? revoked = null, X509Certificate2? responder = null, bool critical = false)
    {
        var data = new AsnWriter(AsnEncodingRules.DER);
        var context0 = new Asn1Tag(TagClass.ContextSpecific, 0);
        var context1 = new Asn1Tag(TagClass.ContextSpecific, 1);
        X509Certificate2 signer = responder ?? Root;
        using (data.PushSequence())
        {
            using (data.PushSequence(context1))
            {
                data.WriteEncodedValue(signer.SubjectName.RawData);
            }

            data.WriteGeneralizedTime(thisUpdate, omitFractionalSeconds: true);
            using (data.PushSequence())
            using (data.PushSequence())
            {
                using (data.PushSequence())
                {
                    using (data.PushSequence())
                    {
                        data.WriteObjectIdentifier("2.16.840.1.101.3.4.2.1");
                    }

                    data.WriteOctetString(SHA256.HashData(Root.SubjectName.RawData));
                    data.WriteOctetString(SHA256.HashData(Root.PublicKey.EncodedKeyValue.RawData));
                    data.WriteInteger(new BigInteger(certificate.SerialNumberBytes.Span, isUnsigned: true, isBigEndian: true));
                }

                if (revoked is { } time)
                {
                    using (data.PushSequence(context1))
                    {
                        data.WriteGeneralizedTime(time, omitFractionalSeconds: true);
                    }
                }
                else
                {
                    data.WriteNull(new Asn1Tag(TagClass.ContextSpecific, status));
                }

                data.WriteGeneralizedTime(thisUpdate, omitFractionalSeconds: true);
                if (nextUpdate is { } next)
                {
                    using (data.PushSequence(context0))
                    {
                        data.WriteGeneralizedTime(next, omitFractionalSeconds: true);
                    }
                }

                if (critical)
                {
                    using (data.PushSequence(context1))
                    using (data.PushSequence())
                    using (data.PushSequence())
                    {
                        data.WriteObjectIdentifier("1.2.3.4");
                        data.WriteBoolean(true);
                        data.WriteOctetString([5, 0]);
                    }
                }
            }
        }

        byte[] content = data.Encode();
        var basic = new AsnWriter(AsnEncodingRules.DER);
        using (basic.PushSequence())
        {
            basic.WriteEncodedValue(content);
            using AsymmetricAlgorithm key = KeyOf(signer);
            X509SignatureGenerator generator = GeneratorOf(key);
            basic.WriteEncodedValue(generator.GetSignatureAlgorithmIdentifier(_hash));
            basic.WriteBitString(generator.SignData(content, _hash));
            if (responder is not null)
            {
                using (basic.PushSequence(context0))
                using (basic.PushSequence())
                {
                    basic.WriteEncodedValue(responder.RawData);
                }
            }
        }

        var response = new AsnWriter(AsnEncodingRules.DER);
        using (response.PushSequence())
        {
            response.WriteEnumeratedValue(ResponseStatus.Successful);
            using (response.PushSequence(context0))
            using (response.PushSequence())
            {
                response.WriteObjectIdentifier("1.3.6.1.5.5.7.48.1.1");
                response.WriteOctetString(basic.Encode());
            }
        }

        return response.Encode();
    }

    public void Dispose()
    {
        Root.Dispose();
        foreach (X509Certificate2 certificate in _issued)
        {
            certificate.Dispose();
        }
    }

    private enum ResponseStatus
    {
        Successful = 0,
    }

    private CertificateRequest Request(string name)
    {
        return Request(name, out _);
    }

    private CertificateRequest Request(string name, out AsymmetricAlgorithm key)
    {
        if (_isEc)
        {
            var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            key = ecdsa;
            return new CertificateRequest(name, ecdsa, _hash);
        }

        var rsa = RSA.Create(2048);
        key = rsa;
        return new CertificateRequest(name, rsa, _hash, RSASignaturePadding.Pkcs1);
    }

    private X509SignatureGenerator Generator(out AsymmetricAlgorithm key)
    {
        key = KeyOf(Root);
        return GeneratorOf(key);
    }

    private static AsymmetricAlgorithm KeyOf(X509Certificate2 certificate)
    {
        return (AsymmetricAlgorithm?)certificate.GetRSAPrivateKey() ?? certificate.GetECDsaPrivateKey()!;
    }

    private static X509SignatureGenerator GeneratorOf(AsymmetricAlgorithm key)
    {
        return key is RSA rsa ? X509SignatureGenerator.CreateForRSA(rsa, RSASignaturePadding.Pkcs1) : X509SignatureGenerator.CreateForECDsa((ECDsa)key);
    }
}
