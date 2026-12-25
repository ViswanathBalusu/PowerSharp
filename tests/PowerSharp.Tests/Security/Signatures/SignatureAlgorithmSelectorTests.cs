// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="SignatureAlgorithmSelector"/> (T32.06.02, FR-SEC-141, SR-SEC-011). The expected identifiers are the literals of RFC 9231 and
/// XML Signature 1.1; the values are checked with the platform's own verification.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-141")]
[Requirement("SR-SEC-011")]
public sealed class SignatureAlgorithmSelectorTests
{
    private const string More2001 = "http://www.w3.org/2001/04/xmldsig-more#";
    private const string More2007 = "http://www.w3.org/2007/05/xmldsig-more#";

    private static readonly byte[] s_data = Encoding.UTF8.GetBytes("signed text");

    private static X509Certificate2 Rsa(int bits)
    {
        using var key = RSA.Create(bits);
        return new CertificateRequest("CN=RSA " + bits, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));
    }

    private static HashAlgorithmName Hash(int bits)
    {
        return new HashAlgorithmName("SHA" + bits);
    }

    [TestMethod]
    [DataRow(2048, 256, SignatureAlgorithmChoice.Auto, More2001 + "rsa-sha256")]
    [DataRow(3072, 256, SignatureAlgorithmChoice.Auto, More2001 + "rsa-sha256")]
    [DataRow(3072, 384, SignatureAlgorithmChoice.Auto, More2001 + "rsa-sha384")]
    [DataRow(2048, 512, SignatureAlgorithmChoice.RsaPkcs1, More2001 + "rsa-sha512")]
    [DataRow(2048, 256, SignatureAlgorithmChoice.RsaPss, More2007 + "sha256-rsa-MGF1")]
    [DataRow(3072, 384, SignatureAlgorithmChoice.RsaPss, More2007 + "sha384-rsa-MGF1")]
    [DataRow(2048, 512, SignatureAlgorithmChoice.RsaPss, More2007 + "sha512-rsa-MGF1")]
    public void AnRsaKey_SignsWithPkcs1UnlessPssIsAskedFor(int bits, int hash, SignatureAlgorithmChoice choice, string uri)
    {
        using X509Certificate2 certificate = Rsa(bits);

        XmlSignatureMethod method = SignatureAlgorithmSelector.Select(certificate, choice, Hash(hash));
        byte[] value = SignatureAlgorithmSelector.Sign(certificate, method, CryptographicOperations.HashData(Hash(hash), s_data));

        Assert.AreEqual(uri, method.Uri);
        using RSA key = certificate.GetRSAPublicKey()!;
        Assert.IsTrue(key.VerifyData(s_data, value, Hash(hash), choice == SignatureAlgorithmChoice.RsaPss ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1));
    }

    [TestMethod]
    [DataRow("nistP256", 256, "ecdsa-sha256", 64)]
    [DataRow("nistP384", 256, "ecdsa-sha256", 96)]
    [DataRow("nistP384", 384, "ecdsa-sha384", 96)]
    [DataRow("nistP256", 512, "ecdsa-sha512", 64)]
    public void AnEcKey_SignsWithEcdsa(string curve, int hash, string name, int length)
    {
        X509Certificate2 certificate = EcCertificate(ECCurve.CreateFromFriendlyName(curve));

        XmlSignatureMethod method = SignatureAlgorithmSelector.Select(certificate, SignatureAlgorithmChoice.Auto, Hash(hash));
        byte[] value = SignatureAlgorithmSelector.Sign(certificate, method, CryptographicOperations.HashData(Hash(hash), s_data));

        Assert.AreEqual(More2001 + name, method.Uri);
        Assert.HasCount(length, value);
        using ECDsa key = certificate.GetECDsaPublicKey()!;
        Assert.IsTrue(key.VerifyData(s_data, value, Hash(hash), DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    [TestMethod]
    public void Auto_NeverChoosesPss()
    {
        foreach (int hash in new[] { 256, 384, 512 })
        {
            Assert.AreEqual(SignatureKeyKind.RsaPkcs1, SignatureAlgorithmSelector.Select(RsaCertificate, SignatureAlgorithmChoice.Auto, Hash(hash)).Kind);
        }
    }

    [TestMethod]
    public void Sha1_IsRefusedForEveryKey()
    {
        foreach (X509Certificate2 certificate in new[] { RsaCertificate, EcCertificate(ECCurve.NamedCurves.nistP256) })
        {
            Assert.ThrowsExactly<ArgumentException>(() => SignatureAlgorithmSelector.Select(certificate, SignatureAlgorithmChoice.Auto, HashAlgorithmName.SHA1));
        }
    }

    [TestMethod]
    public void AnAlgorithmOfAnotherKeyKind_IsRefusedAndNamesTheCertificate()
    {
        X509Certificate2 ec = EcCertificate(ECCurve.NamedCurves.nistP256);

        Assert.Contains(RsaCertificate.Thumbprint, Assert.ThrowsExactly<ArgumentException>(
            () => SignatureAlgorithmSelector.Select(RsaCertificate, SignatureAlgorithmChoice.Ecdsa, HashAlgorithmName.SHA256)).Message);
        Assert.Contains(ec.Thumbprint, Assert.ThrowsExactly<ArgumentException>(
            () => SignatureAlgorithmSelector.Select(ec, SignatureAlgorithmChoice.RsaPkcs1, HashAlgorithmName.SHA256)).Message);
    }

    [TestMethod]
    public void AnRsaKeyTooShortForThePaddingOfTheHash_IsRefused()
    {
        // RSASSA-PSS with SHA-512 needs 64 + 64 + 2 bytes; a 1024-bit modulus has 128.
        using X509Certificate2 certificate = Rsa(1024);

        Assert.ThrowsExactly<ArgumentException>(() => SignatureAlgorithmSelector.Select(certificate, SignatureAlgorithmChoice.RsaPss, HashAlgorithmName.SHA512));
    }
}
