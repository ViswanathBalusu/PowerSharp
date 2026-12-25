# Provenance and AI disclosure

Two questions about a deck or a picture: has a model made it, and has somebody changed it since? A record in the file and a text on the slide answer the first one. A signed manifest answers both, for everybody who trusts the signer.

The code of this guide is the program [samples/PowerSharp.Samples.Provenance](../../samples/PowerSharp.Samples.Provenance/Program.cs). It needs no network and makes a certificate of its own for the run.

```bash
dotnet run --project samples/PowerSharp.Samples.Provenance -c Release
```

<!-- snippet-context
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Conversion;
using PowerSharp.Disclosure;
using PowerSharp.Provenance.Agent;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Pptx;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Verification;
static Presentation deck = null!;
static Slide slide = null!;
static byte[] png = null!;
static byte[] signedPicture = null!;
static X509Certificate2 certificate = null!;
static X509Certificate2 root = null!;
static ProvenanceManifest manifest = null!;
static IProvenanceSigner signer = null!;
static byte[] page = null!;
-->

## What the law asks for

Article 50 of the EU AI Act (Regulation (EU) 2024/1689) has duties of transparency. In short, providers of systems that generate text, pictures, sound or video mark the output in a form that a machine can read, and those who publish a deep fake, or a text that informs the public on matters of public interest, say that it was made or changed by AI. There are exceptions, for example for a text that a person has reviewed and is responsible for.

PowerSharp gives you the marks. Whether you need them, which ones, and from which date is a question for your lawyer and not for a library.

## Record what a model has made

`AiContentMarking.Mark` writes into the deck which elements were generated or edited, by which model and when. Pictures also get the IPTC property "digital source type" in their metadata, so that the mark goes with them when somebody saves the picture.

```csharp
var changes = new AiChangeSet("notes", "example-model", DateTimeOffset.UtcNow, [new AiChange(ElementRef.Of(slide), AiChangeKind.Generated)]);
_ = AiContentMarking.Mark(deck, changes);
```

`AiContentMarking.FindSlides` gives the marked slides, and `GetChangeSets` all records. Features of `PowerSharp.Ai` call the hook in `AiFeatureOptions.Disclosure`; `ProvenanceDisclosureHook` marks the deck there.

## Say it on the slide

`DisclosureStamper` puts a small text on every slide that has a mark, and `Remove` takes it away again:

```csharp
_ = DisclosureStamper.Stamp(deck, new DisclosureOptions { Text = "Written with the help of AI" });
```

Choose a rule for your organization and keep to it. Three that work:

| Rule | Record in the file | Text on the slide |
|---|---|---|
| Internal decks | Always | No |
| Decks for customers | Always | When a whole slide or a picture was generated |
| Decks for the public | Always | Always, unless a person has reviewed the text |

The record is not signed. Whoever has the deck can delete it, and `sanitizeDocument` with the category `aiGenerationRecords` does so too.

## Sign an export

A C2PA manifest says who made a file and how, with a signature over its bytes. You bring the certificate. PowerSharp makes no keys, stores none and writes none into a log.

```csharp
var manifest = new ProvenanceManifest(
    SHA256.HashData(png),
    [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia)])],
    "plan.png");
byte[] signedPicture = PngEmbedder.Embed(png, manifest, new X509ProvenanceSigner(certificate));
```

- For a key in a hardware module or a cloud vault, write your own `IProvenanceSigner`. It gets the bytes to sign, and the key stays where it is.
- `CompositeWithTrainedAlgorithmicMedia` is for work of a person with parts of a model, `TrainedAlgorithmicMedia` for what a model has made alone.
- An `ITimestampClient` adds a time stamp, so that the signature stays good when the certificate has expired. It needs a service, and your program calls it.

### Where the manifest goes

| File | How | Where the manifest is |
|---|---|---|
| PNG | `PngEmbedder` | A chunk `caBX` before the image data |
| JPEG | `JpegEmbedder` | APP11 segments behind those of JFIF and EXIF |
| PDF | `PdfProvenance.Export` in `PowerSharp.Conversion` | An associated file of the document |
| PPTX and its variants | `ProvenancePart` | The part `/powersharp/provenance/manifest.c2pa` |
| Anything else | `SidecarWriter` | A file next to it with the extension `.c2pa` |

```csharp
var pageManifest = new ProvenanceManifest(SHA256.HashData(page), manifest.Assertions, "page.svg");
byte[] sidecar = SidecarWriter.Write(page, pageManifest, signer);
```

- `SidecarWriter.GetFileName` gives the name of the sidecar, here `page.c2pa`.
- `PdfProvenance.Export(deck, output, null, manifest, signer)` exports a deck and signs the PDF in one step, and `ProvenancePart.Embed(package, output, manifest, signer)` signs a file of the PPTX family that exists.
- The pixels, the pages and the other parts of a package stay as they are. The hash covers every byte of the file but those of the manifest.
- A file that has a manifest keeps it: the old one becomes an ingredient of the new one. When it is damaged, the call ends with a `FormatException` and nothing is lost.
- A PDF with a password or with a signature of its own takes no manifest, and neither does PDF/A-1, PDF/A-2 or PDF/A-4 without f. Write a sidecar for these.
- Programs of others do not look for the part in a PPTX file, because it is one of PowerSharp. Give them the sidecar. PowerPoint keeps the part and shows nothing of it; when it saves the deck, the bytes are others and the manifest is not valid any more.

### Let an agent sign

Register the signer under a handle. The operation `addProvenance` names the handle, and nobody but your program sees the certificate:

```csharp
var credentials = new ProvenanceCredentials([new("press-office", signer)]);
OperationRegistry operations = new OperationRegistryBuilder().AddCore().Add(new ProvenanceOperationModule(credentials)).Build();
_ = new OperationEngine(operations).ApplyJson(deck, """
    {"ops":[{"op":"addProvenance","credential":"press-office","title":"Plan","assertions":[{"kind":"created","digitalSourceType":"compositeWithTrainedAlgorithmicMedia"}]}]}
    """);
```

From then on each save in a format of the PPTX family is signed, and so are the files that `PowerSharp.Conversion` exports, with a sidecar for the formats that have no place for a manifest. An export of such a format into a single stream fails, because there is no place for the sidecar. The deck holds the signer in memory only: load the file again and it signs nothing until the operation is applied again.

With `Operations` of `PresentationSessionOptions` set to this registry, the tools of `PowerSharp.Ai` and the MCP server have `add_provenance`. Without a signer under the handle the operation fails with `PSA4009`.

## Verify

```csharp
var trust = new ProvenanceVerifierOptions { TrustAnchors = [root.RawData] };
VerificationResult result = ProvenanceVerifier.Verify(signedPicture, trust);
```

`ProvenanceVerifier` finds the manifest in PNG, JPEG, PDF and PPTX files; `VerifySidecar` takes the file and its sidecar.

`Status` tells whether the manifest belongs to these bytes, and `Trust` whether its signer leads to one of your anchors. Look at both: anybody can sign a changed picture with a certificate of their own. Names and titles of a manifest are text from a file, and only a trusted signer vouches for them.

A file without a manifest is not suspicious. Most programs write none, and many services remove it.
