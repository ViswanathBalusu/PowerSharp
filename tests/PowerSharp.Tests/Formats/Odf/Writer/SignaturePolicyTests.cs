// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="SignaturePolicy"/> (T23.15.02, FR-ODP-361, FR-ODP-395) and of the signature list of a loaded ODF file, on files that are written and signed here:
/// a signature is there after a save only when it still holds.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-361")]
public sealed class SignaturePolicyTests
{
    private const string DocumentSignatures = "META-INF/documentsignatures.xml";
    private const string MacroSignatures = "META-INF/macrosignatures.xml";
    private const string Module = "<module>Sub Main</module>";

    private static VerificationOptions Trusting()
    {
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true };
        _ = policy.CustomTrustStore.Add(RsaCertificate);
        return new VerificationOptions { ChainPolicy = policy, VerificationTime = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero) };
    }

    private static byte[] Deck(string? password = null)
    {
        using var presentation = Presentation.Create();
        var bounds = new Rect2D(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(6), Length.FromCentimeters(4));
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, bounds, "Signed text");
        if (password is not null)
        {
            presentation.Security.SetPassword(SecretValue.FromChars(password));
        }

        return Save(presentation);
    }

    private static byte[] Save(Presentation presentation, SaveOptions? options = null, DocumentFormat format = DocumentFormat.Odp)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, format, options);
        return stream.ToArray();
    }

    private static Presentation Load(byte[] bytes)
    {
        return Presentation.Load(new MemoryStream(bytes));
    }

    private static string Signature(string id, IEnumerable<(string Name, byte[] Content)> files)
    {
        string references = string.Concat(files.Select(static file => "<Reference URI=\"" + Uri.EscapeDataString(file.Name).Replace("%2F", "/", StringComparison.Ordinal)
            + "\"><DigestMethod Algorithm=\"" + Sha256 + "\"></DigestMethod><DigestValue>" + Convert.ToBase64String(SHA256.HashData(file.Content)) + "</DigestValue></Reference>"));
        string info = "<CanonicalizationMethod Algorithm=\"" + C14N + "\"></CanonicalizationMethod><SignatureMethod Algorithm=\"" + RsaSha256 + "\"></SignatureMethod>" + references + "</SignedInfo>";
        byte[] value = RsaPkcs1(HashAlgorithmName.SHA256)(Encoding.UTF8.GetBytes("<SignedInfo xmlns=\"" + Dsig + "\">" + info));
        return "<Signature xmlns=\"" + Dsig + "\" Id=\"" + id + "\"><SignedInfo>" + info + "<SignatureValue>" + Convert.ToBase64String(value) + "</SignatureValue><KeyInfo><X509Data><X509Certificate>"
            + Convert.ToBase64String(RsaCertificate.RawData) + "</X509Certificate></X509Data></KeyInfo></Signature>";
    }

    private static byte[] SignatureFile(params string[] signatures)
    {
        return Encoding.UTF8.GetBytes("<document-signatures xmlns=\"urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0\">" + string.Concat(signatures) + "</document-signatures>");
    }

    // Signs every file of a package, as an office program does, and gives the package with the signatures.
    private static byte[] Sign(byte[] package, int signers = 1, bool withMacros = false)
    {
        List<(string Name, byte[] Content)> files = Entries(package);
        if (withMacros)
        {
            files.Add(("Basic/Standard/Module1.xml", Encoding.UTF8.GetBytes(Module)));
            files.Add((MacroSignatures, SignatureFile(Signature("macro", files.Where(static file => file.Name.StartsWith("Basic/", StringComparison.Ordinal))))));
        }

        var zip = new ZipBuilder();
        foreach ((string name, byte[] content) in files)
        {
            zip.Add(name, content);
        }

        (string, byte[])[] signed = [.. files.Where(static file => file.Name != MacroSignatures)];
        zip.Add(DocumentSignatures, SignatureFile([.. Enumerable.Range(1, signers).Select(i => Signature("S" + i, signed))]));
        return zip.Build();
    }

    private static List<(string Name, byte[] Content)> Entries(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        var files = new List<(string, byte[])>();
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using Stream stream = entry.Open();
            using var content = new MemoryStream();
            stream.CopyTo(content);
            files.Add((entry.FullName, content.ToArray()));
        }

        return files;
    }

    private static string[] Names(byte[] package)
    {
        return [.. Entries(package).Select(static file => file.Name)];
    }

    private static (byte[] Bytes, string[] Codes) SaveWithCodes(Presentation presentation, SaveOptions? options = null, DocumentFormat format = DocumentFormat.Odp)
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] bytes = Save(presentation, (options ?? new SaveOptions()) with { Diagnostics = new DiagnosticsOptions { Sink = sink } }, format);
        return (bytes, [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)]);
    }

    [TestMethod]
    [Requirement("FR-ODP-360")]
    public void Load_ListsTheSignatures_AndVerifiesThem()
    {
        using Presentation presentation = Load(Sign(Deck()));

        DigitalSignature signature = Assert.ContainsSingle(presentation.Security.Signatures.Verify(Trusting()));

        Assert.AreEqual(SignatureKind.OdfXmlDsig, signature.Kind);
        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, string.Join(", ", signature.Problems));
        Assert.IsTrue(signature.CoversDocument);
        Assert.HasCount(1, presentation.Security.Signatures);
    }

    [TestMethod]
    [Requirement("FR-ODP-360")]
    public void Load_AFileThatWasChangedAfterSigning_HasAnInvalidSignature()
    {
        var zip = new ZipBuilder();
        foreach ((string name, byte[] content) in Entries(Sign(Deck())))
        {
            zip.Add(name, name == "content.xml" ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(content).Replace("Signed text", "Other text", StringComparison.Ordinal)) : content);
        }

        using Presentation presentation = Load(zip.Build());

        DigitalSignature signature = Assert.ContainsSingle(presentation.Security.Signatures.Verify(Trusting()));
        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        Assert.IsTrue(signature.Problems.Any(static problem => problem.Kind == SignatureProblemKind.ContentChanged && problem.Part == "content.xml"), string.Join(", ", signature.Problems));
    }

    [TestMethod]
    [Requirement("FR-ODP-395")]
    public void Save_Unchanged_KeepsTheFileAndItsValidSignature()
    {
        byte[] signed = Sign(Deck(), withMacros: true);
        using Presentation presentation = Load(signed);
        _ = presentation.Security.Signatures.Count;
        _ = presentation.Slides[0].Shapes.Shapes[0].GetEffectiveFrame();

        (byte[] saved, string[] codes) = SaveWithCodes(presentation);

        CollectionAssert.AreEqual(signed, saved);
        Assert.DoesNotContain("PS2334", codes);
        Assert.IsEmpty(PptConversion.Preview(presentation, DocumentFormat.Odp).Losses);
        using Presentation again = Load(saved);
        Assert.AreEqual(SignatureValidity.Valid, again.Security.Signatures.Verify(Trusting()).Single().Validity);
    }

    [TestMethod]
    public void Save_Edited_RemovesTheSignatureAndReportsIt()
    {
        using Presentation presentation = Load(Sign(Deck()));
        presentation.Slides[0].Name = "Changed";

        ConversionReport preview = PptConversion.Preview(presentation, DocumentFormat.Odp);
        (byte[] saved, string[] codes) = SaveWithCodes(presentation);

        Assert.DoesNotContain(DocumentSignatures, Names(saved));
        Assert.HasCount(1, codes.Where(static code => code == "PS2334").ToArray());
        Assert.IsTrue(preview.Losses.Any(static loss => loss.Code == "PS2334"));
        using Presentation again = Load(saved);
        Assert.IsEmpty(again.Security.Signatures);
        Assert.AreEqual("Changed", again.Slides[0].Name);
    }

    [TestMethod]
    public void Save_UnchangedButAskedForSomethingElse_RemovesTheSignature()
    {
        using Presentation presentation = Load(Sign(Deck()));
        SaveOptions[] options =
        [
            new() { UpdateModifiedTime = true },
            new() { Slides = [presentation.Slides[0]] },
            new() { Statistics = StatisticsPolicy.Always },
            new() { Odp = new OdpSaveOptions { Version = OdfVersion.Odf12 } },
            new() { Odp = new OdpSaveOptions { Extensions = OdfExtensions.None } },
        ];

        foreach (SaveOptions option in options)
        {
            (byte[] saved, string[] codes) = SaveWithCodes(presentation, option);
            Assert.DoesNotContain(DocumentSignatures, Names(saved));
            Assert.Contains("PS2334", codes);
        }

        (byte[] template, string[] templateCodes) = SaveWithCodes(presentation, format: DocumentFormat.Otp);
        Assert.DoesNotContain(DocumentSignatures, Names(template));
        Assert.Contains("PS2334", templateCodes);
        Assert.Contains("PS2334", SaveWithCodes(presentation, format: DocumentFormat.Fodp).Codes);
        Assert.Contains("PS2334", SaveWithCodes(presentation, format: DocumentFormat.Pptx).Codes);
    }

    [TestMethod]
    public void Save_WhenASignatureMustNotBeLost_WritesNothing()
    {
        using Presentation presentation = Load(Sign(Deck()));
        var options = new SaveOptions { Security = new SecuritySaveOptions { Signatures = SignatureSavePolicy.Fail } };
        Assert.Contains(DocumentSignatures, Names(Save(presentation, options)));

        presentation.Slides[0].Name = "Changed";
        using var stream = new MemoryStream();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Save(stream, DocumentFormat.Odp, options));
        Assert.AreEqual(0, stream.Length);
    }

    [TestMethod]
    public void Save_WithAPassword_RemovesTheSignatures()
    {
        using Presentation presentation = Load(Sign(Deck(), withMacros: true));
        presentation.Security.SetPassword(SecretValue.FromChars("open sesame"));

        (byte[] saved, string[] codes) = SaveWithCodes(presentation);

        Assert.DoesNotContain(DocumentSignatures, Names(saved));
        Assert.DoesNotContain(MacroSignatures, Names(saved));
        Assert.Contains("PS2334", codes);
    }

    [TestMethod]
    [Requirement("FR-ODP-360")]
    public void ASignedEncryptedFile_IsNeverReportedValid_AndNotWrittenAgain()
    {
        using var presentation = Presentation.Load(new MemoryStream(Sign(Deck("open sesame"))), new LoadOptions { Password = SecretValue.FromChars("open sesame") });

        DigitalSignature signature = Assert.ContainsSingle(presentation.Security.Signatures.Verify(Trusting()));
        Assert.AreNotEqual(SignatureValidity.Valid, signature.Validity);
        Assert.IsFalse(signature.Problems.Any(static problem => problem.Kind == SignatureProblemKind.ContentChanged), string.Join(", ", signature.Problems));

        presentation.Security.RemovePassword();
        (byte[] saved, string[] codes) = SaveWithCodes(presentation);
        Assert.DoesNotContain(DocumentSignatures, Names(saved));
        Assert.Contains("PS2334", codes);
        using Presentation plain = Load(saved);
        Assert.HasCount(1, plain.Slides);
    }

    [TestMethod]
    [Requirement("FR-ODP-362")]
    public void Save_Edited_KeepsTheMacrosAndTheirOwnSignature()
    {
        using Presentation presentation = Load(Sign(Deck(), withMacros: true));
        presentation.Slides[0].Name = "Changed";

        byte[] saved = Save(presentation);

        Assert.Contains(MacroSignatures, Names(saved));
        Assert.AreEqual(Module, Encoding.UTF8.GetString(Entries(saved).Single(static file => file.Name == "Basic/Standard/Module1.xml").Content));
    }

    [TestMethod]
    public void Remove_TakesOneSignatureOut_AndTheSaveReportsOnlyTheOthers()
    {
        using Presentation presentation = Load(Sign(Deck(), signers: 2));
        SignatureCollection signatures = presentation.Security.Signatures;
        Assert.HasCount(2, signatures);

        signatures.Remove(signatures[0]);
        Assert.HasCount(1, signatures);
        Assert.HasCount(1, signatures.Verify(Trusting()));
        (byte[] saved, string[] codes) = SaveWithCodes(presentation);
        Assert.DoesNotContain(DocumentSignatures, Names(saved));
        Assert.Contains("PS2334", codes);

        signatures.Remove(signatures.Verify(Trusting())[0]);
        Assert.IsEmpty(signatures);
        Assert.DoesNotContain("PS2334", SaveWithCodes(presentation).Codes);
    }

    [TestMethod]
    public void Clear_TakesEverySignatureOutWithoutARemark()
    {
        using Presentation presentation = Load(Sign(Deck()));

        presentation.Security.Signatures.Clear();
        (byte[] saved, string[] codes) = SaveWithCodes(presentation);

        Assert.IsEmpty(presentation.Security.Signatures);
        Assert.DoesNotContain(DocumentSignatures, Names(saved));
        Assert.DoesNotContain("PS2334", codes);
    }

    [TestMethod]
    public void ALoadThatLeavesMacrosOut_IsNotWrittenAgainWithThem()
    {
        using var presentation = Presentation.Load(new MemoryStream(Sign(Deck(), withMacros: true)), new LoadOptions { DropEmbeddedBinaries = true });

        (byte[] saved, string[] codes) = SaveWithCodes(presentation);

        Assert.IsFalse(Names(saved).Any(static name => name.StartsWith("Basic/", StringComparison.Ordinal)));
        Assert.DoesNotContain(MacroSignatures, Names(saved));
        Assert.Contains("PS2334", codes);
    }
}
