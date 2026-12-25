# Raster output

Drawing slides to PNG, JPEG, BMP, GIF, TIFF and WebP with `PowerSharp.Rendering`. The blocks below are one program; `presentation` is a loaded deck and `folder` a folder that you choose. A sample that builds and runs, `samples/PowerSharp.Samples.RasterOutput`, writes PNG thumbnails, a fax TIFF, a 1-bit BMP and a GIF.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
static Presentation presentation = null!;
static Slide slide = null!;
static RenderedImage atWidth = null!;
static string folder = null!;
-->

## Size

The size in pixels is decided in this order:

1. `Width` and `Height`: the slide is fitted inside them, or stretched to them when `PreserveAspectRatio` is `false`.
2. `Width` or `Height` alone: the other side follows the shape of the slide.
3. `Scale`, in pixels for each point.
4. `Dpi`, 96 when nothing is set; a point is 1/72 inch.

`MaxLongEdge` then caps the result of any of them. The examples are for a 16:9 slide of 960 by 540 points and give 1280 x 720, 1920 x 1080, 320 x 180, 300 x 169, 300 x 300 and 1000 x 563 pixels.

```csharp
Slide slide = presentation.Slides[0];
using RenderedImage atDpi = slide.RenderToImage();
using RenderedImage atScale = slide.RenderToImage(new RasterOptions { Scale = 2 });
using RenderedImage atWidth = slide.RenderToImage(new RasterOptions { Width = 320 });
using RenderedImage fitted = slide.RenderToImage(new RasterOptions { Width = 300, Height = 300 });
using RenderedImage stretched = slide.RenderToImage(new RasterOptions { Width = 300, Height = 300, PreserveAspectRatio = false });
using RenderedImage capped = slide.RenderToImage(new RasterOptions { Scale = 2, MaxLongEdge = 1000 });
```

## Background

`Page` draws the background of the slide. `Transparent` draws the content only. `Color` fills `BackgroundColor` first. A format or pixel format without alpha is flattened onto the background color, white by default.

```csharp
using RenderedImage page = slide.RenderToImage(new RasterOptions { Background = RasterBackground.Page });
using RenderedImage clear = slide.RenderToImage(new RasterOptions { Background = RasterBackground.Transparent });
using RenderedImage tinted = slide.RenderToImage(new RasterOptions { Background = RasterBackground.Color, BackgroundColor = new ColorF(1f, 0.95f, 0.8f, 1f) });
```

## Pixel formats and black and white

```csharp
using RenderedImage gray = slide.RenderToImage(new RasterOptions { PixelFormat = RasterPixelFormat.Gray8 });
using RenderedImage indexed = slide.RenderToImage(new RasterOptions { PixelFormat = RasterPixelFormat.Indexed8, IndexedDither = DitherKind.Bayer8x8 });
using RenderedImage fax = slide.RenderToImage(new RasterOptions { PixelFormat = RasterPixelFormat.Indexed1, BlackWhite = BlackWhiteConversion.Otsu });
```

| `PixelFormat` | Meaning | Sample |
|---|---|---|
| `Rgba32` | 8 bits for each of red, green, blue and alpha (the default) | ![Rgba32](images/raster/pixels-Rgba32.png) |
| `Rgb24` | color without alpha | ![Rgb24](images/raster/pixels-Rgb24.png) |
| `Gray8` | 256 grays | ![Gray8](images/raster/pixels-Gray8.png) |
| `Indexed8` | a palette of 256 colors, dithered as `IndexedDither` says | ![Indexed8](images/raster/pixels-Indexed8.png) |
| `Indexed4` | a palette of 16 colors | ![Indexed4](images/raster/pixels-Indexed4.png) |
| `Indexed1` | black and white, converted as `BlackWhite` says | ![Indexed1](images/raster/pixels-Indexed1.png) |

| `BlackWhite` | Meaning | Sample |
|---|---|---|
| `Auto` | a 50 % threshold for line art and text, error diffusion otherwise | ![Auto](images/raster/black-white-Auto.png) |
| `Threshold25` | white from a luminance of 25 % | ![Threshold25](images/raster/black-white-Threshold25.png) |
| `Threshold50` | white from 50 % | ![Threshold50](images/raster/black-white-Threshold50.png) |
| `Threshold75` | white from 75 % | ![Threshold75](images/raster/black-white-Threshold75.png) |
| `Otsu` | the threshold is computed from the histogram | ![Otsu](images/raster/black-white-Otsu.png) |
| `OrderedDither` | an 8 x 8 Bayer matrix | ![OrderedDither](images/raster/black-white-OrderedDither.png) |
| `FloydSteinberg` | error diffusion | ![FloydSteinberg](images/raster/black-white-FloydSteinberg.png) |

## File formats and metadata

| Format | Pixel formats that it holds | Metadata |
|---|---|---|
| PNG | all | sRGB chunk and resolution; no time or text |
| JPEG | `Gray8`, `Rgb24` | JFIF resolution; 4:4:4 from quality 90, 4:2:0 below |
| BMP | `Indexed1`, `Indexed4`, `Indexed8`, `Rgb24`, `Rgba32` | resolution |
| GIF | indexed, with one transparent entry when needed | one global palette, no loop |
| TIFF | all | resolution, page numbers, page names, `Software` |
| WebP | `Rgb24`, `Rgba32` | none: no EXIF, XMP or color profile |

