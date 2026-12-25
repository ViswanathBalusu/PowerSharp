// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Writer;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="BinaryXmlSigner"/> (T32.17.02, FR-SEC-173): what a save signs is valid for <see cref="BinaryXmlSignatureReader"/>, and one changed byte of a signed stream makes it
/// invalid. PowerPoint was not asked.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-173")]
public sealed class BinaryXmlSignerTests
{
    private const string Removed = "PS3203";

    private static (byte[] Bytes, string[] Codes) Save(Presentation presentation, SignatureSavePolicy policy = SignatureSavePolicy.RemoveInvalidated)
    {
        var sink = new CollectingDiagnosticsSink();
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Ppt, Options(policy) with { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return (stream.ToArray(), [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)]);
    }

    private static SaveOptions Options(SignatureSavePolicy policy)
    {
        return new SaveOptions { TimeProvider = new SigningTestPackage.FixedTime(), Security = new SecuritySaveOptions { Signatures = policy } };
    }

    private static Presentation Load(byte[] file, string? password = null)
    {
        using SecretValue? secret = password is null ? null : SecretValue.FromChars(password);
        return Presentation.Load(new MemoryStream(file), new LoadOptions { Password = secret });
    }

    private static byte[] Signed(byte[] file, string? password = null, params SignatureRequest[] requests)
    {
        using Presentation presentation = Load(file, password);
        foreach (SignatureRequest request in requests)
        {
            presentation.Security.Signatures.Add(request);
        }

        return Save(presentation).Bytes;
    }

    private static T Read<T>(byte[] file, Func<CompoundFile, OperationScope, T> read)
    {
        using OperationScope scope = Scope(out _);
        using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        return read(compound, scope);
    }

    private static byte[] Content(CfbStreamEntry entry)
    {
        using Stream content = entry.OpenRead();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    private static byte[] Edit(byte[] file, Action<CfbStorage> change)
    {
        return Read(file, (compound, scope) =>
        {
            change(compound.Root);
            using var output = new MemoryStream();
            compound.Save(output, new CfbWriteOptions(), scope);
            return output.ToArray();
        });
    }

    private static string[] Verify(byte[] file, params X509Certificate2[] trusted)
    {
        return Read(file, (compound, scope) => BinaryXmlSignatureReader.Verify(compound.Root, SigningTestPackage.Trusting(trusted), scope)
            .Select(static signature => signature.Validity + (signature.CoversDocument ? " covers" : " part") + string.Concat(signature.Problems.Select(static problem => " " + problem.Kind))).ToArray());
    }

    private static string[] Xml(byte[] file)
    {
        return Read(file, static (compound, _) => compound.Root.GetStorage("_xmlsignatures")!.Entries.Select(static entry => Encoding.UTF8.GetString(Content((CfbStreamEntry)entry))).ToArray());
    }

    [TestMethod]
    [DataRow("SHA256", false)]
    [DataRow("SHA384", false)]
    [DataRow("SHA512", false)]
    [DataRow("SHA256", true)]
    [DataRow("SHA512", true)]
    public void ASignedSave_IsValid_AndIsListedAfterTheLoad(string hash, bool isEcdsa)
    {
        X509Certificate2 certificate = isEcdsa ? EcCertificate(ECCurve.NamedCurves.nistP256) : RsaCertificate;
        byte[] file = Signed(BinarySignaturePolicyTests.Deck(), null, new SignatureRequest(certificate) { Hash = new HashAlgorithmName(hash) });

        CollectionAssert.AreEqual((string[])["Valid covers"], Verify(file, certificate));
        using Presentation presentation = Load(file);
        DigitalSignature signature = presentation.Security.Signatures.Verify(SigningTestPackage.Trusting(certificate)).Single();
        Assert.AreEqual(SignatureKind.BinaryXmlDsig, signature.Kind);
        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, string.Join(", ", signature.Problems));
        Assert.AreEqual(certificate.Thumbprint, signature.Certificate!.Thumbprint);
        Assert.EndsWith("#" + hash.ToLowerInvariant(), signature.DigestAlgorithm!);
        Assert.AreEqual(SigningTestPackage.SigningTime, signature.SigningTime);
        Assert.HasCount(1, presentation.Slides);
    }

