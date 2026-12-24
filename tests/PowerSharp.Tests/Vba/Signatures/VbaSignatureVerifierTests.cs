// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Ole;
using PowerSharp.Tests.Security.Signatures;
using PowerSharp.Tests.Vba.Writer;
using PowerSharp.Vba;
using PowerSharp.Vba.Compression;
using PowerSharp.Vba.Signatures;

namespace PowerSharp.Tests.Vba.Signatures;

/// <summary>
/// Tests of <see cref="VbaSignatureVerifier"/> and <see cref="VbaContentHasher"/> (T33.07.02). The signed hashes come from normalized bytes that are written out here from the
/// pseudocode of [MS-OVBA] 2.4.2 by hand, for the project of <see cref="VbaProjectWriterTests.StoredProject"/>; the signatures around them from <see cref="VbaTestSigner"/>.
/// No signature of Office was available.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-122")]
[Requirement("FR-VBA-123")]
[Requirement("FR-VBA-127")]
public sealed class VbaSignatureVerifierTests
{
    private const string Libid = "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\System32\\stdole2.tlb#OLE Automation";

    private static X509Certificate2 Signer => TestSignatureBuilder.RsaCertificate;

    // 2.4.2.1: the name, the constants, one byte for the registered reference, and the lines without attributes.
    private static readonly byte[] s_content = A("StoredDEBUG = 1{Sub Main()End Sub");

    // 2.4.2.2: the streams of the form in the order of the storage, f, o (empty) and VBFrame, each filled to 1,023 bytes.
    private static readonly byte[] s_forms = [.. Block(VbaProjectWriterTests.StoredProject.FormF), .. Block(VbaProjectWriterTests.StoredProject.FormFrame)];

    // 2.4.2.5 and 2.4.2.6.
    private static byte[] V3(bool withQuotes)
    {
        string quote = withQuotes ? "\"" : string.Empty;
        return
        [
            .. Head(1, 4), .. Head(2, 4), .. U32(0x409), .. Head(0x14, 4), .. U32(0x409), .. Head(3, 2),
            .. Head(4, 6), .. A("Stored"), .. Head(5, 9), .. Head(0x40, 18), .. Head(6, 0), .. Head(0x3D, 0), .. Head(7, 4),
            .. Head(8, 4), .. U32(0), .. Head(9, 4), .. U32(0x1234_5678), 7, 0,
            .. Head(0x0C, 9), .. A("DEBUG = 1"), .. Head(0x3C, 18), .. W("DEBUG = 1"),
            .. Head(0x16, 6), .. A("stdole"), .. Head(0x3E, 12), .. W("stdole"),
            0x0D, 0, .. U32((uint)Libid.Length), .. A(Libid), .. new byte[6],
            .. Head(0x16, 7), .. A("MSForms"), .. Head(0x3E, 14), .. W("MSForms"),
            0x2F, 0, .. U32(5), .. A("*\\G{}"), .. new byte[6],
            0x30, 0, .. U32(5), .. A("*\\G{}"), .. new byte[6], .. new Guid("0D452EE1-E08F-101A-852E-02608C4D0BB4").ToByteArray(), .. U32(0xABCD),
            .. Head(0x0F, 2), .. Head(0x13, 2),
            .. A("\n"), .. W("ThisPresentation"), .. A("\n"),
            .. Head(0x21, 0), .. A("Sub Main()\nEnd Sub\n\n"), .. W("Module1"), .. A("\n"),
            .. Head(0x28, 0), .. A("Attribute VB_Exposed = False\n\n"), .. W("Class1"), .. A("\n"),
            .. A("\n"), .. W("UserForm1"), .. A("\n"),
            .. Head(0x10, 0),
            .. A("ModuleModule1ClassClass1"), .. s_forms, .. A("BaseClassUserForm1Package{AC9F2F90-E877-11CE-9F68-00AA00574A4F}"),
            .. A($"Name{quote}Stored{quote}HelpContextID{quote}0{quote}Description{quote}A project{quote}VersionCompatible32{quote}393222000{quote}Customkept"),
            .. A("Host Extender Info&H00000001={3832D640-CF90-11CF-8E43-00A0C911005A};VBE;&H00000000"),
        ];
    }

