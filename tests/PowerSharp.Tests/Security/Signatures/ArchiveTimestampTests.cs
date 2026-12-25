// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;
using static PowerSharp.Tests.Security.Signatures.TimestampStageTests;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>Tests of the archive time-stamp of B-LTA signatures (T32.08.02, FR-SEC-146). The tokens are built in memory; nothing is contacted.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-146")]
public sealed class ArchiveTimestampTests
{
    private const string TimeStamping = "1.3.6.1.5.5.7.3.8";
    private const string Part = "_xmlsignatures/sig1.xml";

    private static readonly DateTimeOffset s_later = new(2030, 6, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly int[] s_counts = [1, 1, 1, 1, 1, 1, 4, 2];
    private static readonly string[] s_signedElements = ["//*[@Id='idPackageObject']", "//*[@Id='idOfficeObject']", "//xd:SignedProperties"];

    // Two certificates of the signer's authority expire first; the first time-stamp is of that authority too, the archive time-stamp of one that lives on.
    private static byte[] Signed(TestAuthority authority, out Tsa client, DateTimeOffset? archived = null)
    {
        X509Certificate2 signer = authority.Issue("CN=Signer", 0x31);
        X509Certificate2 early = authority.Issue("CN=Early TSA", 0x32, null, TimeStamping);
        byte[] list = authority.List(SigningTime, SigningTime.AddDays(7));
        int calls = 0;
        client = new Tsa((digest, _) => calls++ == 0 ? Token(digest, authority: early) : Token(digest, time: archived ?? SigningTime.AddMinutes(5)));
        return Sign(Unsigned(), new SignatureRequest(signer)
        {
            Level = XadesLevel.BaselineLTA,
            TimestampClient = client,
            ValidationData = (_, _) => ValueTask.FromResult(new SignatureValidationData([authority.Root.RawData], [], [list])),
        });
    }

    private static DigitalSignature VerifyLater(byte[] package, params X509Certificate2[] trusted)
    {
        return XadesLongTermTests.VerifyAt(package, s_later, X509RevocationMode.Offline, trusted);
    }

    [TestMethod]
    public void ASignature_VerifiesAfterItsFirstTimestampExpired()
    {
        using var authority = new TestAuthority();

        byte[] signed = Signed(authority, out Tsa client);

        Assert.HasCount(2, client.Requests);
        DigitalSignature result = VerifyLater(signed, authority.Root, TsaCertificate);
        Assert.AreEqual(SignatureValidity.Valid, result.Validity, SignatureVerifier.StatusText(result));
        Assert.IsEmpty(result.Problems);
        Assert.AreEqual(XadesLevel.BaselineLTA, result.XadesLevel);
        Assert.AreEqual("CN=Early TSA", result.Timestamp!.Authority!.Subject);
        Assert.IsTrue(result.Timestamp.IsTrusted);

        // The archive time-stamp of an authority that the caller does not trust proves nothing, and then the first one has expired.
        DigitalSignature untrusted = VerifyLater(signed, authority.Root);
        Assert.AreEqual(SignatureValidity.Invalid, untrusted.Validity);
        Assert.Contains(static problem => problem.Kind == SignatureProblemKind.TimestampUntrusted, untrusted.Problems);
    }

    [TestMethod]
    public void TheImprint_IsOverWhatTheStandardLists()
    {
        using var authority = new TestAuthority();
        byte[] signed = Signed(authority, out Tsa client);
        XmlDocument signature = Signature(signed);
        XmlNamespaceManager names = Names(signature);
        names.AddNamespace("xa", "http://uri.etsi.org/01903/v1.4.1#");

        // ETSI EN 319 132-1 clause 5.5.2.3, steps 3 to 6, by the XPath of each step.
        string[] steps =
        [
            "//*[@Id='idPackageObject']",
            "//*[@Id='idOfficeObject']",
            "//xd:SignedProperties",
            "/ds:Signature/ds:SignedInfo",
            "/ds:Signature/ds:SignatureValue",
            "/ds:Signature/ds:KeyInfo",
            "//xd:UnsignedSignatureProperties/*[following-sibling::xa:ArchiveTimeStamp]",
            "/ds:Signature/ds:Object[not(xd:QualifyingProperties)]",
        ];
        var octets = new MemoryStream();
        var counts = new List<int>();
        foreach (string step in steps)
        {
            XmlNodeList nodes = signature.SelectNodes(step, names)!;
            counts.Add(nodes.Count);
            foreach (XmlElement node in nodes)
            {
                var transform = new XmlDsigC14NTransform();
                transform.LoadInput(node.SelectNodes("descendant-or-self::node() | descendant-or-self::*/@* | descendant-or-self::*/namespace::*")!);
                ((Stream)transform.GetOutput(typeof(Stream))).CopyTo(octets);
            }
        }

        CollectionAssert.AreEqual(s_counts, counts);
        CollectionAssert.AreEqual(SHA256.HashData(octets.ToArray()), client.Requests[1].Digest);
        Assert.IsNull(signature.SelectSingleNode("//xa:ArchiveTimeStamp/following-sibling::*", names));
        Assert.HasCount(1, signature.SelectNodes("//xa:ArchiveTimeStamp/ds:CanonicalizationMethod", names)!.Cast<XmlNode>().ToArray());
    }

    [TestMethod]
    public void AChangeOfWhatItCovers_MakesTheSignatureInvalid()
    {
        using var authority = new TestAuthority();
        byte[] signed = Signed(authority, out _);
        string text = Read(signed, Part)!;
        string list = Select(Signature(signed), "//xd:EncapsulatedCRLValue")[0];
        string other = Convert.ToBase64String(authority.List(SigningTime.AddMinutes(1), SigningTime.AddDays(7)));

        // Another list that says the same: only the archive time-stamp notices it.
        DigitalSignature result = VerifyLater(Replace(signed, Part, text.Replace(list, other, StringComparison.Ordinal)), authority.Root, TsaCertificate);

        Assert.AreEqual(SignatureValidity.Invalid, result.Validity);
        Assert.Contains(static problem => problem.Kind == SignatureProblemKind.TimestampInvalid, result.Problems);
    }

    [TestMethod]
    [DataRow("<xd:Include URI=\"#idPackageObject\"/>")]
    [DataRow("<xd:XMLTimeStamp/>")]
    public void ATimestampThatSaysItselfWhatItCovers_IsNotReliedOn(string content)
    {
        using var authority = new TestAuthority();
        byte[] signed = Signed(authority, out _);
        string text = Read(signed, Part)!;
        int start = text.IndexOf('>', text.IndexOf("<xa:ArchiveTimeStamp", StringComparison.Ordinal)) + 1;

        DigitalSignature result = XadesLongTermTests.VerifyAt(
            Replace(signed, Part, text.Insert(start, content)), SigningTime.AddDays(1), X509RevocationMode.Offline, authority.Root, TsaCertificate);

        Assert.AreEqual(SignatureValidity.Valid, result.Validity, SignatureVerifier.StatusText(result));
        Assert.AreEqual(SignatureProblemKind.TimestampUntrusted, Assert.ContainsSingle(result.Problems).Kind);
    }

    [TestMethod]
    public void TwoTokensAndASecondArchiveTimestamp_AreAllChecked()
    {
        using var authority = new TestAuthority();
        byte[] signed = Signed(authority, out _);
        XmlDocument document = Signature(signed);
        XmlNamespaceManager names = Names(document);
        XmlElement signature = document.DocumentElement!;
        var unsigned = (XmlElement)document.SelectSingleNode("//xd:UnsignedSignatureProperties", names)!;
        XmlElement[] references = [.. s_signedElements.Select(path => (XmlElement)document.SelectSingleNode(path, names)!)];
        using X509Certificate2 second = Authority("CN=Second TSA");
        byte[]? good = null;

        ArchiveTimestamp.Append(
            signature, unsigned, references, new SignatureRequest(RsaCertificate) { TimestampClient = new Tsa((digest, _) => good = Token(digest, authority: second, time: SigningTime.AddDays(300))) }, SigningTime, Scope(out _));

        DigitalSignature result = VerifyLater(Replace(signed, Part, document.OuterXml), authority.Root, TsaCertificate, second);
        Assert.AreEqual(SignatureValidity.Valid, result.Validity, SignatureVerifier.StatusText(result));
        Assert.IsEmpty(result.Problems);

        // A second token over the same octets, and one over others.
        Assert.IsTrue(Rfc3161TimestampToken.TryDecode(good, out Rfc3161TimestampToken? decoded, out _));
        byte[] imprint = decoded.TokenInfo.GetMessageHash().ToArray();
        string text = document.OuterXml;
        int end = text.LastIndexOf("</xa:ArchiveTimeStamp>", StringComparison.Ordinal);
        string With(byte[] token)
        {
            return text.Insert(end, "<xd:EncapsulatedTimeStamp>" + Convert.ToBase64String(token) + "</xd:EncapsulatedTimeStamp>");
        }

        Assert.AreEqual(SignatureValidity.Valid, VerifyLater(Replace(signed, Part, With(Token(imprint))), authority.Root, TsaCertificate, second).Validity);
        Assert.AreEqual(SignatureValidity.Invalid, VerifyLater(Replace(signed, Part, With(Token(SHA256.HashData(imprint)))), authority.Root, TsaCertificate, second).Validity);
    }

    [TestMethod]
    [DataRow("wrong imprint")]
    [DataRow("garbage")]
    public void AFaultyArchiveToken_IsRefusedAndNothingIsWritten(string fault)
    {
        int calls = 0;
        var client = new Tsa((digest, _) => calls++ == 0 ? Token(digest) : fault == "garbage" ? [1, 2, 3] : Token(SHA256.HashData(digest)));
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate)
        {
            Level = XadesLevel.BaselineLTA,
            TimestampClient = client,
            ValidationData = static (_, _) => ValueTask.FromResult(new SignatureValidationData([], [], [])),
        });
        var output = new MemoryStream();

        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(output, DocumentFormat.Pptx), fault);

        Assert.Contains("B-LTA", thrown.Message);
        Assert.AreEqual(0L, output.Length);
        Assert.AreEqual(2, calls);
    }

    private static X509Certificate2 Authority(string name)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(TimeStamping)], critical: true));
        return request.CreateSelfSigned(TestAuthority.Start, TestAuthority.Start.AddYears(10));
    }
}