    [TestMethod]
    public void OneChangedByte_OfASignedStream_MakesItInvalid()
    {
        byte[] file = Signed(BinarySignaturePolicyTests.Deck(), null, new SignatureRequest(RsaCertificate));
        string[] streams = Read(file, static (compound, _) => compound.Root.Entries.OfType<CfbStreamEntry>().Select(static entry => entry.Name).ToArray());
        CollectionAssert.Contains(streams, "PowerPoint Document");
        foreach (string name in streams)
        {
            foreach (bool isLast in (bool[])[false, true])
            {
                byte[] changed = Edit(file, root =>
                {
                    CfbStreamEntry stream = root.GetStream(name)!;
                    byte[] content = Content(stream);
                    content[isLast ? ^1 : 0] ^= 1;
                    stream.SetContent(content);
                });

                // [MS-OFFCRYPTO] 2.5.2.4 leaves out the property sets, and has the user of the last edit as an empty stream.
                bool isCovered = name[0] >= ' ' && name != "Current User";
                Assert.AreEqual(!isCovered, Verify(changed, RsaCertificate).Single() == "Valid covers", name);
            }
        }

        string[] added = Verify(Edit(file, static root => root.AddStream("More").SetContent((byte[])[1])), RsaCertificate);
        Assert.AreNotEqual("Valid covers", added.Single(), "A stream that nobody signed.");
    }

    [TestMethod]
    public void TheXml_HasTheManifestTheTimeAndTheOfficeObject()
    {
        string xml = Xml(Signed(BinarySignaturePolicyTests.Deck(), null, new SignatureRequest(RsaCertificate) { Comments = "Final" })).Single();

        Assert.Contains("URI=\"/PowerPoint%20Document\"", xml);
        Assert.Contains("URI=\"/Current%20User\"", xml);
        Assert.Contains(Convert.ToBase64String(SHA256.HashData([])), xml, "The stream Current User counts as empty.");
        Assert.DoesNotContain("SummaryInformation", xml);
        Assert.Contains("2026-12-20T08:05:09Z", xml);
        Assert.Contains("idOfficeObject", xml);
        Assert.Contains("Final", xml);
    }

    [TestMethod]
    public void TheSameSave_GivesTheSameFile()
    {
        byte[] deck = BinarySignaturePolicyTests.Deck();
        var request = new SignatureRequest(RsaCertificate);
        CollectionAssert.AreEqual(Signed(deck, null, request), Signed(deck, null, request));
    }

    [TestMethod]
    public void AnEncryptedFile_IsSignedAsItIsStored()
    {
        byte[] file = Signed(BinarySignaturePolicyTests.Deck("pw"), "pw", new SignatureRequest(RsaCertificate));

        CollectionAssert.AreEqual((string[])["Valid covers"], Verify(file, RsaCertificate));
        using Presentation presentation = Load(file, "pw");
        Assert.HasCount(1, presentation.Slides);
        Assert.HasCount(1, presentation.Security.Signatures);
    }

    [TestMethod]
    public void MoreSignatures_StandBesideEachOther_AndSurviveTheNextOne()
    {
        // Two equal requests make equal signatures, whose streams still have two names.
        var request = new SignatureRequest(RsaCertificate);
        byte[] twice = Signed(BinarySignaturePolicyTests.Deck(), null, request, request);
        CollectionAssert.AreEqual((string[])["Valid covers", "Valid covers"], Verify(twice, RsaCertificate));
        string[] names = Read(twice, static (compound, _) => compound.Root.GetStorage("_xmlsignatures")!.Entries.Select(static entry => entry.Name).ToArray());
        Assert.IsTrue(names.All(static name => name.All(char.IsAsciiDigit)), string.Join(' ', names));

        byte[] three = Signed(twice, null, new SignatureRequest(OtherRsaCertificate));
        CollectionAssert.AreEqual((string[])["Valid covers", "Valid covers", "Valid covers"], Verify(three, RsaCertificate, OtherRsaCertificate));

        using Presentation changed = Load(three);
        changed.Slides[0].Name = "Changed";
        changed.Security.Signatures.Add(request);
        (byte[] bytes, string[] codes) = Save(changed);
        Assert.AreEqual(1, codes.Count(static code => code == Removed));
        CollectionAssert.AreEqual((string[])["Valid covers"], Verify(bytes, RsaCertificate));
    }