    private static byte[] Normalized(VbaSignatureScheme scheme, bool withQuotes = true)
    {
        return scheme switch
        {
            VbaSignatureScheme.Legacy => s_content,
            VbaSignatureScheme.Agile => [.. s_content, .. s_forms],
            _ => V3(withQuotes),
        };
    }

    private static string StreamOf(VbaSignatureScheme scheme)
    {
        return scheme switch
        {
            VbaSignatureScheme.Legacy => "\u0005DigitalSignature",
            VbaSignatureScheme.Agile => "\u0005DigitalSignatureEx",
            _ => "\u0005DigitalSignatureExt",
        };
    }

    // The stored project with one signature stream, after a change of the caller.
    private static byte[] Project(VbaSignatureScheme scheme, byte[] signature, Action<CfbStorage>? change = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var file = CompoundFile.Open(new MemoryStream(VbaProjectWriterTests.StoredProject.Build()), scope);
        _ = file.Root.Remove("\u0005DigitalSignature");
        file.Root.AddStream(StreamOf(scheme)).SetContent(signature);
        change?.Invoke(file.Root);
        return ObjectRecords.Save(file);
    }

    private static Presentation Load(byte[] project, CollectingDiagnosticsSink? sink = null)
    {
        using var presentation = Presentation.Create();
        presentation.VbaProject = VbaProject.FromBinary(project);
        using var deck = new MemoryStream();
        presentation.Save(deck, DocumentFormat.Pptm);
        return Presentation.Load(deck.ToArray(), sink is null ? null : new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
    }

    private static DigitalSignature Verify(byte[] project, VerificationOptions? options = null, CollectingDiagnosticsSink? sink = null)
    {
        using Presentation presentation = Load(project, sink);
        IReadOnlyList<DigitalSignature> signatures = presentation.Security.Signatures.Verify(options ?? SigningTestPackage.Trusting(Signer));
        Assert.HasCount(1, signatures);
        Assert.AreEqual(SignatureKind.VbaProject, signatures[0].Kind);
        return signatures[0];
    }

    private static void AssertProblem(DigitalSignature signature, SignatureValidity validity, SignatureProblemKind problem)
    {
        Assert.AreEqual(validity, signature.Validity, string.Join(", ", signature.Problems));
        Assert.Contains(problem, signature.Problems.Select(static found => found.Kind));
    }

    [TestMethod]
    [DataRow(VbaSignatureScheme.Legacy, false, false)]
    [DataRow(VbaSignatureScheme.Agile, true, false)]
    [DataRow(VbaSignatureScheme.Agile, true, true)]
    [DataRow(VbaSignatureScheme.V3, true, false)]
    [DataRow(VbaSignatureScheme.V3, true, true)]
    public void GoodSignature_OfEachScheme_IsValid(VbaSignatureScheme scheme, bool isSecondForm, bool isPacked)
    {
        var signer = new VbaTestSigner { Signer = Signer, Stored = Signer, IsSecondForm = isSecondForm, IsPacked = isPacked };
        DigitalSignature signature = Verify(Project(scheme, signer.Sign(VbaTestSigner.Hash(VbaTestSigner.Sha256, Normalized(scheme)))));

        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, string.Join(", ", signature.Problems));
        Assert.IsEmpty(signature.Problems);
        Assert.AreEqual(Signer.Thumbprint, signature.Certificate!.Thumbprint);
        Assert.AreEqual("RSA", signature.SignatureAlgorithm);
        Assert.AreEqual("SHA256", signature.DigestAlgorithm);
        Assert.IsFalse(signature.CoversDocument);
        Assert.Contains("VBA/Module1", signature.CoveredParts);
        Assert.Contains("VBA/_VBA_PROJECT", signature.UncoveredParts);
        Assert.AreEqual(scheme == VbaSignatureScheme.Legacy, signature.UncoveredParts.Contains("UserForm1"));
        Assert.AreEqual(scheme != VbaSignatureScheme.Legacy, signature.CoveredParts.Contains("UserForm1"));
        Assert.AreEqual(scheme == VbaSignatureScheme.V3, signature.CoveredParts.Contains("PROJECT"));
    }

