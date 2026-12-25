# PowerSharp.Provenance

C2PA manifests, which say who made a file and how: create, sign and verify them. You supply the signing key through `IProvenanceSigner`. PowerSharp makes no keys, and stores and logs none.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- Create manifests with assertions, and sign them with an X.509 certificate or your own signer.
- Bind a manifest to the bytes of a file, and add a time stamp through your own client.
- Put the signed manifest into a PNG, JPEG, PDF or PPTX file, or into a separate `.c2pa` file for anything else. PDF needs `PowerSharp.Conversion`.
- Read such a manifest again, and verify signature, bytes and signer.

## Install

```shell
dotnet add package PowerSharp.Provenance
```

To only mark AI-made content in a deck, `PowerSharp` is enough.

## Sample

```csharp
using PowerSharp.Provenance.Verification;

VerificationResult result = ProvenanceVerifier.Verify(File.ReadAllBytes("picture.png"));
Console.WriteLine($"{result.Status}, signer: {result.Trust} {result.Signer}");
```

Pass your trust anchors in `ProvenanceVerifierOptions` to decide whose signatures you accept. 
Sign a picture that a program made:

```csharp
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

byte[] png = File.ReadAllBytes("plan.png");
using X509Certificate2 certificate = X509CertificateLoader.LoadPkcs12FromFile("signer.pfx", Environment.GetEnvironmentVariable("SIGNER_PASSWORD"));
var manifest = new ProvenanceManifest(
    SHA256.HashData(png),
    [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia)])],
    "plan.png");
File.WriteAllBytes("plan-signed.png", PngEmbedder.Embed(png, manifest, new X509ProvenanceSigner(certificate)));
```

`JpegEmbedder` and `ProvenancePart` do the same for JPEG files and for PPTX. The sample `PowerSharp.Samples.Provenance` in the repository shows all of them.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
