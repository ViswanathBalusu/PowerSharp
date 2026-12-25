// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Marks what a model has made, scans the deck, and signs a picture of a slide and the deck (docs/guides/provenance-and-ai-disclosure.md and docs/guides/security-scanning.md).

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Disclosure;
using PowerSharp.Provenance.Agent;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Verification;
using PowerSharp.Rendering.Vision;
using PowerSharp.Reporting;
using PowerSharp.Reporting.Sarif;
using PowerSharp.Samples.Provenance;
using PowerSharp.SecurityScanning;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-sample-").FullName;
using var deck = Presentation.Create();
_ = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, """
    {"ops":[
      {"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"Plan"},"as":"new"},
      {"op":"addShape","parent":"$new","kind":"autoShape","preset":"rect","bounds":{"x":"1in","y":"2in","width":"3in","height":"1in"},"text":"Read more","as":"box"},
      {"op":"setHyperlink","target":"$box","event":"click","link":{"url":"http://example.com/plan"}}
    ]}
    """);
Slide slide = deck.Slides[0];

// 1. Record what a model has made. The record is in the file, and the text is on the slide.
var changes = new AiChangeSet("notes", "example-model", DateTimeOffset.UtcNow, [new AiChange(ElementRef.Of(slide), AiChangeKind.Generated)]);
_ = AiContentMarking.Mark(deck, changes);
_ = DisclosureStamper.Stamp(deck, new DisclosureOptions { Text = "Written with the help of AI" });
Console.WriteLine("marked slides: " + AiContentMarking.FindSlides(deck).Count);

// 2. Scan the deck. Nothing in it is run or opened.
SecurityScanReport report = deck.ScanSecurity();
foreach (SecurityFinding finding in report.Findings)
{
    Console.WriteLine($"finding: {finding.RuleId}, {finding.Severity}");
}

using (FileStream sarif = File.Create(Path.Combine(folder, "plan.sarif")))
{
    report.ToFindings().WriteSarif(sarif, new SarifOptions { Presentation = deck, SourcePath = "decks/plan.pptx" });
}

// 3. Sign a picture of the slide with the certificate of the caller.
byte[] png = slide.RenderForVision(new VisionRenderOptions { Marks = false, MaxLongEdge = 640 }).Data.ToArray();
(X509Certificate2 root, X509Certificate2 certificate) = TestCertificate.Create();
using (root)
using (certificate)
{
    var manifest = new ProvenanceManifest(
        SHA256.HashData(png),
        [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia)])],
        "plan.png");
    byte[] signedPicture = PngEmbedder.Embed(png, manifest, new X509ProvenanceSigner(certificate));
    File.WriteAllBytes(Path.Combine(folder, "plan.png"), signedPicture);

    // 4. Verify it, as somebody who trusts the root would.
    var trust = new ProvenanceVerifierOptions { TrustAnchors = [root.RawData] };
    VerificationResult result = ProvenanceVerifier.Verify(signedPicture, trust);
    Console.WriteLine($"signed picture: {result.Status}, signer {result.Trust}, made with AI {result.IsAiGenerated}");

    // One changed byte is enough.
    signedPicture[^20] ^= 1;
    Console.WriteLine("changed picture: " + ProvenanceVerifier.Verify(signedPicture, trust).Status);

    // 5. A file without a place for a manifest gets it beside it.
    IProvenanceSigner signer = new X509ProvenanceSigner(certificate);
    byte[] page = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"3\"/>"u8.ToArray();
    var pageManifest = new ProvenanceManifest(SHA256.HashData(page), manifest.Assertions, "page.svg");
    byte[] sidecar = SidecarWriter.Write(page, pageManifest, signer);
    File.WriteAllBytes(Path.Combine(folder, "page.svg"), page);
    File.WriteAllBytes(Path.Combine(folder, SidecarWriter.GetFileName("page.svg")), sidecar);

    // 6. Sign the deck itself. From here on every save writes a signed manifest into the file. An agent does the same with this operation and never sees the certificate.
    var credentials = new ProvenanceCredentials([new("press-office", signer)]);
    OperationRegistry operations = new OperationRegistryBuilder().AddCore().Add(new ProvenanceOperationModule(credentials)).Build();
    _ = new OperationEngine(operations).ApplyJson(deck, """
        {"ops":[{"op":"addProvenance","credential":"press-office","title":"Plan","assertions":[{"kind":"created","digitalSourceType":"compositeWithTrainedAlgorithmicMedia"}]}]}
        """);
    string path = Path.Combine(folder, "plan.pptx");
    deck.Save(path);
    using FileStream saved = File.OpenRead(path);
    VerificationResult signedDeck = ProvenanceVerifier.VerifyStream(saved, trust);
    Console.WriteLine($"signed deck: {signedDeck.Status}, signer {signedDeck.Trust}");
}

if (args.Length == 0)
{
    Directory.Delete(folder, recursive: true);
}