    [TestMethod]
    public void V3_ValuesWithoutTheirQuotationMarks_AreTheOtherReadingOfTheText()
    {
        byte[] signature = new VbaTestSigner { Signer = Signer }.Sign(VbaTestSigner.Hash(VbaTestSigner.Sha256, V3(withQuotes: false)));
        Assert.AreEqual(SignatureValidity.Valid, Verify(Project(VbaSignatureScheme.V3, signature)).Validity);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Blob_WithAndWithoutItsHeader_IsRead(bool hasHeader)
    {
        byte[] signature = new VbaTestSigner { Signer = Signer, Stored = Signer, HasBlobHeader = hasHeader }.Sign(VbaTestSigner.Hash(VbaTestSigner.Sha256, s_content));
        Assert.AreEqual(SignatureValidity.Valid, Verify(Project(VbaSignatureScheme.Legacy, signature)).Validity);
    }

    [TestMethod]
    public void ProjectReference_AddsTheBytesOfItsRecordUpToTheFirstZero()
    {
        var project = new VbaProject { Name = "P" };
        _ = project.References.AddProject("Other", "*\\CC:\\other.pptm", "*\\Cother.pptm");
        project.Modules.AddStandardModule("M").SourceCode = "Sub A()\r\nEnd Sub";
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var stream = new MemoryStream(project.ToBinary());
        using var file = CompoundFile.Open(stream, scope);
        using VbaProjectStorage storage = VbaProjectReader.Map(file, stream)!;

        byte[] digest = VbaContentHasher.Compute(storage, VbaSignatureScheme.Legacy, System.Security.Cryptography.HashAlgorithmName.SHA256, scope).Digests[0];

        // The size of the absolute path is the first field, 16 as a number of 32 bits.
        CollectionAssert.AreEqual(VbaTestSigner.Hash(VbaTestSigner.Sha256, [.. A("P"), (byte)"*\\CC:\\other.pptm".Length, .. A("Sub A()End Sub")]), digest);
    }

    [TestMethod]
    [DataRow(VbaTestSigner.Md5, false)]
    [DataRow(VbaTestSigner.Sha1, true)]
    public void WeakHash_IsReported_AndRefusedWhenTheCallerSaysSo(string hash, bool isSha1)
    {
        byte[] signature = new VbaTestSigner { Signer = Signer, ContentHash = hash, SignerHash = hash }.Sign(VbaTestSigner.Hash(hash, s_content));
        byte[] project = Project(VbaSignatureScheme.Legacy, signature);
        var sink = new CollectingDiagnosticsSink();
        DigitalSignature accepted = Verify(project, sink: sink);

        AssertProblem(accepted, SignatureValidity.Valid, SignatureProblemKind.WeakAlgorithm);
        Assert.AreEqual(isSha1 ? 1 : 0, sink.Diagnostics.Count(static diagnostic => diagnostic.Code.Value == "PS3307"));
        AssertProblem(Verify(project, SigningTestPackage.Trusting(Signer) with { AllowSha1 = false }), SignatureValidity.Invalid, SignatureProblemKind.WeakAlgorithm);
    }

    [TestMethod]
    public void LegacyHashOfSixteenBytes_IsMd5_WhateverTheStructureNames()
    {
        byte[] signature = new VbaTestSigner { Signer = Signer }.Sign(VbaTestSigner.Hash(VbaTestSigner.Md5, s_content));
        DigitalSignature found = Verify(Project(VbaSignatureScheme.Legacy, signature));
        AssertProblem(found, SignatureValidity.Valid, SignatureProblemKind.WeakAlgorithm);
        Assert.AreEqual("MD5", found.DigestAlgorithm);
    }

    [TestMethod]
    [DataRow(VbaSignatureScheme.Legacy)]
    [DataRow(VbaSignatureScheme.Agile)]
    [DataRow(VbaSignatureScheme.V3)]
    public void ChangedSource_IsFound_InEveryScheme(VbaSignatureScheme scheme)
    {
        byte[] signature = new VbaTestSigner { Signer = Signer }.Sign(VbaTestSigner.Hash(VbaTestSigner.Sha256, Normalized(scheme)));
        byte[] project = Project(scheme, signature, static root => root.GetStorage("VBA")!.GetStream("Module1")!.SetContent(
            (byte[])[0xAA, 0xBB, 0xCC, .. VbaCompressor.Compress(A("Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nKill \"a\"\r\nEnd Sub\r\n"))]));

        DigitalSignature found = Verify(project);
        AssertProblem(found, SignatureValidity.Invalid, SignatureProblemKind.ContentChanged);
        Assert.IsEmpty(found.CoveredParts);
        Assert.AreEqual(StreamOf(scheme), found.Problems[0].Part);
    }

    [TestMethod]
    [DataRow(VbaSignatureScheme.Legacy, true, true)]
    [DataRow(VbaSignatureScheme.Agile, false, true)]
    [DataRow(VbaSignatureScheme.V3, false, false)]
    public void ChangedFormAndChangedProperty_AreFound_WhereTheSchemeCoversThem(VbaSignatureScheme scheme, bool isFormFree, bool isPropertyFree)
    {
        byte[] signature = new VbaTestSigner { Signer = Signer }.Sign(VbaTestSigner.Hash(VbaTestSigner.Sha256, Normalized(scheme)));
        byte[] form = Project(scheme, signature, static root => root.GetStorage("UserForm1")!.GetStream("f")!.SetContent((byte[])[1]));
        Assert.AreEqual(isFormFree, Verify(form).Validity == SignatureValidity.Valid);

        byte[] property = Project(scheme, signature, static root =>
        {
            CfbStreamEntry stream = root.GetStream("PROJECT")!;
            using var reader = new StreamReader(stream.OpenRead(), Encoding.Latin1);
            string text = reader.ReadToEnd().Replace("Custom=kept", "Custom=lost", StringComparison.Ordinal);
            stream.SetContent(A(text));
        });
        Assert.AreEqual(isPropertyFree, Verify(property).Validity == SignatureValidity.Valid);
    }

    [TestMethod]
    public void SignatureOfAnotherScheme_DoesNotHold()
    {
        byte[] signature = new VbaTestSigner { Signer = Signer }.Sign(VbaTestSigner.Hash(VbaTestSigner.Sha256, s_content));
        AssertProblem(Verify(Project(VbaSignatureScheme.V3, signature)), SignatureValidity.Invalid, SignatureProblemKind.ContentChanged);
        AssertProblem(Verify(Project(VbaSignatureScheme.Agile, signature)), SignatureValidity.Invalid, SignatureProblemKind.ContentChanged);
    }

    [TestMethod]
    public void BadSignatures_AreNeverValid()
    {
        byte[] digest = VbaTestSigner.Hash(VbaTestSigner.Sha256, s_content);
        (string Case, VbaTestSigner Signer, SignatureValidity Validity, SignatureProblemKind Problem)[] cases =
        [
            ("value", new() { Signer = Signer, IsValueDamaged = true }, SignatureValidity.Invalid, SignatureProblemKind.SignatureValueInvalid),
            ("attributes", new() { Signer = Signer, HasAttributes = false }, SignatureValidity.Invalid, SignatureProblemKind.MalformedSignature),
            ("content type", new() { Signer = Signer, ContentType = "1.2.840.113549.1.7.1" }, SignatureValidity.Invalid, SignatureProblemKind.MalformedSignature),
            ("no certificate", new() { Signer = Signer, HasCertificate = false }, SignatureValidity.Unverified, SignatureProblemKind.CertificateMissing),
            ("untrusted", new() { Signer = TestSignatureBuilder.OtherRsaCertificate }, SignatureValidity.Invalid, SignatureProblemKind.CertificateUntrusted),
            ("store of another", new() { Signer = Signer, Stored = TestSignatureBuilder.OtherRsaCertificate }, SignatureValidity.Invalid, SignatureProblemKind.CertificateMismatch),
            ("usage", new() { Signer = VbaTestSigner.ServerOnly }, SignatureValidity.Invalid, SignatureProblemKind.CertificateUntrusted),
            ("expired", new() { Signer = VbaTestSigner.Expired }, SignatureValidity.Invalid, SignatureProblemKind.CertificateExpired),
            ("unknown hash", new() { Signer = Signer, ContentHash = VbaTestSigner.UnknownHash }, SignatureValidity.Unsupported, SignatureProblemKind.UnsupportedAlgorithm),
        ];
        VerificationOptions options = SigningTestPackage.Trusting(Signer, VbaTestSigner.ServerOnly, VbaTestSigner.Expired);
        foreach ((string name, VbaTestSigner signer, SignatureValidity validity, SignatureProblemKind problem) in cases)
        {
            DigitalSignature found = Verify(Project(VbaSignatureScheme.Legacy, signer.Sign(digest)), options);
            Assert.AreEqual(validity, found.Validity, name + ": " + string.Join(", ", found.Problems));
            Assert.Contains(problem, found.Problems.Select(static item => item.Kind), name);
        }
    }

    [TestMethod]
    public void CertificateOfTheStore_IsUsed_WhenTheSignatureDoesNotCarryIt()
    {
        byte[] signature = new VbaTestSigner { Signer = Signer, HasCertificate = false, Stored = Signer }.Sign(VbaTestSigner.Hash(VbaTestSigner.Sha256, s_content));
        DigitalSignature found = Verify(Project(VbaSignatureScheme.Legacy, signature));
        Assert.AreEqual(SignatureValidity.Valid, found.Validity, string.Join(", ", found.Problems));
        Assert.AreEqual(Signer.Thumbprint, found.Certificate!.Thumbprint);
    }

    [TestMethod]
    public void TrustedTimeStamp_KeepsASignatureWhoseCertificateEnded()
    {
        byte[] digest = VbaTestSigner.Hash(VbaTestSigner.Sha256, s_content);
        X509Certificate2 tsa = TestSignatureBuilder.TsaCertificate;
        byte[] project = Project(VbaSignatureScheme.Legacy, new VbaTestSigner { Signer = VbaTestSigner.Expired, CounterSigner = tsa }.Sign(digest));

        DigitalSignature found = Verify(project, SigningTestPackage.Trusting(VbaTestSigner.Expired, tsa));
        Assert.AreEqual(SignatureValidity.Valid, found.Validity, string.Join(", ", found.Problems));
        Assert.IsTrue(found.Timestamp!.IsTrusted);
        Assert.AreEqual(VbaTestSigner.StampTime, found.Timestamp.Time);

        // An authority that the caller does not trust proves no time.
        DigitalSignature untrusted = Verify(project, SigningTestPackage.Trusting(VbaTestSigner.Expired));
        AssertProblem(untrusted, SignatureValidity.Invalid, SignatureProblemKind.CertificateExpired);
        Assert.IsFalse(untrusted.Timestamp!.IsTrusted);

        // Nor does a certificate that may not stamp, even a trusted one.
        byte[] wrongUsage = Project(VbaSignatureScheme.Legacy, new VbaTestSigner { Signer = VbaTestSigner.Expired, CounterSigner = Signer }.Sign(digest));
        AssertProblem(Verify(wrongUsage, SigningTestPackage.Trusting(VbaTestSigner.Expired, Signer)), SignatureValidity.Invalid, SignatureProblemKind.TimestampUntrusted);
    }

    [TestMethod]
    public void TimeStampOfOtherBytes_IsInvalid()
    {
        byte[] digest = VbaTestSigner.Hash(VbaTestSigner.Sha256, s_content);
        X509Certificate2 tsa = TestSignatureBuilder.TsaCertificate;
        VerificationOptions options = SigningTestPackage.Trusting(Signer, tsa);
        byte[] counter = new VbaTestSigner { Signer = Signer, CounterSigner = tsa, IsCounterDigestWrong = true }.Sign(digest);
        byte[] token = new VbaTestSigner { Signer = Signer, Token = static _ => TestSignatureBuilder.CreateTimestampToken([1, 2, 3]) }.Sign(digest);
        AssertProblem(Verify(Project(VbaSignatureScheme.Legacy, counter), options), SignatureValidity.Invalid, SignatureProblemKind.TimestampInvalid);
        AssertProblem(Verify(Project(VbaSignatureScheme.Legacy, token), options), SignatureValidity.Invalid, SignatureProblemKind.TimestampInvalid);

        byte[] good = new VbaTestSigner { Signer = Signer, Token = static value => TestSignatureBuilder.CreateTimestampToken(value) }.Sign(digest);
        DigitalSignature found = Verify(Project(VbaSignatureScheme.Legacy, good), options);
        Assert.AreEqual(SignatureValidity.Valid, found.Validity, string.Join(", ", found.Problems));
        Assert.IsTrue(found.Timestamp!.IsTrusted);
    }

    [TestMethod]
    public void DamagedBytes_AreAnInvalidSignature_AtEveryCut()
    {
        byte[] good = new VbaTestSigner { Signer = Signer, Stored = Signer }.Sign(VbaTestSigner.Hash(VbaTestSigner.Sha256, s_content));
        for (int length = 1; length < good.Length; length += 1 + (length / 5))
        {
            Assert.AreNotEqual(SignatureValidity.Valid, Verify(Project(VbaSignatureScheme.Legacy, good[..length])).Validity, "length " + length);
        }
    }

    [TestMethod]
    public void EditsOfTheModel_DoNotChangeWhatTheSignatureOfTheFileSays()
    {
        byte[] signature = new VbaTestSigner { Signer = Signer }.Sign(VbaTestSigner.Hash(VbaTestSigner.Sha256, s_content));
        using Presentation presentation = Load(Project(VbaSignatureScheme.Legacy, signature));
        presentation.VbaProject!.Modules.Find("Module1")!.SourceCode = "Sub Other()\r\nEnd Sub";

        Assert.AreEqual(SignatureValidity.Valid, presentation.Security.Signatures.Verify(SigningTestPackage.Trusting(Signer))[0].Validity);
        Assert.IsEmpty(presentation.VbaProject.Signatures);
        presentation.VbaProject = null;
        Assert.IsEmpty(presentation.Security.Signatures.Verify());
    }

    private static byte[] Block(byte[] stream)
    {
        byte[] block = new byte[1023];
        stream.CopyTo(block, 0);
        return block;
    }

    private static byte[] Head(ushort id, uint size)
    {
        return [(byte)id, (byte)(id >> 8), .. U32(size)];
    }

    private static byte[] U32(uint value)
    {
        return BitConverter.GetBytes(value);
    }

    private static byte[] A(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    private static byte[] W(string text)
    {
        return Encoding.Unicode.GetBytes(text);
    }
}
