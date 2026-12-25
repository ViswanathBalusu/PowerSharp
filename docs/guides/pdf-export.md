# PDF export

The package `PowerSharp.Export.Pdf` writes PDF, including PDF/A, PDF/UA and encrypted files. The same deck, options and fonts give the same bytes.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Export.Pdf;
static Presentation presentation = null!;
static Stream output = null!;
-->

## Save as PDF

```csharp
PdfExportResult result = presentation.SaveAsPdf(output);
```

## For an archive and for screen readers

PDF/A-2a needs a language of the document. The result says what the file claims; a validator such as veraPDF checks the claim.

```csharp
var options = new PdfExportOptions
{
    Compliance = PdfCompliance.PdfA2a,
    Metadata = new PdfMetadataOptions { Language = "en-US" },
};
_ = presentation.SaveAsPdf(output, options);
```

See the sample [ArchivalPdf](../../samples/Compliance/ArchivalPdf/Program.cs). To protect a deck itself with a password, see [PasswordProtection](../../samples/Compliance/PasswordProtection/Program.cs).
