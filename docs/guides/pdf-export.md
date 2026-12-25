# PDF export

The package `PowerSharp.Export.Pdf` writes PDF, including PDF/A, PDF/UA, encrypted and signed files. The same deck, options and fonts give the same bytes; a signed or encrypted file differs from run to run where the signature or the random values are.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Export.Pdf;
using PowerSharp.Security;
static Presentation presentation = null!;
static Stream output = null!;
static PdfSigner signer = null!;
static SecretValue userPassword = null!;
static SecretValue ownerPassword = null!;
-->

## Save as PDF

```csharp
PdfExportResult result = presentation.SaveAsPdf(output);
```

Without options the file is PDF 1.7 with one page for every slide that is not hidden. `presentation.SaveAsPdf(path)` and `slide.SaveAsPdf(stream)` exist too.

## Options

`PdfExportOptions` is immutable; change a copy with `with`.

| Property | What it sets |
|---|---|
| `Compliance` | PDF version and standards, see below |
| `Pages`, `Layout` | which slides, and slide, notes or handout pages |
| `Fonts`, `Images`, `Compression` | embedding, image resolution and encoding, stream compression |
| `Navigation`, `Metadata` | outline, links, viewer settings, title, language and XMP |
| `Accessibility`, `Attachments` | tags, and files that are embedded |
| `Encryption`, `Signature` | passwords and permissions, PAdES signature |
| `PagePerBuildStep`, `SlideFrame`, `Rendering`, `Runtime` | a page per animation step, a frame around slides, drawing and limits |

A setting that the compliance overrides, or that cannot be applied, is reported as `PS2702` in `result.Summary.Diagnostics`. An export that cannot keep its claim fails and writes no file.

## Profiles

`Compliance` names a version (`Pdf14` to `Pdf20`) or a standard: `PdfA1a`, `PdfA1b`, `PdfA2a`, `PdfA2b`, `PdfA2u`, the PDF/A-3 and PDF/A-4 levels, `PdfUa1`, `PdfUa2`, and combinations with WTPDF. `PdfExport.ResolveProfile(options)` returns the settings that the export will force, without writing anything.

A standard forces these settings:

| Setting | Forced to | When |
|---|---|---|
| Version | the version of the standard | every standard |
| Every font embedded, XMP written | on | every standard |
| Tagged structure | on | PDF/UA, WTPDF and PDF/A level a |
| Viewer shows the document title | on | PDF/UA and WTPDF |
| sRGB output intent | written | PDF/A |
| Encryption, page transitions | off | PDF/A |
| Transparency | flattened | PDF/A-1 |
| Object streams | off | PDF 1.4, so also PDF/A-1 |
| Embedded OLE data and file attachment annotations | off | PDF/A-1, A-2 and A-4 (not A-3 and A-4f) |
| PDF/A-4f becomes PDF/A-4 | | nothing is embedded |
| Permission to extract text for accessibility | on | an encrypted PDF/UA or WTPDF file |

Combinations that contradict each other, such as PDF/A with encryption or PDF/A-1 with PDF/UA, fail with `PS2701`.

```csharp
var options = new PdfExportOptions
{
    Compliance = PdfCompliance.PdfA2a,
    Metadata = new PdfMetadataOptions { Language = "en-US" },
};
PdfProfile profile = PdfExport.ResolveProfile(options);
_ = presentation.SaveAsPdf(output, options);
```

The file says what it claims to conform to. A validator such as veraPDF checks the claim. A validator cannot judge whether alternative texts and the reading order make sense.

## Fonts and licensing

Fonts are embedded as subsets of the glyphs that are used (`PdfFontOptions.Embedding`). A font file says whether it may be embedded. PowerSharp follows that: for a font that may not be embedded the text is drawn as outlines (`RestrictedFontHandling.Outline`, the default), or the export fails with `PS2717` (`Restricted = Error`). Which fonts you are allowed to install and use is a matter of their licenses; PowerSharp ships none of the Microsoft fonts. A missing font is replaced, and then the pages look different from PowerPoint.

## Images

Pictures are reduced to `Images.SufficientResolution` (300 DPI at their placed size) and JPEG files are embedded unchanged when nothing has to be done to them. `Images.Compression`, `JpegQuality` and `MetafilesAsPng` change that. Parts that PDF cannot express are drawn as pictures at `Images.RasterIslandDpi`, with invisible text over them.

## Encryption

```csharp
var protectedOptions = new PdfExportOptions
{
    Encryption = new PdfEncryptionOptions
    {
        UserPassword = userPassword,
        OwnerPassword = ownerPassword,
        Algorithm = PdfEncryptionAlgorithm.Aes256,
        Permissions = PdfPermissions.Print,
    },
};
_ = presentation.SaveAsPdf(output, protectedOptions);
```

Use `Aes256`. The RC4 algorithms are weak and exist for old readers (`PS2736`). Permissions are a request to the reader, not a protection: only the user password keeps the content secret.

## Signing

```csharp
var signedOptions = new PdfExportOptions
{
    Signature = new PdfSignatureOptions { Signer = signer, Level = PadesLevel.BB, Reason = "Approved" },
};
_ = presentation.SaveAsPdf(output, signedOptions);
```

`PdfSigner.FromCertificate` uses a certificate with its private key, `FromCallback` a key that stays elsewhere, for example in a hardware module. The levels are `BB`, `BT`, `BLT` and `BLTA`. From `BT` on you supply a `Timestamp` callback, and from `BLT` on a `ValidationData` callback: PowerSharp opens no network connection. The signature is invisible.

## Troubleshooting

| Code | What to do |
|---|---|
| `PS2701` | Two settings contradict each other; the message names them. Remove one, for example the encryption for PDF/A |
| `PS2702` | A setting was changed for the profile; no action needed if that is what you want |
| `PS2704` | The selection has no slides; hidden slides are not included unless selected |
| `PS2705` | A resource limit was reached; raise it in `Runtime` for trusted input |
| `PS2717`, `PS2718`, `PS2719` | A font may not be embedded, cannot be subset or cannot be read; use another font |
| `PS2720` to `PS2723` | A link was dropped: forbidden scheme, a target that is not exported, or an action that PDF does not have |
| `PS2724` | Set `Metadata.Language` for PDF/UA and PDF/A level a |
| `PS2728` | A figure or formula has no alternative text; set it in the deck |
| `PS2729` | Heading levels skip a level; check the titles |
| `PS2731`, `PS2732` | The password has characters that the algorithm cannot encode, or equals the owner password |
| `PS2737` | Audio and video are not embedded |
| `PS2738` | The signature needs more room; raise `ReservedContentsBytes` |

All codes are in the [code catalog](../reference/codes.md).

## Samples

[Basic](../../samples/PdfExport/Basic/Program.cs), [Archival](../../samples/PdfExport/Archival/Program.cs) (PDF/A-2b and A-4), [Accessible](../../samples/PdfExport/Accessible/Program.cs) (PDF/UA-1 and UA-2), [Protected](../../samples/PdfExport/Protected/Program.cs) (AES-256), [Signed](../../samples/PdfExport/Signed/Program.cs) (PAdES with a test certificate). [ArchivalPdf](../../samples/Compliance/ArchivalPdf/Program.cs) writes PDF/A-2a. To protect the deck itself with a password, see [PasswordProtection](../../samples/Compliance/PasswordProtection/Program.cs).
