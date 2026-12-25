// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>Tests of <see cref="SignatureStage"/> and the requests of <see cref="SignatureCollection"/> (T32.06.01, FR-SEC-140, FR-SEC-164).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-140")]
[Requirement("FR-SEC-164")]
public sealed class SignatureStageTests
{
    private sealed class Recorder : ISignatureSigner
    {
        public byte[]? Seen { get; private set; }

        public int Requests { get; private set; }

        public void Sign(Stream package, IReadOnlyList<SignatureRequest> requests, ZipWriteOptions options, Stream output, OperationScope scope)
        {
            var copy = new MemoryStream();
            package.CopyTo(copy);
            Seen = copy.ToArray();
            Requests = requests.Count;
            output.Write(Seen);
        }
    }

    private static string MainPart(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry("ppt/presentation.xml")!.Open());
        return reader.ReadToEnd();
    }

    [TestMethod]
    public void TheSigner_SeesTheFinalBytesAfterTheOtherSaveStages()
    {
        using var presentation = Presentation.Create();
        var signer = new Recorder();
        presentation.Security.Signatures.Signer = signer;
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        var output = new MemoryStream();

        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } });

        Assert.AreEqual(1, signer.Requests);
        CollectionAssert.AreEqual(signer.Seen, output.ToArray());

        // The translation to Strict is a save-time stage; its namespace is in what the signer read.
        Assert.Contains("http://purl.oclc.org/ooxml/presentationml/main", MainPart(signer.Seen!));
    }

    [TestMethod]
    public void ACertificateWithoutPrivateKey_FailsAndNamesItAndWritesNothing()
    {
        using X509Certificate2 publicOnly = X509CertificateLoader.LoadCertificate(RsaCertificate.RawData);
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Signer = new Recorder();
        presentation.Security.Signatures.Add(new SignatureRequest(publicOnly));
        var output = new MemoryStream();

        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(output, DocumentFormat.Pptx));

        Assert.Contains(publicOnly.Subject, thrown.Message);
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    public void WithoutASigner_TheSaveIsRefused()
    {
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Signer = null;
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        var output = new MemoryStream();

        Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(output, DocumentFormat.Pptx));
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    [DataRow(DocumentFormat.PptxFlatXml)]
    [DataRow(DocumentFormat.Fodp)]
    [DataRow(DocumentFormat.Ppt)]
    public void AFormatThatCannotSign_RefusesAQueuedSignatureAndWritesNothing(DocumentFormat format)
    {
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        var output = new MemoryStream();

        Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(output, format));
        Assert.AreEqual(0L, output.Length);
    }

    private sealed class RecordingTimestampClient : ITimestampClient
    {
        public int Calls { get; private set; }

        public ValueTask<ReadOnlyMemory<byte>> GetTimestampTokenAsync(ReadOnlyMemory<byte> digest, HashAlgorithmName hash, CancellationToken cancellationToken)
        {
            Calls++;
            return ValueTask.FromResult(ReadOnlyMemory<byte>.Empty);
        }
    }

    [TestMethod]
    [Requirement("FR-SEC-145")]
    public void ALevelWithATimestamp_IsRefusedAndNotWrittenAsALowerLevel()
    {
        var client = new RecordingTimestampClient();
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate) { Level = XadesLevel.BaselineLT, TimestampClient = client });
        var output = new MemoryStream();

        // B-LT needs the callback for the validation data (FR-SEC-146).
        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(output, DocumentFormat.Pptx));
        Assert.Contains("ValidationData", thrown.Message);
        Assert.AreEqual(0L, output.Length);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod]
    public void ARequestThatCannotBeWritten_FailsBeforeAnyOutput()
    {
        SignatureRequest[] requests =
        [
            new(RsaCertificate) { Comments = new string('a', 256) },
            new(RsaCertificate) { Comments = "a\u0001b" },
            new(RsaCertificate) { CommitmentType = "approved" },
            new(RsaCertificate) { SignerRole = "a\u0001b" },
            new(RsaCertificate) { Algorithm = SignatureAlgorithmChoice.Ecdsa },
        ];
        foreach (SignatureRequest request in requests)
        {
            using var presentation = Presentation.Create();
            presentation.Security.Signatures.Add(request);
            var output = new MemoryStream();

            ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(output, DocumentFormat.Pptx));

            Assert.Contains(RsaCertificate.Thumbprint, thrown.Message);
            Assert.AreEqual(0L, output.Length);
        }
    }

    [TestMethod]
    public void Sha1_IsRefusedForARequest()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new SignatureRequest(RsaCertificate) { Hash = HashAlgorithmName.SHA1 });
    }

    [TestMethod]
    public void ANewPresentation_HasNoSignatures()
    {
        using var presentation = Presentation.Create();

        Assert.IsEmpty(presentation.Security.Signatures.Verify());
        Assert.AreEqual(0, presentation.Security.Signatures.Count);
    }
}
