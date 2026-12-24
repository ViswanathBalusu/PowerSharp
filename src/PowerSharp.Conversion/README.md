# PowerSharp.Conversion

One-call conversion between every supported format, merging and compressing presentations, and format dispatch over all readers and exporters.

## Install

```shell
dotnet add package PowerSharp.Conversion
```

## Sample

```csharp
using PowerSharp;
using PowerSharp.Conversion;

Converter.Convert("deck.pptx", "deck.pdf");

PresentationMerger.Merge(["first.pptx", "second.pptx"], "all.pptx", new MergeOptions { SectionPerSource = true });

using Presentation presentation = Presentation.Load("deck.pptx");
CompressionReport report = PresentationCompressor.Compress(presentation);
Converter.Convert(presentation, "small.pptx");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
