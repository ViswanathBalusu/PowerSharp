# PowerSharp.Export.Xps

Writes presentations as XPS.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- XPS and OpenXPS, chosen by the options or the file extension.
- Slides, notes pages and handouts, with embedded fonts and images.

## Install

```shell
dotnet add package PowerSharp.Export.Xps
```

To only convert a file from one format to another, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`.

## Sample

```csharp
using PowerSharp;
using PowerSharp.Export.Xps;

using var presentation = Presentation.Load("deck.pptx");
presentation.SaveAsXps("deck.xps");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
