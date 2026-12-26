# OpenDocument (ODP)

PowerSharp reads and writes `.odp`, `.otp` and `.fodp` (flat XML). The model is that of PowerPoint, and ODF does not have all of it: a save to ODP can lose things, and each loss is reported.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Security;
static Presentation presentation = null!;
static string folder = null!;
static Stream output = null!;
static SecretValue password = null!;
-->

## Read and write

```csharp
using var loaded = Presentation.Load(Path.Combine(folder, "deck.odp"));
Console.WriteLine(loaded.SourceFormat);
loaded.Save(Path.Combine(folder, "deck.pptx"));
presentation.Save(Path.Combine(folder, "copy.odp"));
```

The same model and the same options give the same bytes.

## Options

```csharp
var options = new OdpSaveOptions
{
    Version = OdfVersion.Odf14,
    TableStyles = TableStyleOutput.TemplateAndDirect,
    WriteThumbnail = true,
    LossPolicy = ConversionLossPolicy.ApproximateAndReport,
};
presentation.Save(output, DocumentFormat.Odp, new SaveOptions { Odp = options });
```

- `Version` is ODF 1.2, 1.3 (default) or 1.4.
- `Extensions` chooses the extension namespaces that are written: those of LibreOffice, and the round-trip markers of PowerSharp.
- `Flat` writes one XML file, `Template` a template.
- `WriteObjectReplacements`, `WriteSvgRasterFallback`, `EmbedFonts` and `TableStyles` decide what goes beside the content for other programs.

`OdpLoadOptions` has `UseRoundTripMarkers`, `ReadExtensions`, `UnitlessGradientAngles`, `ReportConversion` and `OpenPgpKeys`.

## Round-trip markers

With the PowerSharp extensions the writer adds marks that let PowerSharp read back what ODF cannot express, such as the names and types that PowerPoint uses. Other programs ignore them or drop them when they save; after such a save the values come from the ODF content alone. `UseRoundTripMarkers = false` ignores them on load.

## Encryption

A password set with `Security.SetPassword` encrypts the saved file with AES-256; `OdpSaveOptions.Encryption` chooses CBC or GCM and the number of key derivation rounds. A file with a password is opened with `LoadOptions.Password`. The old Blowfish encryption is read (`PS2335`) and not written; other algorithms fail with `PS2336`. Files encrypted for OpenPGP keys are opened with `OdpLoadOptions.OpenPgpKeys`.

```csharp
presentation.Security.SetPassword(password);
presentation.Save(Path.Combine(folder, "secret.odp"));
using var opened = Presentation.Load(Path.Combine(folder, "secret.odp"), new LoadOptions { Password = password });
```

## What a save would lose

`PptConversion.Preview` also works for ODP. What reading an ODP file could not keep is in `LoadReport.Conversion`.

```csharp
ConversionReport report = PptConversion.Preview(presentation, DocumentFormat.Odp);
Console.WriteLine(report.ToJson());
```

`ConversionLossPolicy.Fail` refuses a save that would lose something.

## Agents

The operation `previewConversion` takes the formats `odp`, `otp` and `fodp` and an `odpSaveOptions` object; the tool `save_presentation` takes the same object. Passwords are never operation parameters. [OpenDocument formats for agents](../ai/formats-odf.md) describes both for an agent.

## Loss table of a save

Taken from the [code catalog](../reference/codes.md).

| Code | What happens |
|---|---|
| `PS2340` | Theme colors and fonts resolved to fixed values. |
| `PS2341` | Layouts written as master pages. |
| `PS2342` | Effect dropped or approximated. |
| `PS2343` | Gradient approximated on save. |
| `PS2344` | Preset pattern written as bitmap fill. |
| `PS2345` | Line approximated. |
| `PS2346` | Text feature approximated. |
| `PS2347` | SmartArt written as shapes or picture. |
| `PS2348` | Chart written as picture. |
| `PS2349` | Math converted or written as picture. |
| `PS2350` | Media options dropped. |
| `PS2351` | Table style flattened. |
| `PS2352` | Sections dropped. |
| `PS2353` | Comment threads flattened. |
| `PS2354` | Animation approximated. |
| `PS2355` | Transition approximated. |
| `PS2356` | Custom XML dropped. |
| `PS2357` | Tags dropped. |
| `PS2358` | VBA project dropped. |
| `PS2359` | Graphic frame written as picture. |
| `PS2360` | Placeholder type mapped to nearest. |
| `PS2361` | Click action dropped. |
| `PS2362` | Embedded font dropped. |
| `PS2363` | OOXML signatures dropped. |
| `PS2364` | Sensitivity labels kept as custom properties only. |
| `PS2365` | Chart workbook dropped; values kept. |
| `PS2366` | Flip dropped. |

## Codes of reading

| Code | What happens |
|---|---|
| `PS2301` | Mimetype entry misplaced, compressed or missing. |
| `PS2302` | Manifest missing; reconstructed. |
| `PS2303` | Manifest and ZIP entries disagree. |
| `PS2304` | Newer ODF version read best effort. |
| `PS2305` | Foreign or unmapped content preserved. |
| `PS2306` | Unresolved or duplicate reference (style, page, ID). |
| `PS2307` | Style inheritance cycle. |
| `PS2308` | Invalid attribute value ignored. |
| `PS2309` | Unknown master page; first master used. |
| `PS2310` | Layout synthesized from a presentation page layout. |
| `PS2311` | Placeholder could not be matched to a layout placeholder. |
| `PS2312` | Invalid enhanced-geometry formula. |
| `PS2313` | Unknown custom-shape type; path geometry used. |
| `PS2314` | Gradient approximated on load. |
| `PS2315` | Hatch fill approximated by a pattern. |
| `PS2316` | Line marker approximated. |
| `PS2317` | Transform skew dropped. |
| `PS2318` | Chart class not mapped; replacement image used. |
| `PS2319` | Embedded document kept as an embedded object. |
| `PS2320` | Replacement image format not decodable (SVM). |
| `PS2321` | Timing node or key spline dropped or approximated. |
| `PS2322` | Unknown animation preset; custom effect kept. |
| `PS2323` | Transition unknown or approximated. |
| `PS2324` | Several notes layouts merged into one notes master. |
| `PS2325` | Text, picture or field feature approximated or preserved only. |
| `PS2326` | List level or numbering approximated. |
| `PS2327` | Table structure repaired. |
| `PS2329` | Settings preserved without a model equivalent. |
| `PS2330` | 3D scene preserved; rendered as placeholder. |
| `PS2331` | Caption or measure converted to shapes. |
| `PS2332` | Control, applet or floating frame preserved. |
| `PS2334` | Document signatures removed because content changed. |
| `PS2335` | Legacy Blowfish encryption read. |
| `PS2336` | Unsupported encryption algorithm. |
| `PS2337` | Unitless angle interpreted by producer rule. |
| `PS2338` | Master pages with different sizes; first size used. |
| `PS2339` | Path stretch points approximated. |

See the sample [OdpConversion](../../samples/OdpConversion/Program.cs).
