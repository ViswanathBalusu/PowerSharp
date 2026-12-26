# PowerPoint 97-2003 formats for agents

PowerSharp loads and saves `ppt` (presentation), `pps` (show) and `pot` (template). These formats are older than PPTX, so a save can approximate or drop content. Ask before you save: `previewConversion` tells what would be lost, writes nothing and changes nothing. The [guide](../guides/ppt.md) is for people who write programs.

## previewConversion

`format` is `ppt`, `pps` or `pot` (or `odp`, `otp`, `fodp`, see [formats-odf.md](formats-odf.md)). The options of these formats go in `options`; give the ones that the save will use, because some of them change what is lost.

```json
{ "op": "previewConversion", "format": "ppt" }
```

```json
{ "op": "previewConversion", "format": "pps", "options": { "writeRoundTripRecords": false, "lossPolicy": "dropAndReport" } }
```

The `data` of the result is the report:

```json
{ "sourceFormat": "pptx", "targetFormat": "ppt", "losses": [ { "code": "PS2246", "kind": "dropped", "severity": "dataLoss", "feature": "media", "target": "slide:256/shape:4", "occurrences": 1, "action": "written as its poster frame" } ] }
```

| Member of a loss | Meaning |
|---|---|
| `code` | What happened, a code of the [loss table](../guides/ppt.md#loss-table). |
| `kind` | `dropped`, `approximated`, `flattened` (a simpler structure that looks the same), `rasterized` (a picture instead of an element that can be edited), `linked` or `clamped`. |
| `severity` | `info` and `minor` need no action. `major` can be seen. `dataLoss` means that content or behaviour is gone. |
| `feature` | A stable key, for example `text.level`. |
| `target` | The ref of the first element concerned, or `null`. Use it in the operation that repairs the element. |
| `occurrences` | How many elements are concerned. |
| `action` | What the save writes instead. |

An empty `losses` means that the format holds everything.

## pptSaveOptions

The schema is `ppt-save-options`. The tool `save_presentation` takes the object as `pptSaveOptions`; `previewConversion` takes the same object as `options`. Leave out what you do not need.

| Member | What it does | Default |
|---|---|---|
| `writeRoundTripRecords` | Writes the newer XML from which PowerPoint 2007 and later read back what the format cannot say | `true` |
| `writeLegacyAnimation` | Writes the animation settings of PowerPoint 97 too | `true` |
| `compressMetafiles` | Compresses EMF, WMF and PICT pictures | `true` |
| `compressEmbeddedStorages` | Compresses embedded objects and the macro project | `true` |
| `writeThumbnail` | Writes a picture of the first slide, when the host can draw one | `true` |
| `embedFonts` | Embeds the fonts that allow it | `false` |
| `preserveDowngradedOoxml` | Keeps lossless copies of the elements that were approximated, which only PowerSharp reads back | `false` |
| `rootStorageClassId` | The class identifier of the file, as the text of a GUID | that of PowerPoint |
| `lossPolicy` | `approximateAndReport`, `dropAndReport`, `fail` | `approximateAndReport` |

`pptSaveOptions` with a path that does not end in `.ppt`, `.pps` or `.pot` is an error.

## Before you save

1. Send `previewConversion` with the options of the save.
2. Read the losses of the severities `major` and `dataLoss`. Change the elements that their `target` names, or tell the person what will be lost.
3. Save with `"lossPolicy": "fail"` when nothing may be lost: the save then writes nothing and fails with `PSA2203`, and the error carries the report.

| Error | When | What to do |
|---|---|---|
| `PSA2201` | `format` is not one of the six formats | Use a format of `expected`. |
| `PSA2202` | A value of the options is wrong, the options do not fit the format, or `odpSaveOptions` is given with `ppt`, `pps` or `pot` | Use a value of `expected` at the place that the pointer names. |
| `PSA2203` | `lossPolicy` is `fail` and content would be lost | Read the report, change the elements, or save with another policy. |

## Lint rules

These rules find the same while you edit. They run only when a target format is named: the argument `targetFormats` of the tool `lint_presentation`, or `LintOptions.TargetFormats` in a program.

```json
{ "targetFormats": ["ppt"] }
```

| Rule | Severity | Reports | What to do |
|---|---|---|---|
| `PSL2201` | warning | An element that would lose content or be approximated with severity `major` or `dataLoss`, one finding for each feature and element. The threshold `minSeverity` sets the lowest severity (0 info, 1 minor, 2 major, 3 data loss). | Keep the PPTX, or accept the loss. |
| `PSL2202` | info | Paragraphs deeper than level 5, which is all that the format has. The threshold `minParagraphs` says how many a shape needs. | Lower the level with `setParagraphFormat`. |
| `PSL2203` | warning | Video, and sound that is not WAV, which become a poster picture. | Keep the PPTX, or let the host write the media files beside the presentation. |

No rule suggests operations. The rules plan the save as the writer does, which takes about as long as the save.
