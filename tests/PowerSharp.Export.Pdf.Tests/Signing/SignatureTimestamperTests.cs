// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Signing;

/// <summary>T27.21.03: time-stamps over the signature value, from an authority in memory.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-464")]
public sealed class SignatureTimestamperTests
{
    [TestMethod]
    [DataRow("SHA256", false)]
    [DataRow("SHA512", true)]
    public void Token_IsOverTheSignatureValue(string hashName, bool isEc)
    {
        var hash = new HashAlgorithmName(hashName);
        int requests = 0;
        PdfSignatureOptions options = SigningParts.Options(PadesLevel.BT, isEc ? SigningParts.EcSigner : null) with
        {
            Digest = hash,
            Timestamp = (request, ct) =>
            {
                requests++;
                Assert.IsTrue(Rfc3161TimestampRequest.TryDecode(request, out Rfc3161TimestampRequest? asked, out int _));
                Assert.IsTrue(asked!.RequestSignerCertificate);
                Assert.AreEqual(8, asked.GetNonce()!.Value.TrimStart((byte)0).Length, 1);
                return ValueTask.FromResult(SigningParts.Respond(request));
            },
        };

        SignerInfo signer = SigningKit.Verify(SigningKit.Find(SigningKit.Sign(options)).Single()).SignerInfos[0];

        Assert.AreEqual(1, requests);
        CryptographicAttributeObject attribute = Assert.ContainsSingle(signer.UnsignedAttributes.Cast<CryptographicAttributeObject>());
        Assert.AreEqual("1.2.840.113549.1.9.16.2.14", attribute.Oid.Value);
        Assert.IsTrue(Rfc3161TimestampToken.TryDecode(attribute.Values[0].RawData, out Rfc3161TimestampToken? token, out _));
        Assert.IsTrue(token.VerifySignatureForSignerInfo(signer, out X509Certificate2? authority));
        Assert.AreEqual(SigningParts.Authority.Thumbprint, authority!.Thumbprint);
        Assert.AreEqual(SigningParts.Now, token.TokenInfo.Timestamp);
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("garbage")]
    [DataRow("rejection")]
    [DataRow("another imprint")]
    [DataRow("another request")]
    [DataRow("no certificate")]
    [DataRow("outside the validity")]
    public void FaultyResponse_IsRefusedAndNothingIsWritten(string fault)
    {
        byte[]? earlier = null;
        PdfSignatureOptions options = SigningParts.Options(PadesLevel.BT) with
        {
            Timestamp = (request, _) => ValueTask.FromResult(fault switch
            {
                "null" => null!,
                "garbage" => [1, 2, 3],
                "rejection" => SigningParts.Response(2, null),
                "another imprint" => SigningParts.Respond(request, changeImprint: SHA256.HashData),
                "another request" => earlier!,
                "no certificate" => SigningParts.Respond(request, includeCertificate: false),
                _ => SigningParts.Respond(request, SigningParts.Now.AddYears(10)),
            }),
        };
        _ = SigningKit.Sign(options with
        {
            Timestamp = (request, _) =>
            {
                earlier = SigningParts.Respond(request);
                return ValueTask.FromResult(earlier);
            },
        });
        using Presentation deck = TestDeck.Create(2);
        using var output = new MemoryStream();

        _ = Assert.ThrowsExactly<CryptographicException>(() => deck.SaveAsPdf(output, TestDeck.Plain with { Signature = options }));

        Assert.AreEqual(0, output.Length);
    }
}
