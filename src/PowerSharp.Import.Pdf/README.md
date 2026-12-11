# PowerSharp.Import.Pdf

PDF parser and page-to-slide conversion.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M6; it follows chapter 31 (import) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Import.Pdf
```

## Sample

Planned API (arrives in milestone M6):

```csharp
using PowerSharp;
using PowerSharp.Import.Pdf;

using var pdf = File.OpenRead("report.pdf");
using Presentation presentation = PdfImporter.CreatePresentation(pdf);
presentation.Save("report.pptx");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
