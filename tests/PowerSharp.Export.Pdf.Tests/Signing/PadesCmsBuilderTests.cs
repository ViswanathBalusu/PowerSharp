// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Formats.Asn1;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Signing;

/// <summary>T27.21.02: the CMS of a signature, read by the CMS reader of .NET, which did not write it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-463")]
public sealed class PadesCmsBuilderTests
{
    private static readonly string[] s_attributes = ["1.2.840.113549.1.9.16.2.47", "1.2.840.113549.1.9.3", "1.2.840.113549.1.9.4"];

    [TestMethod]
    [Requirement("FR-PDF-460")]
    [DataRow(false, "SHA256", false)]
    [DataRow(false, "SHA384", false)]
    [DataRow(false, "SHA512", true)]
    [DataRow(true, "SHA256", true)]
    [DataRow(true, "SHA384", false)]
    [DataRow(true, "SHA512", false)]
    public void Signature_VerifiesOverTheByteRange(bool isEc, string hashName, bool isRemote)
    {
        var hash = new HashAlgorithmName(hashName);
        X509Certificate2 certificate = isEc ? SigningParts.EcSigner : SigningParts.RsaSigner;
        PdfSignatureOptions options = SigningParts.Options(signer: certificate) with { Digest = hash };
        if (isRemote)
        {
            options = options with { Signer = PdfSigner.FromCallback(X509CertificateLoader.LoadCertificate(certificate.RawData), [SigningParts.Issuer], (digest, asked, _) => SignElsewhere(certificate, digest, asked)) };
        }

        FileSignature signature = SigningKit.Find(SigningKit.Sign(options)).Single();
        SignedCms cms = SigningKit.Verify(signature);

        Assert.IsTrue(cms.Detached);
        SignerInfo signer = Assert.ContainsSingle(cms.SignerInfos.Cast<SignerInfo>());
        Assert.AreEqual(certificate.Thumbprint, signer.Certificate!.Thumbprint);
        CollectionAssert.AreEquivalent((string[])[certificate.Thumbprint, SigningParts.Issuer.Thumbprint], cms.Certificates.Select(static item => item.Thumbprint).ToArray());

        // Without signing-time (1.2.840.113549.1.9.5), which PAdES has in the signature dictionary.
        CollectionAssert.AreEquivalent(s_attributes, signer.SignedAttributes.Cast<CryptographicAttributeObject>().Select(static item => item.Oid.Value).ToArray());
        CollectionAssert.AreEqual(CryptographicOperations.HashData(hash, signature.Covered), new AsnReader(Value(signer, s_attributes[2]), AsnEncodingRules.DER).ReadOctetString());
        Assert.AreEqual("1.2.840.113549.1.7.1", new AsnReader(Value(signer, s_attributes[1]), AsnEncodingRules.DER).ReadObjectIdentifier());

        // RFC 5035: the hash algorithm is left out when it is SHA-256, which is the default.
        AsnReader identifier = new AsnReader(Value(signer, s_attributes[0]), AsnEncodingRules.DER).ReadSequence().ReadSequence().ReadSequence();
        if (hash != HashAlgorithmName.SHA256)
        {
            Assert.AreEqual(signer.DigestAlgorithm.Value, identifier.ReadSequence().ReadObjectIdentifier());
        }

        CollectionAssert.AreEqual(CryptographicOperations.HashData(hash, certificate.RawData), identifier.ReadOctetString());
        Assert.IsFalse(identifier.HasData);
    }

    [TestMethod]
    public void ChangedByte_BreaksTheSignature()
    {
        FileSignature signature = SigningKit.Find(SigningKit.Sign(SigningParts.Options())).Single();
        signature.Covered[100] ^= 1;

        Assert.ThrowsExactly<CryptographicException>(() => SigningKit.Verify(signature));
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("garbage")]
    [DataRow("other key")]
    public void SignerThatReturnsAnotherSignature_IsRefusedAndNothingIsWritten(string fault)
    {
        PdfSignatureOptions options = SigningParts.Options() with
        {
            Signer = PdfSigner.FromCallback(SigningParts.RsaSigner, null, (digest, hash, _) => fault switch
            {
                "null" => ValueTask.FromResult<byte[]>(null!),
                "garbage" => ValueTask.FromResult<byte[]>([1, 2, 3]),
                _ => SignElsewhere(SigningParts.Issuer, digest, hash),
            }),
        };
        using Presentation deck = TestDeck.Create(1);
        using var output = new MemoryStream();

        _ = Assert.ThrowsExactly<CryptographicException>(() => deck.SaveAsPdf(output, TestDeck.Plain with { Signature = options }));

        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void CertificateThatCannotSign_IsRefused()
    {
        using X509Certificate2 publicPart = X509CertificateLoader.LoadCertificate(SigningParts.RsaSigner.RawData);

        Assert.ThrowsExactly<ArgumentException>(() => PdfSigner.FromCertificate(publicPart));
        Assert.ThrowsExactly<ArgumentNullException>(() => PdfSigner.FromCertificate(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PdfSigner.FromCallback(publicPart, null, null!));
    }

    private static byte[] Value(SignerInfo signer, string type)
    {
        return signer.SignedAttributes.Cast<CryptographicAttributeObject>().Single(item => item.Oid.Value == type).Values[0].RawData;
    }

    private static ValueTask<byte[]> SignElsewhere(X509Certificate2 certificate, ReadOnlyMemory<byte> digest, HashAlgorithmName hash)
    {
        using RSA? rsa = certificate.GetRSAPrivateKey();
        if (rsa is not null)
        {
            return ValueTask.FromResult(rsa.SignHash(digest.ToArray(), hash, RSASignaturePadding.Pkcs1));
        }

        using ECDsa key = certificate.GetECDsaPrivateKey()!;
        return ValueTask.FromResult(key.SignHash(digest.ToArray(), DSASignatureFormat.Rfc3279DerSequence));
    }
}
