# PowerSharp.Imaging

Raster codecs, metafile and SVG interpreters, image processing and color management, in managed code.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- Decode PNG, JPEG, GIF, BMP, TIFF, ICO and WebP.
- Encode PNG, JPEG, GIF, BMP, TIFF and WebP.
- Interpret EMF, WMF and SVG as vector drawings.
- Resize images, apply picture effects and convert colors with ICC profiles.

## Install

```shell
dotnet add package PowerSharp.Imaging
```

To only convert a file from one format to another, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`.

## Sample

```csharp
using PowerSharp.Imaging;

using RasterImage image = RasterImage.Decode(File.ReadAllBytes("photo.png"));
Console.WriteLine($"{image.Width} x {image.Height}");

using var jpeg = File.Create("photo.jpg");
image.Encode(jpeg, new JpegEncoderOptions(Quality: 85, Background: null));
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
