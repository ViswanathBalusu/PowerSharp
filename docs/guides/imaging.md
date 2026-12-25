# Imaging

Decoding, encoding and interpreting pictures with `PowerSharp.Imaging`. The blocks below are one program; `photoPath` and `metafilePath` are files of your own.

<!-- snippet-context
using PowerSharp.Imaging;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using ImageFormat = PowerSharp.Primitives.Imaging.ImageFormat;
using VectorImage = PowerSharp.Imaging.VectorImage;
static string photoPath = null!;
static string metafilePath = null!;
static byte[] data = null!;
static RasterImage image = null!;
-->

## Decoding and encoding

`PowerSharp.Imaging` reads PNG, JPEG, GIF, BMP, TIFF, ICO and WebP with managed code. `RasterImage.Decode` finds the format from the first bytes, and `ImageSniffer` does only that. `Encode` takes the options of the output format. A JPEG has no transparency, so `Background` says what transparent pixels are flattened onto.

```csharp
byte[] data = File.ReadAllBytes(photoPath);
ImageFormat format = ImageSniffer.DetectFormat(data);
using var image = RasterImage.Decode(data);
using var jpeg = new MemoryStream();
image.Encode(jpeg, new JpegEncoderOptions(Quality: 85, Background: null));
```

`JpegEncoderOptions.Progressive` writes a file that shows a coarse picture first. `WebPEncoderOptions` is lossless by default; with `Lossless = false` it takes a `Quality`. `ApngWriter`, `GifWriter` and `TiffWriter` write the frames or pages of one file, and a TIFF file that would pass 4 GB becomes a BigTIFF file.

## Limits and diagnostics

The size that a header states is checked before any pixel is allocated. By default an image above a limit is decoded at a reduced size and `PS0510` is reported; with `LimitAction.Fail` it is refused with `PS1416` and `ResourceLimitExceededException`. Damaged data throws `ImageDecodeException` (`PS1402`). `ImageLimits.From` takes the limits of an operation. See the [limit reference](../reference/limits.md) and the [code catalog](../reference/codes.md).

```csharp
var sink = new CollectingDiagnosticsSink();
var options = new DecodeOptions { Limits = ImageLimits.Default with { MaxPixels = 1_000, Action = LimitAction.Fail }, Diagnostics = sink };
bool tooLarge = false;
try
{
    using var rejected = RasterImage.Decode(data, options);
}
catch (ResourceLimitExceededException)
{
    tooLarge = true;
}
```

## ICC profiles

A decoded image keeps its profile. `IccTransform.ToSrgb` converts colors of a profile to sRGB, for single colors (`ConvertColor`) or rows of pixels (`ConvertPixels`). It uses the lookup tables of a profile, so CMYK, CIELAB and multi-ink profiles work too, or else the matrix and tone curves of an RGB or gray profile. `IccProfile.TryParse` reads a profile of your own without throwing.

```csharp
IccProfile profile = image.Profile ?? IccProfile.Srgb;
var toSrgb = IccTransform.ToSrgb(profile);
byte[] pixel = [200, 100, 50, 255];
byte[] converted = new byte[4];
toSrgb.ConvertPixels(pixel, PixelFormat.Rgba32, converted, PixelFormat.Rgba32, pixelCount: 1);
```

## CCITT fax data, with the parameters of the PDF filter

`CcittFax.Decode` reads Group 3 and Group 4 data. The parameters have the names and meanings of the PDF `CCITTFaxDecode` filter: `K` below 0 is Group 4, 0 is one-dimensional Group 3, above 0 is mixed; `Columns`, `Rows`, `EndOfLine`, `EncodedByteAlign`, `EndOfBlock`, `BlackIs1` and `DamagedRowsBeforeError` follow.

```csharp
byte[] fax = [0xC0, 0x04, 0x00, 0x40];
Bitonal page = CcittFax.Decode(fax, new CcittFaxParameters(K: -1, Columns: 8, Rows: 2));
```

## Metafiles and SVG

A metafile (EMF, EMF+, WMF) or an SVG is interpreted to a `VectorImage`: a display list and its size in points, which the renderer draws at any resolution. Scripts, external resources and network access are never used.

```csharp
VectorImage drawing = MetafileInterpreter.Interpret(File.ReadAllBytes(metafilePath), new MetafileOptions());
var svg = SvgDocument.Load("<svg xmlns='http://www.w3.org/2000/svg' width='40' height='30'><rect width='20' height='30'/></svg>"u8, new SvgLoadOptions());
VectorImage shapes = svg.Interpret(new SvgInterpretOptions());
using RenderedImage rendered = new ManagedRasterBackend().Render(shapes.Content, new RasterOptions { Scale = 4 }, CancellationToken.None);
```

## Determinism

Decoded pixels are the same on every computer. Encoded bytes of PNG, TIFF and other Deflate output come from the zlib of the .NET runtime, which may differ between runtime versions and operating systems: the files are equal in content and may not be equal byte for byte. Compare pixels, not files, when the files come from different machines.
