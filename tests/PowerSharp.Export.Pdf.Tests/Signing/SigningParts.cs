// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PowerSharp.Export.Pdf.Tests.Signing;

/// <summary>Certificates that are made when the tests run and a time-stamping authority in memory. The conformance tests compile this file too.</summary>
internal static class SigningParts
{
    public static readonly DateTimeOffset Now = new(2026, 12, 20, 8, 6, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset s_from = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_to = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static X509Certificate2 Issuer { get; } = CreateIssuer();

    public static X509Certificate2 RsaSigner { get; } = CreateRsa("CN=Test Signer RSA", null);

    public static X509Certificate2 EcSigner { get; } = CreateEc();

    public static X509Certificate2 Authority { get; } = CreateRsa("CN=Test Time Authority", new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.8")], critical: true));

    /// <summary>Gets a certificate with an extension of 4,000 bytes.</summary>
    public static X509Certificate2 LargeCertificate { get; } = CreateRsa("CN=Test Large", new X509Extension("1.3.6.1.4.1.311.97.2", new byte[4000], critical: false));

    public static PdfSignatureOptions Options(PadesLevel level = PadesLevel.BB, X509Certificate2? signer = null)
    {
        return new PdfSignatureOptions
        {
            Signer = PdfSigner.FromCertificate(signer ?? RsaSigner, [Issuer]),
            Level = level,
            SigningTime = Now,
            Timestamp = level >= PadesLevel.BT ? static (request, _) => ValueTask.FromResult(Respond(request)) : null,
            ValidationData = level >= PadesLevel.BLT ? static (_, _) => ValueTask.FromResult(new PdfValidationData([Issuer.RawData], ["ocsp"u8.ToArray()], ["crl"u8.ToArray()])) : null,
        };
    }

    /// <summary>Answers a request as an authority does: <c>TimeStampResp</c> with the status granted.</summary>
    public static byte[] Respond(ReadOnlyMemory<byte> request, DateTimeOffset? time = null, Func<byte[], byte[]>? changeImprint = null, bool includeCertificate = true)
    {
        Assert.IsTrue(Rfc3161TimestampRequest.TryDecode(request, out Rfc3161TimestampRequest? asked, out int consumed));
        Assert.AreEqual(request.Length, consumed);
        byte[] imprint = asked.GetMessageHash().ToArray();
        var info = new Rfc3161TimestampTokenInfo(
            new Oid("1.3.6.1.4.1.311.97.1.0"), asked.HashAlgorithmId, changeImprint?.Invoke(imprint) ?? imprint, new byte[] { 7 }, time ?? Now, nonce: asked.GetNonce());
        var cms = new SignedCms(new ContentInfo(new Oid("1.2.840.113549.1.9.16.1.4"), info.Encode()), detached: false);
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, Authority)
        {
            IncludeOption = includeCertificate ? X509IncludeOption.EndCertOnly : X509IncludeOption.None,
            DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"),
        };
        var certificate = new AsnWriter(AsnEncodingRules.DER);
        using (certificate.PushSequence())
        using (certificate.PushSequence())
        using (certificate.PushSequence())
        {
            certificate.WriteOctetString(SHA256.HashData(Authority.RawData));
        }

        signer.SignedAttributes.Add(new AsnEncodedData("1.2.840.113549.1.9.16.2.47", certificate.Encode()));
        cms.ComputeSignature(signer);
        return Response(0, cms.Encode());
    }

    public static byte[] Response(int status, byte[]? token)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteInteger(status);
            }

            if (token is not null)
            {
                writer.WriteEncodedValue(token);
            }
        }

        return writer.Encode();
    }

    private static X509Certificate2 CreateIssuer()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=Test Issuer", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
        return request.CreateSelfSigned(s_from, s_to);
    }

    private static X509Certificate2 CreateRsa(string name, X509Extension? extension)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
        if (extension is not null)
        {
            request.CertificateExtensions.Add(extension);
        }

        using X509Certificate2 issued = request.Create(Issuer, s_from, s_to, [1, (byte)name.Length]);
        return issued.CopyWithPrivateKey(key);
    }

    private static X509Certificate2 CreateEc()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(new X500DistinguishedName("CN=Test Signer EC"), key, HashAlgorithmName.SHA256);
        using X509Certificate2 issued = request.Create(Issuer.SubjectName, X509SignatureGenerator.CreateForRSA(Issuer.GetRSAPrivateKey()!, RSASignaturePadding.Pkcs1), s_from, s_to, [2, 1]);
        return issued.CopyWithPrivateKey(key);
    }
}
