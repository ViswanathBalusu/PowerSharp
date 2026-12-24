// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats;
using PowerSharp.Tests.Formats.Pptx;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>Tests of <see cref="SignatureCollection.Remove"/> and <see cref="SignatureCollection.Clear"/> (T32.07.03, FR-SEC-162).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-162")]
public sealed class SignatureRemovalTests
{
    private static byte[] Signed(params X509Certificate2[] certificates)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        _ = slide.Shapes.Shapes.AddTextBox(default, "text");
        foreach (X509Certificate2 certificate in certificates)
        {
            presentation.Security.Signatures.Add(new SignatureRequest(certificate));
        }

        return EncryptedSaveTests.Save(presentation);
    }

    private static (byte[] Saved, int Warnings) Save(Presentation presentation, DocumentFormat format = DocumentFormat.Pptx, FormatTable? table = null)
    {
        var sink = new CollectingDiagnosticsSink();
        var output = new MemoryStream();
        var options = new SaveOptions { Security = new SecuritySaveOptions { Signatures = SignatureSavePolicy.Fail }, Diagnostics = new DiagnosticsOptions { Sink = sink } };
        if (table is null)
        {
            presentation.Save(output, format, options);
        }
        else
        {
            presentation.Save(output, format, options, table);
        }

        return (output.ToArray(), sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS3203"));
    }

    private static string[] SignatureItems(byte[] package)
    {
        return [.. PptxPropertyDeck.Entries(package).Select(static entry => entry.Name).Where(static name => name.StartsWith("_xmlsignatures/", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
    }

    private static void AssertUnsigned(byte[] package)
    {
        Assert.IsEmpty(SignatureItems(package));
        Assert.DoesNotContain("digital-signature", Read(package, "_rels/.rels")!);
        Assert.DoesNotContain("digital-signature", Read(package, "[Content_Types].xml")!);
        using var again = Presentation.Load(package);
        Assert.HasCount(1, again.Slides);
        Assert.IsEmpty(again.Security.Signatures);
    }

    [TestMethod]
    public void Clear_LeavesNoSignatureStructure()
    {
        using var presentation = Presentation.Load(Signed(RsaCertificate, OtherRsaCertificate));
        Assert.HasCount(2, presentation.Security.Signatures);

        presentation.Security.Signatures.Clear();
        (byte[] saved, int warnings) = Save(presentation);

        Assert.IsEmpty(presentation.Security.Signatures);
        Assert.IsEmpty(presentation.Security.Signatures.Verify());
        Assert.AreEqual(0, warnings, "What the caller removed is not reported as lost.");
        AssertUnsigned(saved);
    }

    [TestMethod]
    public void Clear_WithAnEditAndThePolicyFail_Saves()
    {
        using var presentation = Presentation.Load(Signed(RsaCertificate));
        ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Runs.First().Text = "changed";
        presentation.Security.Signatures.Clear();

        (byte[] saved, _) = Save(presentation);

        AssertUnsigned(saved);
    }

    [TestMethod]
    public void Clear_DropsTheRequests_AndANewOneIsTheOnlySignature()
    {
        using var presentation = Presentation.Load(Signed(RsaCertificate));
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        presentation.Security.Signatures.Clear();
        AssertUnsigned(Save(presentation).Saved);

        presentation.Security.Signatures.Add(new SignatureRequest(OtherRsaCertificate));
        (byte[] saved, _) = Save(presentation);

        DigitalSignature result = Assert.ContainsSingle(Verify(saved, OtherRsaCertificate));
        Assert.AreEqual(OtherRsaCertificate.Thumbprint, result.Certificate!.Thumbprint);
        Assert.AreEqual(SignatureValidity.Valid, result.Validity, string.Join(", ", result.Problems));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void Remove_OfOneOfTwo_KeepsTheOtherValid(int index)
    {
        X509Certificate2[] signers = [RsaCertificate, OtherRsaCertificate];
        using var presentation = Presentation.Load(Signed(signers));
        SignatureCollection signatures = presentation.Security.Signatures;

        // An object that Verify returned names the same signature.
        signatures.Remove(signatures.Verify(Trusting(signers))[index]);
        (byte[] saved, int warnings) = Save(presentation);

        Assert.HasCount(1, signatures);
        Assert.AreEqual(signers[1 - index].Thumbprint, signatures[0].Certificate!.Thumbprint);
        Assert.HasCount(1, signatures.Verify());
        Assert.AreEqual(0, warnings);
        CollectionAssert.AreEqual(
            new[] { "_xmlsignatures/_rels/origin.sigs.rels", "_xmlsignatures/origin.sigs", "_xmlsignatures/sig" + (2 - index) + ".xml" }, SignatureItems(saved));
        DigitalSignature result = Assert.ContainsSingle(Verify(saved, signers));
        Assert.AreEqual(signers[1 - index].Thumbprint, result.Certificate!.Thumbprint);
        Assert.AreEqual(SignatureValidity.Valid, result.Validity, string.Join(", ", result.Problems));
    }

    [TestMethod]
    public void Remove_OfTheLast_RemovesTheOrigin()
    {
        using var presentation = Presentation.Load(Signed(RsaCertificate, OtherRsaCertificate));
        SignatureCollection signatures = presentation.Security.Signatures;
        signatures.Remove(signatures[0]);
        signatures.Remove(signatures[0]);

        (byte[] saved, int warnings) = Save(presentation);

        Assert.AreEqual(0, warnings);
        AssertUnsigned(saved);
    }

    [TestMethod]
    public void Remove_OfWhatIsNotInTheCollection_Throws()
    {
        using var presentation = Presentation.Load(Signed(RsaCertificate));
        using var other = Presentation.Load(Signed(OtherRsaCertificate));
        SignatureCollection signatures = presentation.Security.Signatures;
        DigitalSignature signature = signatures[0];

        Assert.ThrowsExactly<ArgumentNullException>(() => signatures.Remove(null!));
        Assert.ThrowsExactly<ArgumentException>(() => signatures.Remove(other.Security.Signatures[0]));
        signatures.Remove(signature);
        Assert.ThrowsExactly<ArgumentException>(() => signatures.Remove(signature));
        Assert.IsEmpty(signatures);
    }

    [TestMethod]
    public void Clear_OfAStructureThatCannotBeRead_RemovesItAndKeepsTheSlides()
    {
        // The origin has another content type, and the first signature relationship leads to a slide.
        byte[] signed = Signed(RsaCertificate);
        byte[] types = Replace(signed, "[Content_Types].xml", Read(signed, "[Content_Types].xml")!.Replace("digital-signature-origin", "digital-signature-other", StringComparison.Ordinal));
        byte[] damaged = Replace(
            types, "_xmlsignatures/_rels/origin.sigs.rels", Read(types, "_xmlsignatures/_rels/origin.sigs.rels")!.Replace("sig1.xml", "../ppt/slides/slide1.xml", StringComparison.Ordinal));
        using var presentation = Presentation.Load(damaged);
        presentation.Security.Signatures.Clear();

        AssertUnsigned(Save(presentation).Saved);
    }

    [TestMethod]
    public void Clear_SaysNothingAtASaveToAnotherFamily()
    {
        using var presentation = Presentation.Load(Signed(RsaCertificate));
        presentation.Security.Signatures.Clear();

        Assert.AreEqual(0, Save(presentation, DocumentFormat.Odp, new FormatTable([], [new FakePresentationWriter(DocumentFormat.Odp)])).Warnings);
        Assert.AreEqual(0, Save(presentation, DocumentFormat.PptxFlatXml).Warnings);
    }
}
