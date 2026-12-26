# PPT (PowerPoint 97-2003)

PowerSharp reads and writes `.ppt`, `.pps` and `.pot`. The format of a file is found from its content, and `Save(path)` takes the format from the extension. PPT is an older format than PPTX: a save to PPT can lose things, and every loss is reported.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
static Presentation presentation = null!;
static string folder = null!;
static Stream output = null!;
-->

## Read

```csharp
using var old = Presentation.Load(Path.Combine(folder, "deck.ppt"));
Console.WriteLine(old.SourceFormat);
Console.WriteLine(old.LoadReport.Repairs.Count);
old.Save(Path.Combine(folder, "deck.pptx"));
```

A damaged file is repaired where that is safe, and the load report says what was done. A file that has no usable `Current User` stream is recovered by scanning.

`LoadOptions.Ppt` has the settings of the reader:

```csharp
var load = new LoadOptions
{
    Ppt = new PptLoadOptions
    {
        UseRoundTripRecords = true,
        LegacyAnimation = LegacyAnimationMode.PreferExtendedTiming,
        RecoverMissingCurrentUser = false,
        ReportConversion = true,
    },
};
using var strict = Presentation.Load(Path.Combine(folder, "deck.ppt"), load);
```

| Setting | Default | What it does |
|---|---|---|
| `UseRoundTripRecords` | on | Reads the newer XML that PowerPoint 2007 and later keep in the file (see below). |
| `LegacyAnimation` | `PreferExtendedTiming` | Which animation records are read: the newest that is valid, only those of PowerPoint 97 (`LegacyOnly`) or none (`Ignore`). |
| `RecoverMissingCurrentUser` | on | Scans for the newest state of a file without a usable `Current User` stream. When it is off, such a file is refused as damaged. |
| `PowerPoint95` | `Reject` | See PowerPoint 95 below. |
| `ReportConversion` | on | Fills `LoadReport.Conversion`. |

## Round-trip records

PowerPoint 2007 and later store parts of the newer XML in a PPT file (theme, layouts, color map, text styles, timing). PowerSharp reads them and writes them (`WriteRoundTripRecords`, on by default), so that PPTX to PPT and back keeps more than the binary records can hold. Without them the theme is reduced to scheme colors and fonts (`PS2264`).

## Options

```csharp
var save = new PptSaveOptions
{
    WriteLegacyAnimation = true,
    EmbedFonts = false,
    LossPolicy = ConversionLossPolicy.ApproximateAndReport,
};
presentation.Save(output, DocumentFormat.Ppt, new SaveOptions { Ppt = save });
```

`PptSaveOptions` also has `CompressMetafiles`, `CompressEmbeddedStorages`, `WriteThumbnail`, `PreserveDowngradedOoxml`, `MediaLinks` and `RootStorageClassId`; the XML documentation of each says what it does.

## What a save would lose

`PptConversion.Preview` returns the report that a save to PPT or ODP would produce, without writing anything; other target formats are refused. What reading a PPT file could not keep is in `LoadReport.Conversion`.

```csharp
ConversionReport report = PptConversion.Preview(presentation, DocumentFormat.Ppt);
foreach (ConversionLoss loss in report.Losses)
{
    Console.WriteLine($"{loss.Code} {loss.Kind} {loss.Feature}");
}
```

`LossPolicy` decides what a save does with a loss: `ApproximateAndReport` (default) writes the nearest form, `DropAndReport` leaves the feature out, `Fail` refuses the save, and then no file is written.

## PowerPoint 95

Files of PowerPoint 95 and older are recognized and refused (`PS2218`). `PowerPoint95Handling.ReadBestEffort` is declared and not implemented.

## Loss table

These codes are reported by a save to PPT. The table is taken from the [code catalog](../reference/codes.md).

| Code | What happens |
|---|---|
| `PS2240` | Value clamped to the binary range (levels, sizes). |
| `PS2241` | Shape effect dropped or approximated. |
| `PS2242` | Fill approximated. |
| `PS2243` | Line approximated. |
| `PS2244` | SmartArt written as shapes or picture. |
| `PS2245` | Chart written as picture. |
| `PS2246` | Media linked or reduced to poster frame. |
| `PS2247` | Transition approximated. |
| `PS2248` | Animation approximated. |
| `PS2249` | Table style flattened into direct formatting. |
| `PS2250` | Text property dropped or approximated. |
| `PS2251` | Preset written as custom geometry. |
| `PS2253` | Threaded comments flattened. |
| `PS2254` | Sections dropped. |
| `PS2255` | Image converted to PNG. |
| `PS2256` | Placeholder type mapped to nearest. |
| `PS2257` | Hyperlink option dropped. |
| `PS2258` | Embedded font dropped. |
| `PS2259` | Custom XML part dropped. |
| `PS2260` | Math written as picture. |
| `PS2261` | Ink written as picture. |
| `PS2262` | Zoom object written as picture. |
| `PS2263` | 3D model or other graphic frame written as picture. |
| `PS2264` | Round-trip records disabled; theme features reduced to scheme colors and fonts. |

## Codes of reading

| Code | What happens |
|---|---|
| `PS2201` | Current User missing or invalid; user edit recovered by scanning. |
| `PS2202` | User-edit chain cycle or overflow; directory built from the edits read. |
| `PS2203` | Invalid persist directory entry or persist object kind mismatch; reference dropped. |
| `PS2204` | Record length exceeds its parent or structure; record clamped or skipped. |
| `PS2205` | Unknown or misplaced record preserved. |
| `PS2206` | Unexpected record version, instance or duplicate property accepted. |
| `PS2207` | Text style runs do not cover the text; runs repaired. |
| `PS2208` | Broken slide, master or notes reference; default used or ID renumbered. |
| `PS2209` | Missing or unreadable blip; empty picture placeholder. |
| `PS2210` | Blip or storage decompression failed or size mismatch. |
| `PS2211` | Round-trip record or metroBlob checksum mismatch; binary data used. |
| `PS2212` | Round-trip record content invalid; ignored. |
| `PS2213` | Layout, theme or derived master synthesized. |
| `PS2215` | Extended timing invalid; legacy animation used. |
| `PS2218` | PowerPoint 95 (or older) file not supported. |
| `PS2219` | PICT picture kept without decoding. |
| `PS2220` | Incremental saves flattened into one user edit. |
| `PS2221` | Scheme color index out of range. |
| `PS2223` | Outline text reference or hyperlink location unresolved. |
| `PS2224` | Invalid property in a property set skipped. |
| `PS2225` | Table group could not be converted to a table. |
| `PS2226` | {count} characters that text cannot hold were replaced with U+FFFD. |

See the sample [PptConversion](../../samples/PptConversion/Program.cs).
