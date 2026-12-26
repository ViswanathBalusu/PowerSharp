# PowerSharp.Import.Pdf

Reads PDF files and turns their pages into slides.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- Inspect a PDF: pages, fonts, permissions and encryption.
- Make a presentation from a PDF, or add pages of a PDF to a presentation.
- Keep a page as editable shapes and text, or as a picture.
- Open encrypted files when you give the password.

## Install

```shell
dotnet add package PowerSharp.Import.Pdf
```

To only convert a file from one format to another, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`.

## Sample

```csharp
using PowerSharp;
using PowerSharp.Import.Pdf;

using var pdf = File.OpenRead("report.pdf");
using Presentation presentation = PdfImporter.CreatePresentation(pdf);
presentation.Save("report.pptx");
```

## For agents

`PdfImportOperationModule.Instance` has the operation `importPdfPages`. A host adds it to its `OperationRegistryBuilder`; it is not among the core operations. With `PdfImportOperationModule.Create` the host also gives what draws pages, for the picture modes.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
