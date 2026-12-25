# PowerSharp.All

Meta-package: one reference for the PowerSharp libraries (core, rendering, exporters, importers, conversion, AI tools and the agent host).

> **Status: pre-release.** The API can still change before 1.0.
> The package has no code of its own. It only depends on the other packages.

## Install

```shell
dotnet add package PowerSharp.All
```

It does not include `PowerSharp.Mcp`, `PowerSharp.Agents.AgUi` and `PowerSharp.Agents.A2A`, which need the ASP.NET Core shared framework. To only convert files, `PowerSharp.Conversion` is enough.

## Sample

```csharp
using PowerSharp;
using PowerSharp.Conversion;

using var presentation = Presentation.Load("deck.pptx");
Console.WriteLine($"{presentation.Slides.Count} slides");
Converter.Convert(presentation, "deck.pdf");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
