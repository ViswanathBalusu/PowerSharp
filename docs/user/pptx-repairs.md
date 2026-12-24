# Repairs when a PPTX file is loaded

Status: draft · Task: [T21.20.03](../backlog/E21-pptx-io.md) · Spec: [chapter 21, section 6.10](../spec/21-pptx-io.md#610-repair-catalog) · Requirements: FR-PPTX-240, FR-PPTX-241

A PPTX file can be damaged and still hold a usable presentation. PowerSharp repairs what it can while it loads, and it tells you about every repair. This page lists all of them: what sets each one off, and what you find in the loaded presentation afterwards. The reader makes no other repair in the package. The repairs of the model (codes PS07xx) and of themes (PS08xx) run after these; the [code catalog](../reference/codes.md) has them.

## Reading the repairs

`Presentation.LoadReport.Repairs` holds one entry for each code and part, with the number of times it happened. Loading never changes the file itself.

```csharp
using var deck = Presentation.Load("damaged.pptx");
foreach (LoadRepair repair in deck.LoadReport.Repairs)
{
    Console.WriteLine($"{repair.Code} {repair.PartName}: {repair.Description}");
}
```

To refuse a damaged file, load it with `RepairPolicy.Strict`. The repairs that are marked "fails" below then throw a `CorruptDocumentException` with the same code. The others are reported as before, because the file has lost nothing that a reader needs.

```csharp
var options = new LoadOptions { Repair = RepairPolicy.Strict };
```

## The repairs

### Parts and their types

| Code | What sets it off | What PowerSharp does | With `Strict` |
|---|---|---|---|
| PS2101 | `[Content_Types].xml` gives no type for a part, neither by name nor by extension | Takes the type from the relationship that leads to the part, and from the extension when that says nothing. The part is loaded as usual | fails |
| PS2102 | The declared content type of a part does not fit the relationship that leads to it, for example a slide that is declared as a theme | Believes the relationship. The part is loaded as what the relationship says | fails |
| PS2105 | Two part names differ only in upper and lower case, which one package cannot have | Uses the part that comes first in the file and ignores the later one | fails |
| PS2113 | No relationship leads to a part, directly or through other parts | Does not load the part, and does not write it again | is reported |
| PS2118 | The file name extension, or the format that you asked for, and the type of the main part disagree, for example a macro-enabled presentation that is called `.pptx` | Believes the content. `Presentation.SourceFormat` is the format of the content | is reported |

### Content that cannot be read

| Code | What sets it off | What PowerSharp does | With `Strict` |
|---|---|---|---|
| PS2103 | A part other than the main part is not well-formed XML | Depends on the part, see the next table | fails |
| PS2108 | The root element of a part is not the one that its type asks for | Keeps the part as it is, without reading it into the model. When it is the main part, the file is not a presentation and the load fails, also without `Strict` | fails |
| PS2110 | An element or attribute is in a namespace that PowerSharp does not know, and the file does not say that it may be ignored | Keeps the content as it is and writes it again | fails |
| PS2111 | Alternate content (`mc:AlternateContent`) has no choice that PowerSharp understands, and no fallback | Keeps the block and writes it again. It gives no shapes in the model | is reported |

What PS2103 does with a part that is not well-formed:

| Part | Effect |
|---|---|
| Slide | The slide is dropped, with its notes and its comments. The other slides stay |
| Notes slide | The notes are dropped. The slide stays |
| Layout | The layout is dropped. The slides that used it get the first layout that is left in the same master |
| Master that no slide uses | The master is dropped |
| Master that a slide uses | The load fails, also without `Strict`, because nothing can take its place |
| Theme | The default theme takes its place, and the diagnostics have PS0801 too |
| Any other part | The bytes are kept and written again, and the model does not show them |

### Relationships

| Code | What sets it off | What PowerSharp does | With `Strict` |
|---|---|---|---|
| PS2104 | A relationship leads to a part that is not in the package | Drops the relationship. An element that needs it, such as a picture, is repaired by the part of the library that reads it | fails |
| PS2106 | Two relationships of one part have the same identifier | Keeps the first one | fails |
| PS2107 | The target of a relationship is not a valid address, or leads out of the package | Drops the relationship. Nothing outside the package is opened | fails |

### Slides, layouts and masters

| Code | What sets it off | What PowerSharp does | With `Strict` |
|---|---|---|---|
| PS2109 | A list of slides, masters or layouts names the same part twice | Keeps the first entry | fails |
| PS2119 | The presentation has a relationship to a slide that its slide list (`p:sldIdLst`) does not name | Ignores the slide: it is not loaded and not written | fails |
| PS2120 | A slide uses a layout that its master does not list | Adds the layout to that master, and the slide keeps it | fails |
| PS2121 | A master has no layouts | Adds the blank layout of the built-in template to it | fails |

### Settings

| Code | What sets it off | What PowerSharp does | With `Strict` |
|---|---|---|---|
| PS2114 | The part with the presentation properties, the view properties or the table styles is missing | Uses the default settings. There is one entry for each missing part | is reported |

See also [Reading and writing PPTX](pptx-io.md).
