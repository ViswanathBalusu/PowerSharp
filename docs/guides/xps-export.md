# XPS export

Writing presentations as XPS packages with `PowerSharp.Export.Xps`. The blocks below are one program; `presentation` is a loaded deck and `folder` a folder that you choose.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Export.Xps;
using PowerSharp.Rendering;
static Presentation presentation = null!;
static string folder = null!;
-->

## Variants

| Variant | Extension | Read by |
|---|---|---|
| `XpsVariant.MsXps` (default) | `.xps` | The .NET WPF `XpsDocument` API, the Windows XPS print path, most printer drivers |
| `XpsVariant.OpenXps` | `.oxps` | The Windows XPS Viewer from Windows 8, MuPDF; not WPF |

Both have the same markup in different namespaces. The path overload takes the variant from the extension. An extension that contradicts an explicit variant is reported with `PS2806`.

```csharp
XpsExportResult result = presentation.SaveAsXps(Path.Combine(folder, "deck.xps"));
_ = presentation.SaveAsXps(Path.Combine(folder, "deck.oxps"));
```

## Options

```csharp
var options = new XpsExportOptions
{
    Variant = XpsVariant.OpenXps,
    Layout = new NotesPageLayout(),
    DocumentOutline = true,
    Thumbnail = null,
};
using var output = new MemoryStream();
_ = presentation.SaveAsXps(output, options);
```

`Pages` selects slides, `Layout` chooses slide, notes or handout pages, `DocumentOutline` writes the outline of sections and slides, `Thumbnail` the picture of the first page, `CoreProperties` the document properties and `ReuseSharedContent` stores content that repeats, such as the background of a master, once.

## Links

Hyperlinks are transparent shapes above the page. Links to slides and the actions "next", "previous", "first" and "last slide" lead to the page that shows the slide. Links to scripts, to `data:` URIs and to relative addresses are dropped (`PS2804`); the end of the show and slides that are not exported have no target (`PS2805`).

## What is rasterized

XPS has no blend modes, soft edges, shadows with blur, shape gradients or luminosity masks of more than one gradient. Such content is drawn as a picture at `Images.RasterIslandDpi`, only where it is needed; `result.Statistics.RasterIslands` counts the pictures and diagnostics say why (`PS2802`, `PS2807`, `PS2808`). A luminosity mask of one linear or radial gradient stays vector.

XPS has no structure tags, so an XPS file is not an accessible format; export PDF with tags for that.

## Diagnostics

`result.Summary.Diagnostics` lists what the export changed or left out. The codes from `PS2801` to `PS2811` are in the [code catalog](../reference/codes.md).
