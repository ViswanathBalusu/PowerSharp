# File formats

PowerSharp reads and writes the PPTX family (`.pptx`, `.pptm`, `.ppsx`, `.potx` and their macro variants), flat OPC XML, the binary `.ppt` and OpenDocument `.odp`. The format of a file is found from its content, and `Save(path)` takes the format from the extension.

<!-- snippet-context
using PowerSharp;
static string folder = null!;
-->

## Open and save

```csharp
using var presentation = Presentation.Load(Path.Combine(folder, "deck.ppt"));
Console.WriteLine(presentation.SourceFormat);
presentation.Save(Path.Combine(folder, "deck.pptx"));
presentation.Save(Path.Combine(folder, "deck.odp"));

using var stream = new MemoryStream();
presentation.Save(stream, DocumentFormat.Potx);
```

## Look without loading

`Presentation.Inspect` reads the facts of a file without building its model.

```csharp
PresentationInfo info = Presentation.Inspect(Path.Combine(folder, "deck.pptx"));
Console.WriteLine($"{info.Format}, slides {info.SlideCount}, macros {info.HasMacros}, encrypted {info.IsEncrypted}");
```

## What was repaired

A damaged file is repaired where that is safe, and `LoadReport` says what was done.

```csharp
using var loaded = Presentation.Load(Path.Combine(folder, "deck.pptx"));
Console.WriteLine(loaded.LoadReport.Repairs.Count);
```

A saved deck that was not changed is written from the bytes of its source. The same model and the same options give the same bytes.

See the samples [SaveVariants](../../samples/Pptx/SaveVariants/Program.cs) and [InspectFolder](../../samples/Pptx/InspectFolder/Program.cs).