    [TestMethod]
    public void ASignatureOfTheCryptoApi_CannotStay()
    {
        byte[] both = BinarySignaturePolicyTests.Sign(BinarySignaturePolicyTests.Deck());
        using Presentation presentation = Load(both);
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));

        (byte[] bytes, string[] codes) = Save(presentation);
        Assert.AreEqual(1, codes.Count(static code => code == Removed));
        CollectionAssert.AreEqual((string[])["Valid covers", "Valid covers"], Verify(bytes, RsaCertificate));
        Assert.IsNull(Read(bytes, static (compound, _) => compound.Root.GetStream("_signatures")));

        using var stream = new MemoryStream();
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Save(stream, DocumentFormat.Ppt, Options(SignatureSavePolicy.Fail)));
        Assert.AreEqual(0, stream.Length);
    }

    [TestMethod]
    public void ACertificateWithoutItsKey_WritesNothing()
    {
        using X509Certificate2 bare = X509CertificateLoader.LoadCertificate(RsaCertificate.RawData);
        using Presentation presentation = Load(BinarySignaturePolicyTests.Deck());
        presentation.Security.Signatures.Add(new SignatureRequest(bare));
        using var stream = new MemoryStream();

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(stream, DocumentFormat.Ppt, Options(SignatureSavePolicy.RemoveInvalidated)));

        Assert.Contains("private key", error.Message);
        Assert.AreEqual(0, stream.Length);
    }

    [TestMethod]
    public void StoragesAndUnusualNames_AreSigned_AndTheExcludedOnesAreNot()
    {
        using OperationScope scope = Scope(out _);
        using var file = CompoundFile.Create(CfbVersion.V3);
        file.Root.AddStream("A%20b & c").SetContent((byte[])[1, 2]);
        CfbStorage storage = file.Root.AddStorage("Größe #1");
        storage.AddStream("\u0001Inner").SetContent((byte[])[3]);
        storage.AddStorage("Deep").AddStream("Empty").SetContent(Array.Empty<byte>());
        file.Root.AddStorage("MsoDataStore").AddStream("Item").SetContent((byte[])[4]);
        file.Root.AddStorage("\u0006DataSpaces").AddStream("Map").SetContent((byte[])[5]);
        using var plain = new MemoryStream();
        file.Save(plain, new CfbWriteOptions(), scope);
        using var output = new MemoryStream();

        BinaryXmlSigner.Sign(new MemoryStream(plain.ToArray()), [new SignatureRequest(RsaCertificate)], SignatureSavePolicy.RemoveInvalidated, output, scope);

        byte[] signed = output.ToArray();
        CollectionAssert.AreEqual((string[])["Valid covers"], Verify(signed, RsaCertificate));
        string xml = Xml(signed).Single();
        Assert.Contains("URI=\"/A%2520b%20%26%20c\"", xml);
        Assert.Contains("URI=\"/Gr%C3%B6%C3%9Fe%20%231/%01Inner\"", xml);
        Assert.DoesNotContain("MsoDataStore", xml);
        Assert.DoesNotContain("DataSpaces", xml);
        Assert.AreNotEqual("Valid covers", Verify(Edit(signed, static root => root.GetStorage("Größe #1")!.GetStream("\u0001Inner")!.SetContent((byte[])[9])), RsaCertificate).Single());
    }

    [TestMethod]
    public void MoreSignaturesThanTheReaderTakes_AreRefused()
    {
        SignatureRequest[] requests = [.. Enumerable.Repeat(new SignatureRequest(RsaCertificate), SecurityLimits.MaxSignaturesPerPackage + 1)];
        using OperationScope scope = Scope(out _);
        using var output = new MemoryStream();

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
            BinaryXmlSigner.Sign(new MemoryStream(BinarySignaturePolicyTests.Deck()), requests, SignatureSavePolicy.RemoveInvalidated, output, scope));
        Assert.AreEqual(0, output.Length);
    }
}
