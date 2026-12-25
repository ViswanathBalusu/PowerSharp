# Conversion and the command line

`PowerSharp.Conversion` converts in one call between the formats, merges decks and makes them smaller. `PowerSharp.Cli` does the same from a shell.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Conversion;
static string folder = null!;
-->

## One call

```csharp
_ = Converter.Convert(Path.Combine(folder, "deck.pptx"), Path.Combine(folder, "deck.pdf"));
_ = PresentationMerger.Merge([Path.Combine(folder, "first.pptx"), Path.Combine(folder, "second.pptx")], Path.Combine(folder, "all.pptx"), new MergeOptions { SectionPerSource = true });

using var presentation = Presentation.Load(Path.Combine(folder, "all.pptx"));
_ = PresentationCompressor.Compress(presentation);
Console.WriteLine(PresentationText.Extract(presentation).ToPlainText());
```

## The tool

```shell
dotnet tool install --global PowerSharp.Cli
powersharp convert deck.pptx -o deck.pdf
powersharp render deck.pptx --slides 1-3 --width 1280 --out-dir images
powersharp lint deck.pptx --min-severity warning --json
```

`powersharp --help` lists the commands. The [README of the tool](../../src/PowerSharp.Cli/README.md) describes passwords, limits and exit codes. The behavior is tested in [the conversion tests](../../tests/PowerSharp.Conversion.Tests).
