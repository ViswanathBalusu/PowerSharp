// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Signatures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Formats.Odf.Signatures;

/// <summary>Tests of <see cref="OdfSigner"/> (T23.21.02, FR-ODP-363): what a save signs, checked with the reader of the signatures.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-363")]
public sealed class OdfSignerTests
{
    private const string SignatureFile = "META-INF/documentsignatures.xml";
    private static readonly XNamespace s_dsig = "http://www.w3.org/2000/09/xmldsig#";
    private static readonly XNamespace s_xades = "http://uri.etsi.org/01903/v1.3.2#";

    private sealed class Tsa : ITimestampClient
    {
        public ValueTask<ReadOnlyMemory<byte>> GetTimestampTokenAsync(ReadOnlyMemory<byte> digest, HashAlgorithmName hashAlgorithm, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("The service does not answer.");
        }
    }

    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.EnsureNotes().NotesText!.SetText("Notes");
        return presentation;
    }

    private static SaveOptions Options(OdfVersion version = OdfVersion.Odf13)
    {
        return new SaveOptions { TimeProvider = new FixedTime(), Odp = new OdpSaveOptions { Version = version } };
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format = DocumentFormat.Odp, SaveOptions? options = null)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format, options ?? Options());
        return output.ToArray();
    }

    private static byte[] Signed(params SignatureRequest[] requests)
    {
        using Presentation presentation = Deck();
        foreach (SignatureRequest request in requests)
        {
            presentation.Security.Signatures.Add(request);
        }

        return Save(presentation);
    }

    private static IReadOnlyList<DigitalSignature> Verify(byte[] file, params X509Certificate2[] trusted)
    {
        using var loaded = Presentation.Load(new MemoryStream(file));
        return loaded.Security.Signatures.Verify(Trusting(trusted));
    }

    private static void AssertValid(DigitalSignature signature)
    {
        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, string.Join(", ", signature.Problems));
        Assert.IsTrue(signature.CoversDocument);
        Assert.AreEqual(SignatureKind.OdfXmlDsig, signature.Kind);
    }

    private static XDocument SignaturesOf(byte[] file)
    {
        return XDocument.Parse(Item(file, SignatureFile));
    }

    private static string Item(byte[] file, string item)
    {
        return Read(file, item) ?? throw new AssertFailedException("The package has no " + item + ".");
    }

    private static byte[] Change(byte[] file, string item, Func<byte[], byte[]> change)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry? entry = zip.GetEntry(item);
            byte[] content = [];
            if (entry is not null)
            {
                using var old = new MemoryStream();
                using (Stream source = entry.Open())
                {
                    source.CopyTo(old);
                }

                content = old.ToArray();
                entry.Delete();
            }

            using Stream target = zip.CreateEntry(item).Open();
            target.Write(change(content));
        }

        return stream.ToArray();
    }

    [TestMethod]
    [DataRow("SHA256", SignatureAlgorithmChoice.Auto)]
    [DataRow("SHA384", SignatureAlgorithmChoice.RsaPkcs1)]
    [DataRow("SHA512", SignatureAlgorithmChoice.RsaPss)]
    public void SignedDeck_IsValidAndSaysWhoWhenAndWhy(string hash, SignatureAlgorithmChoice algorithm)
    {
        byte[] file = Signed(new SignatureRequest(RsaCertificate) { Comments = "Approved\r\nfor <release>", Hash = new HashAlgorithmName(hash), Algorithm = algorithm });

        DigitalSignature signature = Verify(file, RsaCertificate).Single();

        OdfInteropOutput.Keep("signed", $"{hash}-{algorithm}.odp", file);
        AssertValid(signature);
        Assert.AreEqual(RsaCertificate.Thumbprint, signature.Certificate!.Thumbprint);
        Assert.AreEqual("Approved\nfor <release>", signature.Comments);
        Assert.AreEqual(SigningTime, signature.SigningTime);
        Assert.AreEqual(XadesLevel.BaselineB, signature.XadesLevel);
    }

    [TestMethod]
    public void EllipticKey_SignsToo()
    {
        X509Certificate2 certificate = EcCertificate(ECCurve.NamedCurves.nistP256);

        byte[] file = Signed(new SignatureRequest(certificate));

        OdfInteropOutput.Keep("signed", "Ecdsa.odp", file);
        AssertValid(Verify(file, certificate).Single());
    }

    [TestMethod]
    public void CanonicalForm_IsTheExclusiveOne()
    {
        // LibreOffice 26.8 calls a signature with the inclusive form invalid when the root of the signature file has a prefix.
        XDocument signatures = SignaturesOf(Signed(new SignatureRequest(RsaCertificate)));

        string?[] forms = [.. signatures.Descendants().Where(static element => element.Name == s_dsig + "CanonicalizationMethod" || element.Name == s_dsig + "Transform").Select(static element => element.Attribute("Algorithm")?.Value)];
        Assert.HasCount(3, forms);
        Assert.IsTrue(forms.All(static form => form == "http://www.w3.org/2001/10/xml-exc-c14n#"), string.Join(", ", forms));
    }

    [TestMethod]
    [DataRow(OdfVersion.Odf12, "1.2")]
    [DataRow(OdfVersion.Odf13, "1.3")]
    [DataRow(OdfVersion.Odf14, "1.4")]
    public void SignatureFile_HasTheEditionOfThePackageAndFollowsTheSchema(OdfVersion version, string text)
    {
        using Presentation presentation = Deck();
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));

        byte[] file = Save(presentation, options: Options(version));

        XElement root = SignaturesOf(file).Root!;
        Assert.AreEqual(text, root.Attribute(root.Name.Namespace + "version")?.Value);
        OdfSchemaValidation.AssertValidWhenCached(file);
        OdfInteropOutput.Keep("signed", $"{version}.odp", file);
    }

    [TestMethod]
    public void EveryFile_HasOneReferenceWithoutATransformAndAMediaType()
    {
        byte[] file = Signed(new SignatureRequest(RsaCertificate));

        XElement signature = SignaturesOf(file).Root!.Elements(s_dsig + "Signature").Single();
        XElement[] references = [.. signature.Element(s_dsig + "SignedInfo")!.Elements(s_dsig + "Reference").Where(static reference => reference.Attribute("URI")!.Value[0] != '#')];
        using var zip = new ZipArchive(new MemoryStream(file));
        CollectionAssert.AreEquivalent(
            zip.Entries.Select(static entry => entry.FullName).Where(static name => name != SignatureFile).ToArray(),
            references.Select(static reference => Uri.UnescapeDataString(reference.Attribute("URI")!.Value)).ToArray());
        Assert.IsTrue(references.All(static reference => reference.Element(s_dsig + "Transforms") is null));
        CollectionAssert.AreEqual(
            references.Select(static reference => "#" + reference.Attribute("Id")!.Value).ToArray(),
            signature.Descendants(s_xades + "DataObjectFormat").Select(static format => format.Attribute("ObjectReference")!.Value).ToArray());
        Assert.HasCount(1, signature.Descendants(s_xades + "SigningCertificateV2"));

        // The manifest does not list the signature file, and mimetype is still the first item and stored.
        Assert.DoesNotContain("documentsignatures", Item(file, "META-INF/manifest.xml"));
        Assert.AreEqual("mimetype", zip.Entries[0].FullName);
        Assert.AreEqual(zip.Entries[0].Length, zip.Entries[0].CompressedLength);
    }

    [TestMethod]
    public void SigningChangesNoOtherFile()
    {
        using Presentation presentation = Deck();
        byte[] plain = Save(presentation);
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        byte[] signed = Save(presentation);

        using var before = new ZipArchive(new MemoryStream(plain));
        foreach (ZipArchiveEntry entry in before.Entries)
        {
            Assert.AreEqual(Read(plain, entry.FullName), Read(signed, entry.FullName), entry.FullName);
        }

        CollectionAssert.AreEqual(signed, Save(presentation), "Two saves with one time and an RSA key give one file.");
    }

    [TestMethod]
    [DataRow("content.xml")]
    [DataRow("mimetype")]
    [DataRow("META-INF/manifest.xml")]
    public void ChangedFile_InvalidatesTheSignature(string item)
    {
        byte[] file = Signed(new SignatureRequest(RsaCertificate));

        // A comment or a space that canonical XML would leave out counts too.
        byte[] changed = Change(file, item, content => item == "mimetype" ? [.. content[..^1], (byte)'x'] : [.. content, .. "<!--x-->"u8]);

        using OperationScope scope = Scope(out _);
        IReadOnlyList<DigitalSignature> signatures;
        try
        {
            signatures = Verify(changed, RsaCertificate);
        }
        catch (PowerSharpException) when (item == "mimetype")
        {
            // A package of another type is not a presentation at all.
            return;
        }

        Assert.AreEqual(SignatureValidity.Invalid, signatures.Single().Validity);
    }

    [TestMethod]
    public void AddedFile_InvalidatesTheSignature()
    {
        byte[] changed = Change(Signed(new SignatureRequest(RsaCertificate)), "Pictures/added.bin", static _ => [1, 2, 3]);

        DigitalSignature signature = Verify(changed, RsaCertificate).Single();

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        Assert.IsFalse(signature.CoversDocument);
        Assert.IsTrue(signature.Problems.Any(static problem => problem.Kind == SignatureProblemKind.IncompleteCoverage));
    }

    [TestMethod]
    public void SeveralSigners_AreEachValidWithIdentifiersOfTheirOwn()
    {
        byte[] file = Signed(new SignatureRequest(RsaCertificate), new SignatureRequest(OtherRsaCertificate) { SignerRole = "Editor", Hash = HashAlgorithmName.SHA384 });

        IReadOnlyList<DigitalSignature> signatures = Verify(file, RsaCertificate, OtherRsaCertificate);

        Assert.HasCount(2, signatures);
        AssertValid(signatures[0]);
        AssertValid(signatures[1]);
        string[] identifiers = [.. SignaturesOf(file).Descendants().Attributes("Id").Select(static id => id.Value)];
        CollectionAssert.AllItemsAreUnique(identifiers);
    }

    [TestMethod]
    [Requirement("FR-ODP-361")]
    public void SigningAnUnchangedSignedFile_KeepsTheFirstSignature()
    {
        byte[] first = Signed(new SignatureRequest(RsaCertificate));
        using var loaded = Presentation.Load(new MemoryStream(first));
        loaded.Security.Signatures.Add(new SignatureRequest(OtherRsaCertificate));

        byte[] both = Save(loaded);

        IReadOnlyList<DigitalSignature> signatures = Verify(both, RsaCertificate, OtherRsaCertificate);
        Assert.HasCount(2, signatures);
        AssertValid(signatures[0]);
        AssertValid(signatures[1]);
        Assert.AreEqual(OtherRsaCertificate.Thumbprint, signatures[1].Certificate!.Thumbprint);
    }

    [TestMethod]
    [Requirement("FR-ODP-361")]
    public void SigningAChangedSignedFile_LeavesOutTheFirstSignature()
    {
        using var loaded = Presentation.Load(new MemoryStream(Signed(new SignatureRequest(RsaCertificate))));
        loaded.Slides[0].EnsureNotes().NotesText!.SetText("Changed");
        loaded.Security.Signatures.Add(new SignatureRequest(OtherRsaCertificate));
        var sink = new CollectingDiagnosticsSink();

        byte[] file = Save(loaded, options: Options() with { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        AssertValid(Verify(file, OtherRsaCertificate).Single());
        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS2334"));
    }

    [TestMethod]
    public void Template_IsSignedToo()
    {
        using Presentation presentation = Deck();
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));

        AssertValid(Verify(Save(presentation, DocumentFormat.Otp), RsaCertificate).Single());
    }

    [TestMethod]
    public void FlatDocument_IsRefusedAndNothingIsWritten()
    {
        using Presentation presentation = Deck();
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        var output = new MemoryStream();

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(output, DocumentFormat.Fodp));

        Assert.Contains("cannot be signed", exception.Message);
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-360")]
    public void EncryptedDocument_IsRefusedAndNothingIsWritten()
    {
        using Presentation presentation = Deck();
        presentation.Security.SetPassword(SecretValue.FromChars("test only"));
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        var output = new MemoryStream();

        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(output, DocumentFormat.Odp));

        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void RequestThatCannotBeCarriedOut_WritesNothing()
    {
        using X509Certificate2 publicOnly = X509CertificateLoader.LoadCertificate(RsaCertificate.RawData);
        SignatureRequest[] requests =
        [
            new(publicOnly),
            new(RsaCertificate) { Level = XadesLevel.BaselineT },
            new(RsaCertificate) { Comments = "\u0001" },
        ];
        foreach (SignatureRequest request in requests)
        {
            using Presentation presentation = Deck();
            presentation.Security.Signatures.Add(request);
            var output = new MemoryStream();

            _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(output, DocumentFormat.Odp));

            Assert.AreEqual(0, output.Length);
        }

        using Presentation longTerm = Deck();
        longTerm.Security.Signatures.Add(new SignatureRequest(RsaCertificate) { Level = XadesLevel.BaselineLT, TimestampClient = new Tsa() });
        var target = new MemoryStream();
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => longTerm.Save(target, DocumentFormat.Odp));
        Assert.AreEqual(0, target.Length);
    }

    [TestMethod]
    public void NamesThatAUriCannotHold_AreEscaped()
    {
        byte[] package = Change(Signed(), "Pictures/a b#1%é.bin", static _ => [1, 2, 3]);
        using OperationScope scope = Scope(out _);
        var output = new MemoryStream();

        OdfSigner.Sign(new MemoryStream(package), [new SignatureRequest(RsaCertificate)], output, scope);

        // The time of the scope is not that of the save options.
        DigitalSignature signature = Verify(output.ToArray(), RsaCertificate).Single();
        Assert.IsTrue(signature.CoversDocument, string.Join(", ", signature.Problems));
        Assert.Contains("URI=\"Pictures/a%20b%231%25%C3%A9.bin\"", Item(output.ToArray(), SignatureFile));
    }

    [TestMethod]
    public void UnreadableSignatureFile_IsNotReplaced()
    {
        byte[] package = Change(Signed(), SignatureFile, static _ => "<x/>"u8.ToArray());
        using OperationScope scope = Scope(out CollectingDiagnosticsSink sink);
        var output = new MemoryStream();

        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => OdfSigner.Sign(new MemoryStream(package), [new SignatureRequest(RsaCertificate)], output, scope));

        Assert.AreEqual(0, output.Length);
        Assert.IsTrue(sink.Diagnostics.Any(diagnostic => diagnostic.Code == thrown.Code), "The failure is reported to the sink too.");
    }
}
