# PowerSharp.Provenance

C2PA manifests, which say who made a file and how: create, sign and verify them. You supply the signing key through `IProvenanceSigner`. PowerSharp makes no keys, and stores and logs none.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- Create manifests with assertions, and sign them with an X.509 certificate or your own signer.
- Bind a manifest to the bytes of a file, and add a time stamp through your own client.
- Read the manifest of a PNG or JPEG file or a separate manifest file, and verify signature, bytes and signer.
- It does not yet put a manifest into a PNG, JPEG, PDF or PPTX file for you.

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

Pass your trust anchors in `ProvenanceVerifierOptions` to decide whose signatures you accept. To sign, see the sample `PowerSharp.Samples.Provenance` in the repository.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
