# PowerSharp

The core package: the presentation document model (slides, shapes, text, tables, themes) and the readers and writers for PPTX, PPT and ODP.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M1; it follows chapter 07 (document model) and 21 (PPTX I/O) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp
```

## Sample

Planned API (arrives in milestone M1):

```csharp
using PowerSharp;

using var presentation = Presentation.Load("deck.pptx");
Console.WriteLine($"{presentation.Slides.Count} slides");
presentation.Save("copy.pptx");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
