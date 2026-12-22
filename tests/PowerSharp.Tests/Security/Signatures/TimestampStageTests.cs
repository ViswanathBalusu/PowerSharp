// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using PowerSharp.Security;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>Tests of the signature time-stamp of B-T signatures (T32.06.06, FR-SEC-145). The tokens are built in memory; nothing is contacted.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-145")]
public sealed class TimestampStageTests
{
    private const string Sha256Oid = "2.16.840.1.101.3.4.2.1";
    private const string Sha384Oid = "2.16.840.1.101.3.4.2.2";

    private static readonly DateTimeOffset s_time = new(2026, 12, 20, 8, 6, 0, TimeSpan.Zero);

    private sealed class Tsa(Func<byte[], HashAlgorithmName, byte[]> answer) : ITimestampClient
    {
        public List<(byte[] Digest, HashAlgorithmName Hash)> Requests { get; } = [];

        public ValueTask<ReadOnlyMemory<byte>> GetTimestampTokenAsync(ReadOnlyMemory<byte> digest, HashAlgorithmName hash, CancellationToken cancellationToken)
        {
            Requests.Add((digest.ToArray(), hash));
            return ValueTask.FromResult<ReadOnlyMemory<byte>>(answer(digest.ToArray(), hash));
        }
    }

    private static byte[] Token(byte[] imprint, string hashOid = Sha256Oid, X509Certificate2? authority = null, DateTimeOffset? time = null, bool includeCertificate = true)
    {
        X509Certificate2 tsa = authority ?? TsaCertificate;
        var info = new Rfc3161TimestampTokenInfo(new Oid("1.3.6.1.4.1.311.97.1.0"), new Oid(hashOid), imprint, new byte[] { 0x07 }, time ?? s_time);
        var cms = new SignedCms(new ContentInfo(new Oid("1.2.840.113549.1.9.16.1.4"), info.Encode()), detached: false);
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, tsa)
        {
            IncludeOption = includeCertificate ? X509IncludeOption.EndCertOnly : X509IncludeOption.None,
            DigestAlgorithm = new Oid(Sha256Oid),
        };
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                using (writer.PushSequence())
                {
                    writer.WriteOctetString(SHA256.HashData(tsa.RawData));
                }
            }
        }

        signer.SignedAttributes.Add(new AsnEncodedData("1.2.840.113549.1.9.16.2.47", writer.Encode()));
        cms.ComputeSignature(signer);
        return cms.Encode();
    }

    private static SignatureRequest Request(ITimestampClient client)
    {
        return new SignatureRequest(RsaCertificate) { Level = XadesLevel.BaselineT, TimestampClient = client };
    }

    // Inclusive C14N 1.0 of the SignatureValue, written by hand: every namespace in scope is rendered on it, the default one first, then by prefix.
    private static byte[] CanonicalSignatureValue(XmlDocument document)
    {
        XmlElement root = document.DocumentElement!;
        var declarations = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (XmlAttribute attribute in root.Attributes)
        {
            if (attribute.Name == "xmlns" || attribute.Prefix == "xmlns")
            {
                declarations[attribute.Name == "xmlns" ? string.Empty : attribute.LocalName] = attribute.Value;
            }
        }

        var text = new StringBuilder("<SignatureValue");
        foreach ((string prefix, string uri) in declarations)
        {
            text.Append(prefix.Length == 0 ? " xmlns" : " xmlns:" + prefix).Append("=\"").Append(uri).Append('"');
        }

        string value = Select(document, "/ds:Signature/ds:SignatureValue")[0];
        return Encoding.UTF8.GetBytes(text.Append('>').Append(value).Append("</SignatureValue>").ToString());
    }

    [TestMethod]
    [DataRow("SHA256")]
    [DataRow("SHA384")]
    public void BaselineT_StoresTheTokenOverTheCanonicalSignatureValueAndVerifies(string name)
    {
        bool sha384 = name == "SHA384";
        var client = new Tsa((digest, _) => Token(digest, sha384 ? Sha384Oid : Sha256Oid));

        byte[] signed = Sign(Unsigned(), Request(client) with { Hash = new HashAlgorithmName(name) });

        XmlDocument signature = Signature(signed);
        byte[] canonical = CanonicalSignatureValue(signature);
        (byte[] digest, HashAlgorithmName hash) = Assert.ContainsSingle(client.Requests);
        Assert.AreEqual(name, hash.Name);
        CollectionAssert.AreEqual(sha384 ? SHA384.HashData(canonical) : SHA256.HashData(canonical), digest);
        const string Stamp = "//xd:QualifyingProperties/xd:UnsignedProperties/xd:UnsignedSignatureProperties/xd:SignatureTimeStamp";
        Assert.HasCount(1, Select(signature, Stamp + "/ds:CanonicalizationMethod"));
        CollectionAssert.AreEqual(digest, Decode(Select(signature, Stamp + "/xd:EncapsulatedTimeStamp")[0]));

        DigitalSignature result = Assert.ContainsSingle(Verify(signed, RsaCertificate, TsaCertificate));
        Assert.AreEqual(SignatureValidity.Valid, result.Validity, string.Join(", ", result.Problems));
        Assert.AreEqual(XadesLevel.BaselineT, result.XadesLevel);
        Assert.AreEqual(s_time, result.Timestamp!.Time);
        Assert.IsTrue(result.Timestamp.IsTrusted);

        static byte[] Decode(string base64)
        {
            Assert.IsTrue(Rfc3161TimestampToken.TryDecode(Convert.FromBase64String(base64), out Rfc3161TimestampToken? token, out _));
            return token.TokenInfo.GetMessageHash().ToArray();
        }
    }

    private static readonly string[] s_faults = ["wrong imprint", "garbage", "trailing bytes", "no certificate", "not a time-stamping certificate", "outside validity", "other hash", "empty"];

    [TestMethod]
    public void AFaultyToken_IsRefusedAndNothingIsWritten()
    {
        foreach (string fault in s_faults)
        {
            var client = new Tsa((digest, _) => fault switch
            {
                "wrong imprint" => Token(SHA256.HashData(digest)),
                "garbage" => [1, 2, 3],
                "trailing bytes" => [.. Token(digest), 0],
                "no certificate" => Token(digest, includeCertificate: false),
                "not a time-stamping certificate" => Token(digest, authority: OtherRsaCertificate),
                "outside validity" => Token(digest, time: new DateTimeOffset(2040, 1, 1, 0, 0, 0, TimeSpan.Zero)),
                "other hash" => Token(SHA384.HashData(digest), Sha384Oid),
                _ => [],
            });
            using var presentation = Presentation.Create();
            presentation.Security.Signatures.Add(Request(client));
            var output = new MemoryStream();

            ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(output, DocumentFormat.Pptx), fault);

            Assert.Contains("time-stamp", thrown.Message);
            Assert.AreEqual(0L, output.Length, fault);
            Assert.HasCount(1, client.Requests);
        }
    }

    [TestMethod]
    public void AFailureOfTheClient_ReachesTheCallerAndNothingIsWritten()
    {
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Add(Request(new Tsa((_, _) => throw new IOException("unreachable"))));
        var output = new MemoryStream();

        Assert.ThrowsExactly<IOException>(() => presentation.Save(output, DocumentFormat.Pptx));
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    public void BaselineTWithoutAClient_IsRefused()
    {
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate) { Level = XadesLevel.BaselineT });
        var output = new MemoryStream();

        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(output, DocumentFormat.Pptx));

        Assert.Contains("TimestampClient", thrown.Message);
        Assert.AreEqual(0L, output.Length);
    }
}
