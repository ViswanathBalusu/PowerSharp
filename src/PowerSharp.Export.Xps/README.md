# PowerSharp.Export.Xps

XPS writer.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M3; it follows chapter 28 (XPS export) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Export.Xps
```

## Sample

Planned API (arrives in milestone M3):

```csharp
using PowerSharp;
using PowerSharp.Conversion;

using var presentation = Presentation.Load("deck.pptx");
Converter.Convert(presentation, "deck.xps");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
