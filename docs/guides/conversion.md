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

## The helpers

| Helper | What it does |
|---|---|
| `Converter.Convert` | one input (path, stream or presentation) to one output; the format comes from `ConvertOptions.Format` or the extension |
| `Converter.ConvertAsync` | the same, asynchronous, with progress |
| `Converter.ConvertPerSlide` | one file for each slide, named by an `OutputNamer` |
| `Converter.ConvertBatch` | many files into a folder; a file that fails is listed and the others go on |
| `PresentationMerger.Merge` | several presentations into one |
| `PresentationCompressor.Compress` | smaller pictures and fonts, unused masters removed |
| `PresentationText.Extract` | the text per slide, as plain text, Markdown, JSON or prompt text |

`ConvertOptions` has `Format`, `Slides`, `IncludeHidden`, `Overwrite`, `NamePattern`, `MaxDegreeOfParallelism`, `Load`, `Diagnostics` and one options object for each format (`Pdf`, `Html`, `Svg`, `Raster` and so on).

```csharp
string[] inputs = Directory.GetFiles(folder, "*.pptx");
BatchConversionResult batch = Converter.ConvertBatch(inputs, Path.Combine(folder, "pdf"), new ConvertOptions { Format = ExportFormat.Pdf });
foreach (BatchItemResult item in batch.Items.Where(item => item.Result is null))
{
    Console.WriteLine($"{Path.GetFileName(item.InputPath)}: {item.ErrorCode}");
}
```

## The tool

The command line tool `powersharp` has these helpers as commands. The [command line guide](cli.md) lists every command, option, exit code and example.

Samples: [ConvertFolder](../../samples/Conversion/ConvertFolder/Program.cs) and [ExtractTextForPrompt](../../samples/Conversion/ExtractTextForPrompt/Program.cs). The behavior is tested in [the conversion tests](../../tests/PowerSharp.Conversion.Tests).
