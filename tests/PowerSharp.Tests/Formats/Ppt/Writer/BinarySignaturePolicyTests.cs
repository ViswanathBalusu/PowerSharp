// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="BinarySignaturePolicy"/> (T32.09.03, FR-SEC-172) on binary files that are written and signed here: an unchanged save keeps signatures that hold, and every other
/// save leaves them out and says so.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-172")]
public sealed class BinarySignaturePolicyTests
{
    private const string Removed = "PS3203";
    private static readonly byte[] s_legacySignature = [1, 2, 3, 4, 5];

    internal static byte[] Deck(string? password = null)
    {
        using var presentation = Presentation.Create();
        var bounds = new Rect2D(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(6), Length.FromCentimeters(4));
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, bounds, "Signed text");
        if (password is not null)
        {
            presentation.Security.SetPassword(SecretValue.FromChars(password));
        }

        return Save(presentation).Bytes;
    }

    private static (byte[] Bytes, string[] Codes) Save(Presentation presentation, SaveOptions? options = null, DocumentFormat format = DocumentFormat.Ppt)
    {
        var sink = new CollectingDiagnosticsSink();
        using var stream = new MemoryStream();
        presentation.Save(stream, format, (options ?? new SaveOptions()) with { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return (stream.ToArray(), [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)]);
    }

    private static Presentation Load(byte[] bytes, string? password = null)
    {
        using SecretValue? secret = password is null ? null : SecretValue.FromChars(password);
        return Presentation.Load(new MemoryStream(bytes), new LoadOptions { Password = secret });
    }

    private static T Read<T>(byte[] file, Func<CfbStorage, OperationScope, T> read)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        return read(compound.Root, scope);
    }

    // Signs the streams of a file as [MS-OFFCRYPTO] 2.5.2.4 says and adds a signature of the older kind, whose content only has to stay.
    internal static byte[] Sign(byte[] file)
    {
        return Read(file, static (root, scope) =>
        {
            var signer = new Security.Signatures.TestSignatureBuilder();
            using var signed = CompoundFile.Create(CfbVersion.V3);
            signed.Root.ClassId = root.ClassId;
            foreach (CfbStreamEntry entry in root.Entries.OfType<CfbStreamEntry>())
            {
                using Stream content = entry.OpenRead();
                using var copy = new MemoryStream();
                content.CopyTo(copy);
                signed.Root.AddStream(entry.Name).SetContent(copy.ToArray());
                if (entry.Name[0] >= ' ')
                {
                    signer.ManifestReferences.Add("<Reference URI=\"/" + Uri.EscapeDataString(entry.Name) + "\"><DigestMethod Algorithm=\"" + Sha256 + "\"></DigestMethod><DigestValue>"
                        + Convert.ToBase64String(SHA256.HashData(entry.Name == "Current User" ? [] : copy.ToArray())) + "</DigestValue></Reference>");
                }
            }

            signed.Root.AddStorage("_xmlsignatures").AddStream("1681692777").SetContent(Encoding.UTF8.GetBytes(signer.Build()));
            signed.Root.AddStream("_signatures").SetContent(s_legacySignature);
            using var output = new MemoryStream();
            signed.Save(output, new CfbWriteOptions(), scope);
            return output.ToArray();
        });
    }

    private static void AssertKept(byte[] expected, (byte[] Bytes, string[] Codes) saved)
    {
        Assert.IsTrue(expected.AsSpan().SequenceEqual(saved.Bytes), "The file is not the one that was signed.");
        CollectionAssert.DoesNotContain(saved.Codes, Removed);
        DigitalSignature signature = Read(saved.Bytes, static (root, scope) =>
        {
            var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true };
            _ = policy.CustomTrustStore.Add(RsaCertificate);
            var options = new VerificationOptions { ChainPolicy = policy, VerificationTime = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero) };
            return BinaryXmlSignatureReader.Verify(root, options, scope).Single();
        });
        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, string.Join(", ", signature.Problems));
        Assert.IsTrue(signature.CoversDocument);
    }

    private static void AssertRemoved((byte[] Bytes, string[] Codes) saved, bool isReported = true)
    {
        Assert.AreEqual(isReported ? 1 : 0, saved.Codes.Count(static code => code == Removed), string.Join(' ', saved.Codes));
        string[] names = Read(saved.Bytes, static (root, _) => root.Entries.Select(static entry => entry.Name).ToArray());
        CollectionAssert.DoesNotContain(names, "_xmlsignatures");
        CollectionAssert.DoesNotContain(names, "_signatures");
        CollectionAssert.Contains(names, "PowerPoint Document");
    }

    [TestMethod]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pps)]
    public void AnUnchangedSave_KeepsTheSignatures(DocumentFormat format)
    {
        byte[] signed = Sign(Deck());
        using Presentation presentation = Load(signed);
        _ = presentation.Slides[0].Shapes.Shapes.Count;

        AssertKept(signed, Save(presentation, new SaveOptions { Security = new SecuritySaveOptions { Signatures = SignatureSavePolicy.Fail } }, format));
        Assert.IsEmpty(PptConversion.Preview(presentation, new SaveOptions(), format, CancellationToken.None).Losses);

        // A copy loses nothing, so the strictest loss policy has nothing to refuse.
        AssertKept(signed, Save(presentation, new SaveOptions { Ppt = new PptSaveOptions { LossPolicy = ConversionLossPolicy.Fail } }, format));
    }

    [TestMethod]
    public void AnUnchangedSave_OfAnEncryptedFile_KeepsTheSignatures()
    {
        byte[] signed = Sign(Deck("pw"));
        using Presentation presentation = Load(signed, "pw");

        (byte[] bytes, string[] codes) = Save(presentation);

        Assert.IsTrue(signed.AsSpan().SequenceEqual(bytes));
        CollectionAssert.DoesNotContain(codes, Removed);
        CollectionAssert.Contains(codes, "PS3201", "The encryption of the format is weak, whoever wrote it.");
    }

    [TestMethod]
    public void ANewPassword_RemovesThem()
    {
        using Presentation presentation = Load(Sign(Deck("pw")), "pw");
        presentation.Security.RemovePassword();

        AssertRemoved(Save(presentation));
    }

    [TestMethod]
    public void AChangedDeck_LosesThem()
    {
        using Presentation presentation = Load(Sign(Deck()));
        presentation.Slides[0].Name = "Changed";

        (byte[] Bytes, string[] Codes) saved = Save(presentation);
        AssertRemoved(saved);
        Assert.Contains(static loss => loss.Code == Removed, PptConversion.Preview(presentation, new SaveOptions(), DocumentFormat.Ppt, CancellationToken.None).Losses);

        // What was written has no signature, so the next save has nothing to report.
        using Presentation again = Load(saved.Bytes);
        AssertRemoved(Save(again), isReported: false);
    }

    [TestMethod]
    public void AnOptionThatAsksForOtherContent_RemovesThem()
    {
        using Presentation presentation = Load(Sign(Deck()));
        SaveOptions[] options =
        [
            new SaveOptions { UpdateModifiedTime = true },
            new SaveOptions { IncrementRevision = true },
            new SaveOptions { Slides = [presentation.Slides[0]] },
            new SaveOptions { Ppt = new PptSaveOptions { WriteRoundTripRecords = false } },
        ];

        foreach (SaveOptions option in options)
        {
            AssertRemoved(Save(presentation, option));
        }
    }

    [TestMethod]
    public void TheFailPolicy_WritesNothing()
    {
        using Presentation presentation = Load(Sign(Deck()));
        presentation.Slides[0].Name = "Changed";
        using var stream = new MemoryStream();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Save(stream, DocumentFormat.Ppt, new SaveOptions { Security = new SecuritySaveOptions { Signatures = SignatureSavePolicy.Fail } }));

        Assert.AreEqual(0, stream.Length);
    }

    [TestMethod]
    public void Clear_RemovesThemWithoutAReport()
    {
        using Presentation presentation = Load(Sign(Deck()));
        presentation.Security.Signatures.Clear();

        AssertRemoved(Save(presentation), isReported: false);
    }

    [TestMethod]
    public void AnotherFormat_ReportsThem()
    {
        using Presentation presentation = Load(Sign(Deck()));

        string[] codes = Save(presentation, format: DocumentFormat.Pptx).Codes;

        Assert.AreEqual(1, codes.Count(static code => code == Removed), string.Join(' ', codes));
    }

    [TestMethod]
    public void AFileWithoutSignatures_IsWrittenAnew()
    {
        using Presentation presentation = Load(Deck());

        Assert.IsNull(BinarySignaturePolicy.FindUnchangedFile(presentation, new SaveOptions()));
        AssertRemoved(Save(presentation), isReported: false);
    }
}
