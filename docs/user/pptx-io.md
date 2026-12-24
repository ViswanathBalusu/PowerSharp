# Reading and writing PPTX

Status: draft · Task: [T21.20.01](../backlog/E21-pptx-io.md) · Spec: [chapter 21](../spec/21-pptx-io.md) · Requirement: FR-PPTX-220

This guide says how PowerSharp reads and writes the PowerPoint XML formats, what it keeps and which options change that. The code blocks are one program, with `folder` a directory that you may write to; `PptxIoGuideTests` in `tests/PowerSharp.Tests` compiles and runs it. Two runnable samples are in [samples/Pptx](../../samples/Pptx): `SaveVariants` and `InspectFolder`.

## Loading and saving

```csharp
using var created = Presentation.Create();
_ = created.Slides.Add(created.Masters[0].Layouts[0]);
string path = Path.Combine(folder, "deck.pptx");
created.Save(path);

using var deck = Presentation.Load(path);
deck.Save(Path.Combine(folder, "deck.ppsx"));
using var buffer = new MemoryStream();
deck.Save(buffer, DocumentFormat.PptxFlatXml);
```

## Variants

| `DocumentFormat` | Extension | Holds a VBA project |
|---|---|---|
| `Pptx` | `.pptx` | no |
| `Pptm` | `.pptm` | yes |
| `Ppsx` | `.ppsx` (slide show) | no |
| `Ppsm` | `.ppsm` | yes |
| `Potx` | `.potx` (template) | no |
| `Potm` | `.potm` | yes |
| `PptxFlatXml` | `.xml` | one XML file that holds the whole package |

All of them load into the same model, and `Presentation.SourceFormat` says which one a document was. `Save(path)` chooses the variant from the extension and throws `UnsupportedFormatException` for an extension it does not know; `Save(stream, format)` takes the format. When the extension of a file and its content disagree, the content wins and PS2118 is reported.

## Conformance class

A presentation is saved in the class it was loaded in (`OoxmlConformance.AsLoaded`, the default), and a new one is Transitional. `Transitional`, `Strict` and `Ecma376First` force a class. Content that Strict cannot express is dropped with a diagnostic.

```csharp
var strict = new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } };
deck.Save(Path.Combine(folder, "strict.pptx"), strict);
using var loadedStrict = Presentation.Load(Path.Combine(folder, "strict.pptx"));
OoxmlConformance? conformance = loadedStrict.SourceConformance;
```

## Preservation and repairs

Content that PowerSharp has no model for (unknown elements, attributes and extensions, ignorable namespaces, alternate content, whole parts) is kept and written again. A damaged file is repaired where that is possible, and every repair is reported; [Repairs when a PPTX file is loaded](pptx-repairs.md) explains each of them.

```csharp
foreach (LoadRepair repair in deck.LoadReport.Repairs)
{
    Console.WriteLine($"{repair.Code} {repair.PartName}: {repair.Description}");
}

foreach (PreservedPartInfo part in deck.PreservedContent.Parts)
{
    Console.WriteLine(part.PartName);
}

var failOnRepair = new LoadOptions { Repair = RepairPolicy.Strict };
```

With `RepairPolicy.Strict` a load that would have to repair something fails with `CorruptDocumentException` instead.

## Verbatim copy

A loaded part that did not change, and whose relationships did not change, is copied byte for byte, compressed data included. Changing one slide rewrites that slide and leaves the others alone. `ForceRewrite` writes every part anew.

```csharp
var rewrite = new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } };
deck.Save(Path.Combine(folder, "rewritten.pptx"), rewrite);
```

A presentation keeps reading its source while it is open, so keep a source stream open until you dispose the presentation, or load with another `LoadOptions.SourceAccess`.

## Thumbnails

The default, `ThumbnailPolicy.RegenerateWhenAvailable`, renders a new thumbnail when `SaveOptions.Layout.Thumbnail` holds a service and otherwise keeps the loaded one. `Preserve` always keeps it, `Remove` writes none, and `Regenerate` fails when there is no service. PowerSharp ships no thumbnail service yet, and drawing a thumbnail is not implemented: a save that would have to draw one throws `FeatureNotSupportedException`.

```csharp
var noThumbnail = new SaveOptions { Pptx = new PptxSaveOptions { Thumbnail = ThumbnailPolicy.Remove } };
var mustRender = new SaveOptions { Pptx = new PptxSaveOptions { Thumbnail = ThumbnailPolicy.Regenerate } };
```

## Macros

Saving a presentation with a VBA project to `.pptx`, `.ppsx` or `.potx` drops the project and reports PS3306. `MacroPolicy.Fail` makes that save throw `FeatureNotSupportedException` instead. Saving a presentation without macros to a macro-enabled variant is allowed.

```csharp
var keepMacrosOrFail = new SaveOptions { Pptx = new PptxSaveOptions { Macros = MacroPolicy.Fail } };
deck.Save(Path.Combine(folder, "checked.pptx"), keepMacrosOrFail);
```

## Part names

`PartNamingPolicy.Preserve`, the default, keeps the names that parts were loaded with and gives a new part the lowest free number of its family. `Normalize` numbers the parts in document order, which changes more of the package.

```csharp
var renumber = new SaveOptions { Pptx = new PptxSaveOptions { PartNaming = PartNamingPolicy.Normalize } };
deck.Save(Path.Combine(folder, "renumbered.pptx"), renumber);
```

## Determinism

The same model and the same options give the same bytes. Every ZIP entry carries `ZipTimestamp` (1980-01-01 by default), so no clock is read for it. Options that update properties, such as `SaveOptions.UpdateModifiedTime`, use `SaveOptions.TimeProvider`.

```csharp
var stamped = new SaveOptions { Pptx = new PptxSaveOptions { ZipTimestamp = new DateTime(2026, 1, 1) } };
using var first = new MemoryStream();
using var second = new MemoryStream();
deck.Save(first, DocumentFormat.Pptx, stamped);
deck.Save(second, DocumentFormat.Pptx, stamped);
```

## Cheap operations

`Presentation.Inspect` reads no slide: it reports the format, the conformance class, the number of slides, the slide size, macros, signatures and encryption. A load with `LoadScope.PropertiesOnly` gives the properties, the custom XML parts and the list of slides without their content; such a presentation cannot be saved. `Presentation.UpdateProperties` changes properties and copies everything else.

```csharp
PresentationInfo info = Presentation.Inspect(path);
using var properties = Presentation.Load(path, new LoadOptions { Scope = LoadScope.PropertiesOnly });
using (FileStream input = File.OpenRead(path))
using (FileStream output = File.Create(Path.Combine(folder, "titled.pptx")))
{
    Presentation.UpdateProperties(input, output, static values => values.Core.Title = "Quarterly report");
}
```
