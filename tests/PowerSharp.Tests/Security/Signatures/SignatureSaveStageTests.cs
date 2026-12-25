// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>Tests of what a save does with loaded signatures (T32.07.02, FR-SEC-160, FR-SEC-163, FR-SEC-164).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-160")]
[Requirement("FR-SEC-163")]
public sealed class SignatureSaveStageTests
{
    private const string Signature1 = "_xmlsignatures/sig1.xml";

    private static byte[] Signed()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        _ = slide.Shapes.Shapes.AddTextBox(default, "text");
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static void Edit(Presentation presentation)
    {
        ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Runs.First().Text = "changed";
    }

    private static (byte[] Saved, int Warnings) Save(Presentation presentation, SignatureSavePolicy policy, DocumentFormat format = DocumentFormat.Pptx)
    {
        var sink = new CollectingDiagnosticsSink();
        var output = new MemoryStream();
        presentation.Save(output, format, new SaveOptions { Security = new SecuritySaveOptions { Signatures = policy }, Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return (output.ToArray(), sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS3203"));
    }

    private static string[] SignatureItems(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(static entry => entry.FullName).Where(static name => name.StartsWith("_xmlsignatures/", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
    }

    [TestMethod]
    [DataRow(SignatureSavePolicy.RemoveInvalidated)]
    [DataRow(SignatureSavePolicy.KeepInvalid)]
    [DataRow(SignatureSavePolicy.Fail)]
    public void AnUneditedSave_KeepsTheSignatureValid(SignatureSavePolicy policy)
    {
        byte[] signed = Signed();
        using var presentation = Presentation.Load(new MemoryStream(signed));

        (byte[] saved, int warnings) = Save(presentation, policy);

        Assert.AreEqual(0, warnings);
        Assert.AreEqual(Read(signed, Signature1), Read(saved, Signature1));
        DigitalSignature result = Assert.ContainsSingle(Verify(saved, RsaCertificate));
        Assert.AreEqual(SignatureValidity.Valid, result.Validity, string.Join(", ", result.Problems));
    }

    [TestMethod]
    public void RemoveInvalidated_RemovesTheSignatureAndItsOriginAndWarns()
    {
        using var presentation = Presentation.Load(new MemoryStream(Signed()));
        Edit(presentation);

        (byte[] saved, int warnings) = Save(presentation, SignatureSavePolicy.RemoveInvalidated);

        Assert.AreEqual(1, warnings);
        Assert.IsEmpty(SignatureItems(saved));
        Assert.DoesNotContain("digital-signature", Read(saved, "_rels/.rels")!);
        Assert.DoesNotContain("_xmlsignatures", Read(saved, "[Content_Types].xml")!);
        Assert.IsEmpty(Verify(saved));
    }

    [TestMethod]
    public void KeepInvalid_KeepsTheSignatureAsItIsAndWarns()
    {
        byte[] signed = Signed();
        using var presentation = Presentation.Load(new MemoryStream(signed));
        Edit(presentation);

        (byte[] saved, int warnings) = Save(presentation, SignatureSavePolicy.KeepInvalid);

        Assert.AreEqual(1, warnings);
        Assert.AreEqual(Read(signed, Signature1), Read(saved, Signature1));
        Assert.AreEqual(SignatureValidity.Invalid, Assert.ContainsSingle(Verify(saved, RsaCertificate)).Validity);
    }

    [TestMethod]
    public void Fail_ThrowsBeforeAnyOutput()
    {
        using var presentation = Presentation.Load(new MemoryStream(Signed()));
        Edit(presentation);
        var output = new MemoryStream();

        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Save(
            output, DocumentFormat.Pptx, new SaveOptions { Security = new SecuritySaveOptions { Signatures = SignatureSavePolicy.Fail } }));
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    [Requirement("FR-SEC-164")]
    public void AQueuedSignatureBesideAKeptInvalidOne_IsValid()
    {
        using var presentation = Presentation.Load(new MemoryStream(Signed()));
        Edit(presentation);
        presentation.Security.Signatures.Add(new SignatureRequest(OtherRsaCertificate));

        (byte[] saved, _) = Save(presentation, SignatureSavePolicy.KeepInvalid);

        IReadOnlyList<DigitalSignature> results = Verify(saved, RsaCertificate, OtherRsaCertificate);
        CollectionAssert.AreEqual(new[] { SignatureValidity.Invalid, SignatureValidity.Valid }, results.Select(static result => result.Validity).ToArray());
    }

    [TestMethod]
    public void OfTwoSignatures_OnlyTheOneWhoseContentIsNotCopiedIsRemoved()
    {
        using var first = Presentation.Load(new MemoryStream(Signed()));
        first.Security.Signatures.Add(new SignatureRequest(OtherRsaCertificate));
        (byte[] two, _) = Save(first, SignatureSavePolicy.Fail);

        // The first signature now names a part that the package does not have; the second is untouched.
        byte[] broken = Replace(two, Signature1, Read(two, Signature1)!.Replace("/ppt/slides/slide1.xml?", "/ppt/slides/slide9.xml?", StringComparison.Ordinal));
        using var second = Presentation.Load(new MemoryStream(broken));

        (byte[] saved, int warnings) = Save(second, SignatureSavePolicy.RemoveInvalidated);

        Assert.AreEqual(1, warnings);
        CollectionAssert.DoesNotContain(SignatureItems(saved), Signature1);
        DigitalSignature result = Assert.ContainsSingle(Verify(saved, RsaCertificate, OtherRsaCertificate));
        Assert.AreEqual(SignatureValidity.Valid, result.Validity, string.Join(", ", result.Problems));
    }

    [TestMethod]
    public void ASaveToAnotherFamily_WarnsThatTheSignaturesAreDropped()
    {
        using var presentation = Presentation.Load(new MemoryStream(Signed()));
        var table = new FormatTable([], [new FakePresentationWriter(DocumentFormat.Odp)]);
        var sink = new CollectingDiagnosticsSink();

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Odp, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } }, table);

        Assert.AreEqual(1, sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS3203"));
    }

    [TestMethod]
    public void FlatXml_LeavesTheSignaturesOutWhateverThePolicy()
    {
        using var presentation = Presentation.Load(new MemoryStream(Signed()));

        (byte[] saved, int warnings) = Save(presentation, SignatureSavePolicy.Fail, DocumentFormat.PptxFlatXml);

        Assert.AreEqual(1, warnings);
        Assert.DoesNotContain("_xmlsignatures", System.Text.Encoding.UTF8.GetString(saved));
    }
}
