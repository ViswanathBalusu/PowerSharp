# PowerSharp.Conversion

One-call conversion between every supported format, merging and compressing presentations, and format dispatch over all readers and exporters.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M6; it follows chapter 34 (convenience APIs and utilities) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Conversion
```

## Sample

Planned API (arrives in milestone M6):

```csharp
using PowerSharp.Conversion;

Converter.Convert("deck.pptx", "deck.pdf");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
