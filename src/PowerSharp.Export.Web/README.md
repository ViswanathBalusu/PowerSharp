# PowerSharp.Export.Web

HTML, Markdown and XAML writers.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M6; it follows chapter 30 (web exports) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Export.Web
```

## Sample

Planned API (arrives in milestone M6):

```csharp
using PowerSharp;
using PowerSharp.Conversion;

using var presentation = Presentation.Load("deck.pptx");
Converter.Convert(presentation, "deck.html");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