A pixel format that the file format does not hold is replaced by the nearest one and `PS2508` is reported. `JpegQuality` and `PngCompression` go to the encoders. No output holds a time or a computer name, so the same input gives the same pixels. 

WebP is lossless unless you set `JpegQuality` below 100, also when the value is 90, the default of JPEG. A lossy WebP file is smaller and does not keep every pixel; its transparency is kept without loss. Lossless as the default is the current choice of the project; [spec 25](../spec/25-raster-backend.md) lists it as open question 10, so it can change.

```csharp
atWidth.Save(Path.Combine(folder, "slide.png"));
ReadOnlyMemory<byte> jpeg = atWidth.Encode(RasterFormat.Jpeg);
using var bmp = new FileStream(Path.Combine(folder, "slide.bmp"), FileMode.Create);
atWidth.Save(bmp, RasterFormat.Bmp);
atWidth.Save(Path.Combine(folder, "slide.webp"));
using RenderedImage small = slide.RenderToImage(new RasterOptions { Format = RasterFormat.WebP, JpegQuality = 80 });
ReadOnlyMemory<byte> lossy = small.Encode();
```

## One file for each slide

`SaveAsImages` asks for a stream for every slide and writes the slides in order. `MaxDegreeOfParallelism` pages are built and drawn at a time.
The streams belong to the caller: close each one when the next is asked for, and the last one after the call.

```csharp
FileStream? file = null;
presentation.SaveAsImages(
    page =>
    {
        file?.Dispose();
        return file = File.Create(Path.Combine(folder, $"slide{page.Index + 1}.png"));
    },
    new RasterOptions { Width = 640 },
    new RenderOptions { MaxDegreeOfParallelism = 4 });
file?.Dispose();
```

## Multi-page TIFF

`SaveAsTiff` writes one TIFF page for each slide, notes page or handout page, according to `Render.PageLayout`. `Compression` is one of `Default` (CCITT Group 4 for `Indexed1`, LZW otherwise), `None`, `PackBits`, `Lzw`, `Deflate`, `CcittRle`, `CcittGroup3` and `CcittGroup4`. A CCITT compression with another pixel format than `Indexed1` converts the page and reports `PS2507`. `WritePageNames` stores the slide titles.

```csharp
using FileStream tiff = File.Create(Path.Combine(folder, "deck.tif"));
presentation.SaveAsTiff(tiff, new TiffOptions { Compression = TiffOutputCompression.CcittGroup4, PixelFormat = RasterPixelFormat.Indexed1 });
using var notes = new MemoryStream();
presentation.SaveAsTiff(notes, new TiffOptions { Render = new RenderOptions { PageLayout = new NotesPageLayout() } });
using var handouts = new MemoryStream();
presentation.SaveAsTiff(handouts, new TiffOptions { Render = new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.FourHorizontal } } });
```

## Backend and diagnostics

The managed backend draws everywhere and is what `Auto` uses unless you pass a native backend factory in `BackendOptions.Backends` (`RasterBackendRegistry.WithNative`). `Managed` never uses native code. Nothing is loaded by reflection or static state.

```csharp
var sink = new CollectingDiagnosticsSink();
using RenderedImage managed = slide.RenderToImage(new RasterOptions
{
    Backend = RasterBackendKind.Managed,
    PixelFormat = RasterPixelFormat.Rgb24,
    BackendOptions = RasterBackendOptions.Default with { Diagnostics = sink },
});
```

| Code | Severity | Meaning |
|---|---|---|
| `PS2501` | warning | the requested size is above a limit and was scaled down |
| `PS2502` | warning | a layer or effect limit was reached; the layer was flattened or the radius clamped |
| `PS2503` | warning | geometry that is not finite was skipped |
| `PS2504` | warning | an image could not be decoded; a placeholder was drawn |
| `PS2505` | info | transparency was flattened for an output without alpha |
| `PS2507` | info | a page was converted to 1 bit for a CCITT compression |
| `PS2508` | info | the file format does not hold the pixel format; another one was used |

There is no `PS2506`. See the [code catalog](../reference/codes.md).

## Moving from other TIFF and pixel-format APIs

From the coverage matrix of [spec 25 section 11](../spec/25-raster-backend.md#11-feature-coverage-matrix).

| Before | PowerSharp |
|---|---|
| `Export.ITiffOptions`, `Export.TiffOptions` | `TiffOptions` with `SaveAsTiff`: size and DPI in `Raster`; hidden slides, page layout and ink in `Render`; `BwConversionMode` is `BlackWhite` |
| `Export.ImagePixelFormat` | `RasterPixelFormat`: 1, 4 and 8 bits indexed, 24 bits RGB and 32 bits ARGB map one to one; `Gray8` is new |
| `Export.TiffCompressionTypes` | `TiffOutputCompression`: `Default`, `None`, `CCITT3`, `CCITT4` and `LZW` map one to one, `RLE` is `CcittRle`; `PackBits` and `Deflate` are new |
