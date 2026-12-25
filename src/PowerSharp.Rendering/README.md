# PowerSharp.Rendering

Draws slides as images with a managed rasterizer, and has the types that all exporters share.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- Render a slide, a shape or a paragraph as PNG, JPEG, BMP, GIF, TIFF or WebP, or as a thumbnail.
- Render all slides, or a multi-page TIFF, also as notes pages and handouts.
- Build the display list of a slide, and measure text, tables and charts as they are laid out.
- Text is drawn with the fonts that are installed or that you supply.

## Install

```shell
dotnet add package PowerSharp.Rendering
```

To only convert a file from one format to another, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`.

## Sample

```csharp
using PowerSharp;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

using var presentation = Presentation.Load("deck.pptx");
using RenderedImage image = presentation.Slides[0].RenderToImage(new RasterOptions { Width = 1280 });
image.Save("slide1.png");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
