# SVG and EMF export

`PowerSharp.Export.Svg` writes slides and shapes as SVG and as EMF (the Windows metafile format). For HTML, Markdown and GIF see the [HTML](html-export.md), [Markdown](markdown-export.md) and [GIF](gif-and-frames.md) guides.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Export.Svg;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
static Presentation presentation = null!;
static Shape shape = null!;
static Stream output = null!;
static string folder = null!;
-->

## One slide, one shape, a deck

```csharp
string svg = presentation.Slides[0].ToSvgString();
_ = presentation.Slides[0].SaveAsSvg(output);
_ = shape.SaveAsSvg(output);
_ = presentation.SaveAsSvg(new DirectoryExportOutput(folder), new SvgDeckOptions());
```

A deck export writes one file per slide; `SvgDeckOptions.Svg` has the options of each page. With `SvgResourceMode.External` images and linked fonts are files of their own, and with `SharedResources` (on by default) one that several pages use is stored once.

## Presets and profiles

| Preset | Text | Fonts | Effects | Use |
|---|---|---|---|---|
| `Default` | text elements | embedded WOFF2 subsets | SVG filters | browsers |
| `Simple` | text elements | those of the viewer | raster islands, hairlines of fixed width | editors and old viewers |
| `Wysiwyg` | outlines | none needed | raster islands | the same look everywhere |

`Profile` is SVG 1.1 (default) or SVG 2. A preset is an ordinary value: change it with `with`.

```csharp
SvgExportOptions options = SvgExportOptions.Simple with { Profile = SvgProfile.Svg2, CoordinateDecimals = 2 };
_ = presentation.Slides[0].SaveAsSvg(output, options);
```

## Text and fonts

`Text` is `Text` (searchable and selectable) or `Outlines` (paths). `Fonts` is `EmbedWoff2`, `EmbedWoff`, `Link` (files through `Resources`) or `SystemOnly`. With embedded fonts, only the glyphs that are used go into the file. A font that may not be embedded is not embedded: its text is written as outlines, so one file can have both kinds of text. With `SystemOnly` the look depends on the fonts of the viewer. PowerSharp follows the embedding permission of a font; which fonts you may use is a matter of their licenses.

## Effects

`Effects` is `Filters`, `RasterIslands` (the affected area becomes a picture at `RasterIslandDpi`) or `Drop`. A filter does not look the same in every viewer.

## Pictures and external resources

`DeleteCroppedAreas` (on by default) removes the hidden parts of cropped pictures from the file; with `false` they can be recovered. `SufficientResolution` reduces large pictures (220 DPI by default). `MetafilesAsImages` writes EMF and WMF pictures as PNG. `ResourceUrl` gives the address of each external file, for example that of a content delivery network. PowerSharp opens no network connection.

## Accessibility

`Accessibility` (on by default) writes titles, roles and labels from the deck, such as alternative text. A picture of a slide is still not a document that a screen reader reads well; export PDF with tags or HTML with its semantic layer for that.

## Callbacks and event attributes

A callback sees every shape while it is written and can add a class, data attributes or a label. With callbacks the pages of a deck are built one after another.

```csharp
var options = SvgExportOptions.Default with
{
    Callbacks = new SvgCallbacks(OnShape: static context => context.AddClass("shape")),
};
_ = presentation.Slides[0].SaveAsSvg(output, options);
```

`context.SetEventHandler(SvgEvent.OnClick, script)` sets an `onclick` and the other 18 events of SVG 1.1. Handlers are code that runs in the viewer. They are written only when `AllowEventAttributes` is `true`; otherwise they are dropped (`PS2910`). Never build a handler from text of a deck or of a user, because that is script injection, and do not open such a file where the script could reach data that is not yours.

## Shapes

A shape export writes the shape alone, sized to its visual bounds. `ShapeExport` sets `UseFrameSize` and `UseFrameRotation` to use the frame instead.

## EMF

```csharp
_ = presentation.Slides[0].SaveAsEmf(output, EmfExportOptions.Default with { Mode = EmfMode.Dual });
```

| `Mode` | Content |
|---|---|
| `Dual` (default) | EMF+ and classic GDI records; a program uses what it knows |
| `EmfPlusOnly` | smaller; programs without EMF+ show nothing |
| `GdiOnly` | classic records; transparency and gradients become pictures, edges are not smoothed |

`Text` is `Outlines` (default, same look everywhere) or `Glyphs` of system fonts, which need the same fonts where the file is shown. `ReferenceDpi` sets the resolution of the reference device and does not change the size.

## Samples

[SvgExport](../../samples/SvgExport/Program.cs) writes a deck with shared resources and a shape with a class callback, [EmfExport](../../samples/EmfExport/Program.cs) a dual EMF.
