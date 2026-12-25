// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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

/// <summary>The signatures of a loaded PPT file in the list of the presentation (T32.09.05), on files that are written and signed here.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-170")]
[Requirement("FR-SEC-171")]
public sealed class BinarySignatureListTests
{
    private static VerificationOptions Trusting()
    {
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true };
        _ = policy.CustomTrustStore.Add(RsaCertificate);
        return new VerificationOptions { ChainPolicy = policy, AllowSha1 = true, VerificationTime = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero) };
    }

    private static Presentation Load(byte[] file, LoadOptions? options = null)
    {
        return Presentation.Load(new MemoryStream(file), options);
    }

    private static byte[] Edit(byte[] file, Func<CfbStorage, (string Name, byte[] Content)> change)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var source = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        (string name, byte[] content) = change(source.Root);
        using var target = CompoundFile.Create(CfbVersion.V3);
        target.Root.ClassId = source.Root.ClassId;
        foreach (CfbEntry entry in source.Root.Entries)
        {
            if (entry is CfbStreamEntry stream)
            {
                target.Root.AddStream(entry.Name).SetContent(entry.Name == name ? content : Read(stream));
            }
            else
            {
                CfbStorage storage = target.Root.AddStorage(entry.Name);
                foreach (CfbStreamEntry child in ((CfbStorage)entry).Entries.Cast<CfbStreamEntry>())
                {
                    storage.AddStream(child.Name).SetContent(Read(child));
                }
            }
        }

        using var output = new MemoryStream();
        target.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static byte[] Read(CfbStreamEntry entry)
    {
        using Stream content = entry.OpenRead();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    // Both kinds: the one over the streams of the XML signature, and the older one over the storages and streams in the order of their names ([MS-OFFCRYPTO] 2.5.1.5).
    private static byte[] Signed(string? password = null)
    {
        return Edit(BinarySignaturePolicyTests.Sign(BinarySignaturePolicyTests.Deck(password)), static root =>
        {
            var hashed = new List<byte>(root.ClassId.ToByteArray());
            foreach (CfbStreamEntry stream in root.Entries.OfType<CfbStreamEntry>().Where(static entry => entry.Name != "_signatures")
                .OrderBy(static entry => entry.Name.TrimStart('\u0005'), StringComparer.Ordinal))
            {
                hashed.AddRange(Encoding.Unicode.GetBytes(stream.Name));
                hashed.AddRange(stream.Name == "Current User" ? [] : Read(stream));
            }

            foreach (CfbStorage storage in root.Entries.OfType<CfbStorage>())
            {
                hashed.AddRange(Encoding.Unicode.GetBytes(storage.Name));
                hashed.AddRange(storage.ClassId.ToByteArray());
                foreach (CfbStreamEntry stream in storage.Entries.Cast<CfbStreamEntry>())
                {
                    hashed.AddRange(Encoding.Unicode.GetBytes(stream.Name));
                    hashed.AddRange(Read(stream));
                }
            }

            return ("_signatures", CryptoApiSignatureReaderTests.Structure([.. hashed]));
        });
    }

    private static string Describe(IEnumerable<DigitalSignature> signatures)
    {
        return string.Join("; ", signatures.Select(static signature => signature.Kind + " " + signature.Validity + " " + string.Join(", ", signature.Problems.Select(static problem => problem.Kind))));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("pw")]
    public void BothKinds_AreListedAndValid(string? password)
    {
        using SecretValue? secret = password is null ? null : SecretValue.FromChars(password);
        using Presentation presentation = Load(Signed(password), new LoadOptions { Password = secret });

        Assert.HasCount(2, presentation.Security.Signatures);
        IReadOnlyList<DigitalSignature> signatures = presentation.Security.Signatures.Verify(Trusting());

        Assert.AreEqual("BinaryXmlDsig Valid ; BinaryCryptoApi Valid WeakAlgorithm", Describe(signatures));
        Assert.IsTrue(signatures.All(static signature => signature.CoversDocument && signature.Certificate!.Thumbprint == RsaCertificate.Thumbprint));
    }

    [TestMethod]
    public void AChangedStream_MakesBothInvalid()
    {
        byte[] file = Edit(Signed(), static root =>
        {
            byte[] content = Read(root.Entries.OfType<CfbStreamEntry>().Single(static entry => entry.Name == "\u0005SummaryInformation"));
            return ("\u0005SummaryInformation", [.. content, 0]);
        });
        using (Presentation presentation = Load(file))
        {
            // The XML signature does not cover the properties, and the older one does.
            Assert.AreEqual("BinaryXmlDsig Valid ; BinaryCryptoApi Invalid SignatureValueInvalid, WeakAlgorithm", Describe(presentation.Security.Signatures.Verify(Trusting())));
        }

        file = Edit(Signed(), static root =>
        {
            // Bytes behind the last record: the deck is read as before.
            byte[] content = Read(root.Entries.OfType<CfbStreamEntry>().Single(static entry => entry.Name == "PowerPoint Document"));
            return ("PowerPoint Document", [.. content, 0]);
        });
        using Presentation changed = Load(file);
        Assert.HasCount(1, changed.Slides);
        Assert.IsTrue(changed.Security.Signatures.Verify(Trusting()).All(static signature => signature.Validity == SignatureValidity.Invalid));
    }

    [TestMethod]
    public void AnEdit_ChangesNothingInTheList()
    {
        using Presentation presentation = Load(Signed());
        presentation.Slides[0].Name = "Changed";

        Assert.AreEqual("BinaryXmlDsig Valid ; BinaryCryptoApi Valid WeakAlgorithm", Describe(presentation.Security.Signatures.Verify(Trusting())), "The list is about the file that was loaded.");
    }

    [TestMethod]
    [Requirement("FR-SEC-172")]
    public void RemovingOne_LeavesTheOtherInTheList_AndTheNextSaveWritesNone()
    {
        byte[] file = Signed();
        using Presentation presentation = Load(file);
        SignatureCollection signatures = presentation.Security.Signatures;
        DigitalSignature xml = signatures[0];

        signatures.Remove(xml);

        Assert.AreEqual(SignatureKind.BinaryCryptoApi, signatures.Single().Kind);
        _ = Assert.ThrowsExactly<ArgumentException>(() => signatures.Remove(xml));
        Assert.AreEqual(1, SaveAndCount(presentation, out byte[] saved), "The other one is lost, and the save says so.");
        signatures.Remove(signatures[0]);
        Assert.AreEqual(0, SaveAndCount(presentation, out _), "The caller removed both.");
        using Presentation again = Load(saved);
        Assert.IsEmpty(again.Security.Signatures);
    }

    [TestMethod]
    public void AFileWithoutSignatures_HasNone()
    {
        using Presentation presentation = Load(BinarySignaturePolicyTests.Deck());

        Assert.IsEmpty(presentation.Security.Signatures);
        Assert.IsNull(presentation.Security.Signatures.FileSignatures);
    }

    private static int SaveAndCount(Presentation presentation, out byte[] saved)
    {
        var sink = new CollectingDiagnosticsSink();
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Ppt, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        saved = stream.ToArray();
        return sink.Diagnostics.Count(static diagnostic => diagnostic.Code.Value == "PS3203");
    }
}
