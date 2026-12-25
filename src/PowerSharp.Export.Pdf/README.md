# PowerSharp.Export.Pdf

Writes presentations and slides as PDF.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- PDF, PDF/A and PDF/UA, with tags for screen readers.
- Encryption with passwords and permissions, digital signatures and attachments.
- Slides, notes pages and handouts.

## Install

```shell
dotnet add package PowerSharp.Export.Pdf
```

To only convert a file from one format to another, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`.

## Sample

```csharp
using PowerSharp;
using PowerSharp.Export.Pdf;

using var presentation = Presentation.Load("deck.pptx");
presentation.SaveAsPdf("deck.pdf");
```

```csharp
using PowerSharp;
using PowerSharp.Export.Pdf;

using var presentation = Presentation.Load("deck.pptx");
var options = new PdfExportOptions
{
    Compliance = PdfCompliance.PdfA2a,
    Metadata = new PdfMetadataOptions { Language = "en-US" },
};
presentation.SaveAsPdf("archive.pdf", options);
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
