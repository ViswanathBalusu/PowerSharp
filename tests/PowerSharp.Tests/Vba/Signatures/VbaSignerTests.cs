// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Formats.Asn1;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Security.Signatures;
using PowerSharp.Tests.Vba.Writer;
using PowerSharp.Vba;
using PowerSharp.Vba.Compression;
using PowerSharp.Vba.Signatures;

namespace PowerSharp.Tests.Vba.Signatures;

/// <summary>
/// Tests of <see cref="VbaSigner"/> and of <see cref="VbaWriteOptions.Signature"/> (T33.11.01, FR-VBA-126): the signatures of a save are valid for <see cref="VbaSignatureVerifier"/>,
/// whose own tests hash bytes that were written by hand, and a changed project is not. PowerPoint was not asked.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-126")]
public sealed class VbaSignerTests
{
    private const string Dropped = "PS3308";
    private const string AgilePart = "ppt/vbaProjectSignatureAgile.bin";
    private const string V3Part = "ppt/vbaProjectSignatureV3.bin";

    private static X509Certificate2 Signer => TestSignatureBuilder.RsaCertificate;

    private static OperationScope Scope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
    }

    private static byte[] Stored(bool isSigned)
    {
        byte[] project = VbaProjectWriterTests.StoredProject.Build();
        return isSigned ? project : Edit(project, static root => _ = root.Remove("\u0005DigitalSignature"));
    }

    private static byte[] Edit(byte[] file, Action<CfbStorage> change)
    {
        using OperationScope scope = Scope();
        using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        change(compound.Root);
        using var output = new MemoryStream();
        compound.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static Presentation WithProject(byte[] project)
    {
        var presentation = Presentation.Create();
        presentation.VbaProject = VbaProject.FromBinary(project);
        return presentation;
    }

    private static (byte[] Bytes, string[] Codes) Save(Presentation presentation, VbaSignatureRequest? request, DocumentFormat format = DocumentFormat.Pptm)
    {
        var sink = new CollectingDiagnosticsSink();
        using var stream = new MemoryStream();
        presentation.Save(stream, format, new SaveOptions { Vba = new VbaWriteOptions { Signature = request }, Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return (stream.ToArray(), [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)]);
    }

    private static IReadOnlyList<DigitalSignature> Verify(byte[] deck, params X509Certificate2[] trusted)
    {
        using var presentation = Presentation.Load(new MemoryStream(deck));
        return presentation.Security.Signatures.Verify(SigningTestPackage.Trusting(trusted));
    }

    private static void AssertValid(IReadOnlyList<DigitalSignature> signatures, X509Certificate2 certificate, string hash = "SHA256")
    {
        Assert.HasCount(2, signatures);
        foreach (DigitalSignature signature in signatures)
        {
            Assert.AreEqual(SignatureKind.VbaProject, signature.Kind);
            Assert.AreEqual(SignatureValidity.Valid, signature.Validity, string.Join(", ", signature.Problems));
            Assert.IsEmpty(signature.Problems);
            Assert.AreEqual(certificate.Thumbprint, signature.Certificate!.Thumbprint);
            Assert.AreEqual(hash, signature.DigestAlgorithm);
            Assert.Contains("VBA/Module1", signature.CoveredParts);
        }

        Assert.AreEqual(1, signatures.Count(static signature => signature.CoveredParts.Contains("PROJECT")), "Only the V3 scheme covers the properties.");
    }

    private static string[] SignatureEntries(byte[] deck)
    {
        using var zip = new ZipArchive(new MemoryStream(deck), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(static entry => entry.FullName).Where(static name => name.Contains("Signature", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
    }

    private static byte[] Entry(byte[] deck, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(deck), ZipArchiveMode.Read);
        using Stream content = zip.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptm, "SHA256", false)]
    [DataRow(DocumentFormat.Pptm, "SHA384", false)]
    [DataRow(DocumentFormat.Pptm, "SHA512", true)]
    [DataRow(DocumentFormat.Ppt, "SHA256", false)]
    [DataRow(DocumentFormat.Ppt, "SHA512", false)]
    [DataRow(DocumentFormat.Ppt, "SHA256", true)]
    public void ASignedSave_HasTwoValidSignatures(DocumentFormat format, string hash, bool isEcdsa)
    {
        X509Certificate2 certificate = isEcdsa ? TestSignatureBuilder.EcCertificate(ECCurve.NamedCurves.nistP256) : Signer;
        using Presentation presentation = WithProject(Stored(isSigned: false));

        (byte[] bytes, string[] codes) = Save(presentation, new VbaSignatureRequest(certificate) { Hash = new HashAlgorithmName(hash) }, format);

        CollectionAssert.DoesNotContain(codes, Dropped);
        AssertValid(Verify(bytes, certificate), certificate, hash);
    }

    [TestMethod]
    public void ThePackage_HasOnePartForEachScheme_AndNoLegacyOne()
    {
        using Presentation presentation = WithProject(Stored(isSigned: true));
        byte[] bytes = Save(presentation, new VbaSignatureRequest(Signer)).Bytes;

        CollectionAssert.AreEqual((string[])[AgilePart, V3Part], SignatureEntries(bytes));
        string types = Encoding.UTF8.GetString(Entry(bytes, "[Content_Types].xml"));
        Assert.Contains("application/vnd.ms-office.vbaProjectSignatureAgile", types);
        Assert.Contains("application/vnd.ms-office.vbaProjectSignatureV3", types);
        string relationships = Encoding.UTF8.GetString(Entry(bytes, "ppt/_rels/vbaProject.bin.rels"));
        Assert.Contains("Target=\"vbaProjectSignatureAgile.bin\"", relationships);
        Assert.Contains("Target=\"vbaProjectSignatureV3.bin\"", relationships);
        using OperationScope scope = Scope();
        using var project = CompoundFile.Open(new MemoryStream(Entry(bytes, "ppt/vbaProject.bin")), scope);
        Assert.IsFalse(project.Root.Entries.Any(static entry => entry.Name.Contains("Signature", StringComparison.Ordinal)));
        AssertValid(Verify(bytes, Signer), Signer);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptm)]
    [DataRow(DocumentFormat.Ppt)]
    public void ASecondSigner_ReplacesTheFirst_WithAndWithoutAnEdit(DocumentFormat format)
    {
        using Presentation first = WithProject(Stored(isSigned: false));
        byte[] signed = Save(first, new VbaSignatureRequest(Signer), format).Bytes;
        X509Certificate2 other = TestSignatureBuilder.OtherRsaCertificate;

        using var unchanged = Presentation.Load(new MemoryStream(signed));
        byte[] again = Save(unchanged, new VbaSignatureRequest(other), format).Bytes;
        AssertValid(Verify(again, other), other);
        if (format == DocumentFormat.Pptm)
        {
            CollectionAssert.AreEqual((string[])[AgilePart, V3Part], SignatureEntries(again));
        }

        using var edited = Presentation.Load(new MemoryStream(signed));
        edited.VbaProject!.Modules.Find("Module1")!.SourceCode = "Sub Other()\r\nEnd Sub";
        AssertValid(Verify(Save(edited, new VbaSignatureRequest(other), format).Bytes, other), other);
    }

    [TestMethod]
    public void WithoutARequest_ASignedProject_StaysAsItIs()
    {
        using Presentation first = WithProject(Stored(isSigned: false));
        byte[] signed = Save(first, new VbaSignatureRequest(Signer)).Bytes;
        using var loaded = Presentation.Load(new MemoryStream(signed));

        byte[] again = Save(loaded, null).Bytes;

        AssertValid(Verify(again, Signer), Signer);
        CollectionAssert.AreEqual(Entry(signed, V3Part), Entry(again, V3Part));
    }

    [TestMethod]
    public void AChangedModule_MakesBothInvalid_AndAChangedPropertyTheOneOfV3()
    {
        using OperationScope scope = Scope();
        byte[] signed = VbaSigner.Sign(Stored(isSigned: false), new VbaSignatureRequest(Signer), scope).WithStreams(scope);
        AssertValid(VerifyProject(signed), Signer);

        IReadOnlyList<DigitalSignature> module = VerifyProject(Edit(signed, static root => root.GetStorage("VBA")!.GetStream("Module1")!.SetContent(
            (byte[])[0xAA, 0xBB, 0xCC, .. VbaCompressor.Compress(Encoding.ASCII.GetBytes("Attribute VB_Name = \"Module1\"\r\nSub Mainy()\r\nEnd Sub\r\n"))])));
        Assert.HasCount(2, module);
        Assert.IsTrue(module.All(static signature => signature.Validity == SignatureValidity.Invalid));

        IReadOnlyList<DigitalSignature> property = VerifyProject(Edit(signed, static root =>
        {
            CfbStreamEntry stream = root.GetStream("PROJECT")!;
            using var reader = new StreamReader(stream.OpenRead(), Encoding.Latin1);
            stream.SetContent(Encoding.Latin1.GetBytes(reader.ReadToEnd().Replace("Custom=kept", "Custom=lost", StringComparison.Ordinal)));
        }));
        Assert.AreEqual(1, property.Count(static signature => signature.Validity == SignatureValidity.Invalid));
        Assert.AreEqual(1, property.Count(static signature => signature.Validity == SignatureValidity.Valid));
    }

    // The same bytes in a deck, whose loaded project is verified.
    private static IReadOnlyList<DigitalSignature> VerifyProject(byte[] project)
    {
        using Presentation presentation = WithProject(project);
        return Verify(Save(presentation, null).Bytes, Signer);
    }

    [TestMethod]
    public void AChangedByte_OfTheSignature_IsNeverValid()
    {
        using OperationScope scope = Scope();
        VbaSignedProject signed = VbaSigner.Sign(Stored(isSigned: false), new VbaSignatureRequest(Signer), scope);
        byte[] agile = signed.Signatures.Single(static signature => signature.Scheme == VbaSignatureScheme.Agile).Data;
        int size = BinaryPrimitives.ReadInt32LittleEndian(agile.AsSpan(8));

        // The signature value is the last field of the CMS structure, and the hash of the project is in the content near its start.
        foreach (int offset in (int[])[44 + size - 1, 44 + size - 200, 44 + 120])
        {
            byte[] changed = [.. agile];
            changed[offset] ^= 1;
            byte[] project = Edit(signed.Project, root => root.AddStream("\u0005DigitalSignatureEx").SetContent(changed));
            Assert.AreNotEqual(SignatureValidity.Valid, VerifyProject(project).Single().Validity, "offset " + offset);
        }
    }

    [TestMethod]
    [DataRow("SHA256", "2.16.840.1.101.3.4.2.1", 32)]
    [DataRow("SHA512", "2.16.840.1.101.3.4.2.3", 64)]
    public void TheStructures_AreThoseOfTheFormat(string hash, string oid, int hashSize)
    {
        using OperationScope scope = Scope();
        VbaSignedProject signed = VbaSigner.Sign(Stored(isSigned: false), new VbaSignatureRequest(Signer) { Hash = new HashAlgorithmName(hash) }, scope);
        CollectionAssert.AreEqual((VbaSignatureScheme[])[VbaSignatureScheme.Agile, VbaSignatureScheme.V3], signed.Signatures.Select(static signature => signature.Scheme).ToArray());
        byte[] blob = signed.Signatures[0].Data;
        int Field(int offset)
        {
            return BinaryPrimitives.ReadInt32LittleEndian(blob.AsSpan(offset));
        }

        // DigSigBlob: its size without the first two numbers, then where the information starts.
        Assert.AreEqual(blob.Length - 8, Field(0));
        Assert.AreEqual(8, Field(4));
        Assert.AreEqual(0, blob.Length % 4);
        Assert.AreEqual(0x2C, Field(12));
        Assert.AreEqual(0x2C + Field(8), Field(20), "The store follows the signature.");
        Assert.AreEqual(Field(20) + Field(16), Field(28), "The empty project name follows the store.");
        Assert.AreEqual(Field(28) + 2, Field(40), "The empty address of the time-stamp follows the name.");
        int store = Field(20);
        Assert.AreEqual(0, Field(store));
        Assert.AreEqual(0x54524543, Field(store + 4));
        Assert.AreEqual(0x20, Field(store + 8));
        Assert.AreEqual(1, Field(store + 12));
        Assert.IsTrue(blob.AsSpan(store + 20, Field(store + 16)).SequenceEqual(Signer.RawData));
        Assert.IsFalse(blob.AsSpan(store + 20 + Field(store + 16), 12).ContainsAnyExcept((byte)0));

        // ContentInfo, SignedData, the content: SpcIndirectDataContentV2 with its two serialized structures.
        AsnReader data = new AsnReader(blob.AsMemory(0x2C, Field(8)), AsnEncodingRules.DER).ReadSequence();
        Assert.AreEqual("1.2.840.113549.1.7.2", data.ReadObjectIdentifier());
        AsnReader signedData = data.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
        Assert.AreEqual(1, signedData.ReadInteger());
        Assert.AreEqual(oid, signedData.ReadSetOf().ReadSequence().ReadObjectIdentifier());
        AsnReader content = signedData.ReadSequence();
        Assert.AreEqual("1.3.6.1.4.1.311.2.1.4", content.ReadObjectIdentifier());
        AsnReader indirect = content.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
        AsnReader type = indirect.ReadSequence();
        Assert.AreEqual("1.3.6.1.4.1.311.2.1.31", type.ReadObjectIdentifier());
        byte[] descriptor = type.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadOctetString();
        CollectionAssert.AreEqual((byte[])[0x30, 9, 2, 1, 11, 2, 1, 1, 2, 1, 1], descriptor);
        AsnReader digest = indirect.ReadSequence();
        Assert.AreEqual(oid, digest.ReadSequence().ReadObjectIdentifier());
        byte[] source = digest.ReadOctetString();
        AsnReader fields = new AsnReader(source, AsnEncodingRules.DER).ReadSequence();
        int[] numbers = [.. Enumerable.Range(0, 6).Select(_ => (int)fields.ReadInteger())];
        CollectionAssert.AreEqual((int[])[11, 0, hashSize + 2, 20, 0, 33], numbers);
        Assert.AreEqual(6, source[numbers[3]], "The offset is that of the algorithm.");
        Assert.AreEqual(4, source[numbers[5]], "The offset is that of the hash.");
        Assert.AreEqual(source.Length, numbers[5] + numbers[2]);
        Assert.AreEqual(oid, fields.ReadObjectIdentifier());
        Assert.IsEmpty(fields.ReadOctetString());
        Assert.HasCount(hashSize, fields.ReadOctetString());
    }

    [TestMethod]
    public void TheSameProject_GetsTheSameSignature()
    {
        using OperationScope scope = Scope();
        var request = new VbaSignatureRequest(Signer);
        CollectionAssert.AreEqual(VbaSigner.Sign(Stored(isSigned: true), request, scope).WithStreams(scope), VbaSigner.Sign(Stored(isSigned: true), request, scope).WithStreams(scope));
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptm)]
    [DataRow(DocumentFormat.Ppt)]
    public void ACertificateThatCannotSign_IsRefusedBeforeAnythingIsWritten(DocumentFormat format)
    {
        using X509Certificate2 bare = X509CertificateLoader.LoadCertificate(Signer.RawData);
        using Presentation presentation = WithProject(Stored(isSigned: false));
        foreach ((X509Certificate2 certificate, string reason) in new[] { (bare, "private key"), (VbaTestSigner.ServerOnly, "sign code") })
        {
            using var stream = new MemoryStream();
            var options = new SaveOptions { Vba = new VbaWriteOptions { Signature = new VbaSignatureRequest(certificate) } };
            ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(stream, format, options));
            Assert.Contains(reason, error.Message);
            Assert.AreEqual(0, stream.Length);
        }

        _ = Assert.ThrowsExactly<ArgumentException>(static () => new VbaSignatureRequest(Signer) { Hash = HashAlgorithmName.SHA1 });
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new VbaSignatureRequest(null!));
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptm)]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pptx)]
    public void NothingToSign_IgnoresTheRequest(DocumentFormat format)
    {
        using var presentation = Presentation.Create();
        if (format == DocumentFormat.Pptx)
        {
            presentation.VbaProject = VbaProject.FromBinary(Stored(isSigned: false));
        }

        Assert.IsEmpty(Verify(Save(presentation, new VbaSignatureRequest(Signer), format).Bytes, Signer));
    }

    [TestMethod]
    public void ADeckThatWasRead_CanBeSignedInBothWays()
    {
        using Presentation created = WithProject(Stored(isSigned: false));
        using var loaded = Presentation.Load(new MemoryStream(Save(created, null).Bytes));
        loaded.Security.Signatures.Add(new SignatureRequest(Signer));

        IReadOnlyList<DigitalSignature> signatures = Verify(Save(loaded, new VbaSignatureRequest(Signer)).Bytes, Signer);

        Assert.HasCount(3, signatures);
        Assert.IsTrue(signatures.All(static signature => signature.Validity == SignatureValidity.Valid), string.Join("; ", signatures.SelectMany(static signature => signature.Problems)));
    }
}
