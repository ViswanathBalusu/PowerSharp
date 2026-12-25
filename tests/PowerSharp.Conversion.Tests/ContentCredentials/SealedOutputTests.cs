// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Conversion.Tests.Export;
using PowerSharp.Export.Pdf;
using PowerSharp.Provenance.Agent;
using PowerSharp.Provenance.Verification;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.ContentCredentials;

/// <summary>Tests of the exports of a deck that <c>addProvenance</c> signs (T40.23.05, FR-ENH-160, FR-ENH-161).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-160")]
[Requirement("FR-ENH-161")]
public sealed class SealedOutputTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(ExportFormat.Pptx, "deck.pptx", ManifestLocation.Pptx)]
    [DataRow(ExportFormat.Pdf, "deck.pdf", ManifestLocation.Pdf)]
    [DataRow(ExportFormat.Png, "deck.png", ManifestLocation.Png)]
    [DataRow(ExportFormat.Jpeg, "deck.jpg", ManifestLocation.Jpeg)]
    public void FormatsWithAPlace_HaveTheManifestInside(ExportFormat format, string name, ManifestLocation location)
    {
        using var folder = new TestTempDirectory();
        using Presentation deck = Signed();

        ConversionResult result = Converter.Convert(deck, Path.Combine(folder.Path, name), new ConvertOptions { Format = format });

        VerificationResult check = ProvenanceVerifier.Verify(File.ReadAllBytes(result.Outputs.Single()), TestSigner.Trusting);
        Assert.AreEqual(ManifestStatus.Valid, check.Status, check.Reason);
        Assert.AreEqual(location, check.Location);
        Assert.AreEqual(SignerTrust.Trusted, check.Trust);
        Assert.HasCount(1, Directory.GetFiles(folder.Path));
    }

    [TestMethod]
    [DataRow(ExportFormat.Odp, "deck.odp")]
    [DataRow(ExportFormat.Svg, "deck.svg")]
    [DataRow(ExportFormat.Text, "deck.txt")]
    [DataRow(ExportFormat.PptxFlatXml, "deck.xml")]
    public void OtherFormats_GetASidecar(ExportFormat format, string name)
    {
        using var folder = new TestTempDirectory();
        using Presentation deck = Signed();

        ConversionResult result = Converter.Convert(deck, Path.Combine(folder.Path, name), new ConvertOptions { Format = format });

        Assert.HasCount(2, result.Outputs);
        string sidecar = result.Outputs.Single(static path => path.EndsWith(".c2pa", StringComparison.Ordinal));
        string file = result.Outputs.Single(path => path != sidecar);
        Assert.AreEqual(Path.GetFileNameWithoutExtension(file), Path.GetFileNameWithoutExtension(sidecar));
        VerificationResult check = ProvenanceVerifier.VerifySidecar(File.ReadAllBytes(file), File.ReadAllBytes(sidecar), TestSigner.Trusting);
        Assert.AreEqual(ManifestStatus.Valid, check.Status, check.Reason);
        Assert.AreEqual(SignerTrust.Trusted, check.Trust);
    }

    [TestMethod]
    public void APdfThatCannotHoldAManifest_GetsASidecar()
    {
        using var folder = new TestTempDirectory();
        using Presentation deck = Signed();

        ConversionResult result = Converter.Convert(
            deck, Path.Combine(folder.Path, "deck.pdf"), new ConvertOptions { Pdf = new PdfExportOptions { Compliance = PdfCompliance.PdfA2b } });

        byte[] pdf = File.ReadAllBytes(Path.Combine(folder.Path, "deck.pdf"));
        Assert.HasCount(2, result.Outputs);
        Assert.AreEqual(ManifestStatus.None, ProvenanceVerifier.Verify(pdf).Status);
        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.VerifySidecar(pdf, File.ReadAllBytes(Path.Combine(folder.Path, "deck.c2pa"))).Status);
    }

    [TestMethod]
    public void AStreamWithoutPlaceForTheSidecar_IsRefused()
    {
        using Presentation deck = Signed();
        using var output = new MemoryStream();

        _ = Assert.Throws<InvalidOperationException>(() => Converter.Convert(deck, output, ExportFormat.Odp));

        using var pdf = new MemoryStream();
        _ = Converter.Convert(deck, pdf, ExportFormat.Pdf);
        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(pdf.ToArray()).Status);
    }

    [TestMethod]
    public async Task TheRequestOfAnAgent_IsSignedToo()
    {
        using Presentation deck = Signed();
        var host = new ExportHost();

        _ = await RunAsync(deck, """{"format":"frames","output":{"target":"a.zip"}}""", host);
        using (var zip = new ZipArchive(new MemoryStream(host.Files["a.zip"])))
        {
            ZipArchiveEntry[] pictures = [.. zip.Entries.Where(static entry => entry.FullName.EndsWith(".png", StringComparison.Ordinal))];
            Assert.IsNotEmpty(pictures);
            foreach (ZipArchiveEntry picture in pictures)
            {
                Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(Read(picture)).Status, picture.FullName);
            }
        }

        JsonElement refused = await RunAsync(deck, """{"format":"html","output":{"target":"a.html"}}""", host);
        Assert.AreEqual("PSA2704", refused.GetProperty("error").GetProperty("code").GetString(), "The sidecar has no place: " + refused);
        _ = await RunAsync(deck, """{"format":"html","output":{"target":"b.zip"}}""", host);
        using var both = new ZipArchive(new MemoryStream(host.Files["b.zip"]));
        ZipArchiveEntry page = both.Entries.Single(static entry => entry.FullName.EndsWith(".html", StringComparison.Ordinal));
        ZipArchiveEntry sidecar = both.Entries.Single(static entry => entry.FullName.EndsWith(".c2pa", StringComparison.Ordinal));
        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.VerifySidecar(Read(page), Read(sidecar)).Status);
    }

    [TestMethod]
    public void AnUnsignedDeck_IsExportedAsBefore()
    {
        using var folder = new TestTempDirectory();
        using Presentation deck = FormatDispatchTests.Deck(1);

        _ = Converter.Convert(deck, Path.Combine(folder.Path, "deck.odp"));

        Assert.HasCount(1, Directory.GetFiles(folder.Path));
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return content.ToArray();
    }

    private static Presentation Signed()
    {
        Presentation deck = FormatDispatchTests.Deck(1);
        var credentials = new ProvenanceCredentials([new("test", TestSigner.Signer)]);
        OperationRegistry registry = new OperationRegistryBuilder().AddCore().Add(new ProvenanceOperationModule(credentials)).Build();
        ApplyResult result = new OperationEngine(registry).ApplyJson(
            deck, Encoding.UTF8.GetBytes("""{"ops":[{"op":"addProvenance","credential":"test","title":"Deck","assertions":[{"kind":"created","digitalSourceType":"digitalCreation"}]}]}"""));
        Assert.AreEqual(ApplyStatus.Applied, result.Status, result.ToJson(OperationRegistry.Core));
        return deck;
    }

    private Task<JsonElement> RunAsync(Presentation presentation, string request, ExportHost host)
    {
        return ExportHost.RunAsync(presentation, request, host.Services, TestContext.CancellationToken);
    }
}
