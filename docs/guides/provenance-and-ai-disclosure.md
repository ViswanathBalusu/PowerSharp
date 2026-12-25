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
using PowerSharp.Disclosure;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Verification;
static Presentation deck = null!;
static Slide slide = null!;
static byte[] png = null!;
static byte[] signedPicture = null!;
static X509Certificate2 certificate = null!;
static X509Certificate2 root = null!;
// SignedPng is a class of the sample that puts a manifest into a PNG file.
static class SignedPng { public static byte[] Sign(byte[] picture, ProvenanceManifest manifest, X509ProvenanceSigner signer) => picture; }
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
byte[] signedPicture = SignedPng.Sign(png, manifest, new X509ProvenanceSigner(certificate));
```

- For a key in a hardware module or a cloud vault, write your own `IProvenanceSigner`. It gets the bytes to sign, and the key stays where it is.
- `CompositeWithTrainedAlgorithmicMedia` is for work of a person with parts of a model, `TrainedAlgorithmicMedia` for what a model has made alone.
- An `ITimestampClient` adds a time stamp, so that the signature stays good when the certificate has expired. It needs a service, and your program calls it.

### Where the manifest goes

`DataHashBinding` hashes the file without the place of the manifest, signs, and gives the manifest in exactly the size that was reserved. [SignedPng.cs](../../samples/PowerSharp.Samples.Provenance/SignedPng.cs) of the sample puts it into the chunk `caBX` of a PNG file. Ready methods for PNG, JPEG, PDF and PPTX do not exist yet.

## Verify

```csharp
var trust = new ProvenanceVerifierOptions { TrustAnchors = [root.RawData] };
VerificationResult result = ProvenanceVerifier.Verify(signedPicture, trust);
```

`Status` tells whether the manifest belongs to these bytes, and `Trust` whether its signer leads to one of your anchors. Look at both: anybody can sign a changed picture with a certificate of their own. Names and titles of a manifest are text from a file, and only a trusted signer vouches for them.

A file without a manifest is not suspicious. Most programs write none, and many services remove it.
