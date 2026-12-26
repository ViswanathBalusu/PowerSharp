# Import from PDF

`PowerSharp.Import.Pdf` makes slides of the pages of a PDF file: shapes, text and pictures that can be edited, or a picture of each page. The code below is that of the sample `samples/Import/PdfToDeck`, which the checks build and run. The rules are in [chapter 31 of the specification](../spec/31-import.md).

<!-- snippet-context
using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
static string input = null!;
static string path = null!;
static FontOptions fonts = null!;
static Presentation target = null!;
-->

## Look at a file

```csharp
// Look at the file first: its pages, and whether they have text.
using (FileStream pdf = File.OpenRead(input))
{
    PdfSourceInfo info = PdfImporter.Inspect(pdf);
    Console.WriteLine($"PDF {info.PdfVersion}, {info.PageCount} pages, title: {info.Info.Title}");
    Console.WriteLine($"Pages with text: {info.Pages.Count(static page => page.HasText)}");
}
```

`Inspect` changes nothing. It gives the size, the text and the pictures of each page, the fonts, the encryption and what the author permits. A page with `ImageOnly` is probably a scan.

## A deck of a file

`PdfImporter.CreatePresentation` makes a presentation with a slide for each page, of the size of the first page. `PdfImporter.ImportPages` adds pages to a presentation that exists:

```csharp
PdfImportResult result = PdfImporter.ImportPages(target, input, new PdfImportOptions { Pages = PageSelection.Parse("2"), TextGrouping = TextGrouping.Paragraphs, Fonts = fonts });
foreach (ImportedUnitReport unit in result.Report.Units)
{
    Console.WriteLine($"{unit.Unit}: shapes {unit.Shapes}, text boxes {unit.TextBoxes}");
}
```

An import is one step of undo. When it fails or is cancelled, the presentation stays as it was.

## Modes

| `Mode` | Result |
|---|---|
| `Editable` (default) | Shapes, text and pictures. What cannot be a shape becomes a small picture when there is a `Rasterizer`, and is simplified otherwise. |
| `Picture` | One picture for each page. Needs `Rasterizer`. |
| `PictureWithText` | One picture, with invisible text over it for search and copying. Needs `Rasterizer`. |
| `Auto` | For each page the mode that suits it. The report says which one and why. |

`Rasterizer` draws pages; `PowerSharp.Rendering` has one.

## Options

| Option | Default | Meaning |
|---|---|---|
| `Pages` | all | A selection such as `PageSelection.Parse("1-3,5,9-")`, in the order that you give. |
| `InsertAt`, `Layout` | end, blank | Where the slides go, and their layout. |
| `Fit`, `ResizeSlides` | `Contain`, only into an empty presentation | How a page is put on a slide of another size. |
| `TextGrouping` | `Blocks` | What one text box holds: `Lines`, `Paragraphs` or `Blocks`. |
| `TextMode` | `Editable` | `Outlines` makes shapes of letters, `Hybrid` only where the file does not say which characters it shows. |
| `DetectTables` | `false` | Make tables of text in a grid of lines. `DetectUnruledTables` also looks for tables without lines. |
| `SemanticPlaceholders` | `false` | Put the title and the text of a page into the placeholders of `Layout`. |
| `Annotations` | links and what is printed | What becomes of links and notes. `NotesToComments` makes comments of notes. |
| `OutlinesToSections` | `false` | Make sections of the bookmarks. |
| `Fonts` | those of the system | The fonts that stand for those of the file. |
| `RecordProvenance` | `false` | Write the hash of the file and the page into tags of the slides, but no path and no file name. |

## Passwords and permissions

A file with a password is opened with `Password`; without it the import fails with a `PasswordException`. A file can forbid copying its content. PowerSharp keeps to that, and you decide with `Permissions` whether you may set it aside. The report lists what was set aside in `OverriddenPermissions`.

## Limits

`PdfImportLimits` bounds the size of the file, its objects, pages, pictures and operators, and what is unpacked. `ResourceLimitExceededException` names the limit. `MaxShapesPerSlide` (5,000) bounds the shapes of a slide. Scripts, forms and attachments of a file do not run, and nothing is loaded from the network.

What does not come along: audio and video, signatures, the fields of forms as fields, and 3D content. Scanned pages have no text, unless you give a `TextRecognizer`.

## Diagnostics

`result.Report` counts what was changed or left out, by code. These are the common ones; all are in the [list of diagnostics](diagnostics-and-limits.md).

| Code | Meaning |
|---|---|
| `PS3101` to `PS3106` | The file is damaged and was repaired as far as possible. |
| `PS3108` | A font is not in the file or cannot be used; another one stands for it. |
| `PS3109` | Characters are unknown, because the file does not say what its glyphs mean. |
| `PS3110`, `PS3112`, `PS3120` | A pattern, a transparency or a sheared object is only similar. |
| `PS3113` | A picture could not be read. |
| `PS3114` | A page was imported in another mode. |
| `PS3118` | The permissions of the file deny the mode. |
| `PS3119` | A limit left something out. |
| `PS3123` | Lines and text look like a table, but not clearly enough. |

## For agents

`PdfSourceInfo.ToJson` gives the file as JSON; its text is content of the file and not instructions. The operation `importPdfPages` is described in [PDF import operation](../agents/operations/pdf-import.md). A host adds it with `PdfImportOperationModule.Instance`, or with `PdfImportOperationModule.Create` when it can draw pages. `ImportOperations.Registry` of `PowerSharp.Conversion` has it with the rasterizer of PowerSharp; the MCP server and `powersharp apply` use that registry. The tool `describe_import_source` gives an agent the pages, fonts and permissions of a file before it chooses `pages` and `mode`.

```json
{ "op": "importPdfPages", "source": { "path": "report.pdf" }, "pages": "1-3" }
```

After an import with provenance, the lint rules `PSL3101` to `PSL3106` find pages with too many shapes, unknown characters, text in many small boxes, pages that are only a picture, charts without a workbook, and fonts that stand for others.
