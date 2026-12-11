# PowerSharp.Import.Html

HTML subset parser and HTML-to-text-frame conversion.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M6; it follows chapter 31 (import) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Import.Html
```

## Sample

Planned API (arrives in milestone M6):

```csharp
using PowerSharp;
using PowerSharp.Import.Html;

using var presentation = Presentation.Create();
HtmlImporter.ImportSlides(presentation, File.ReadAllText("page.html"));
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
