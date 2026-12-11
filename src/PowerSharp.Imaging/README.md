# PowerSharp.Imaging

Raster codecs, metafile and SVG interpreters, image processing and color management.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M2; it follows chapter 14 (pictures and imaging) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Imaging
```

## Sample

Planned API (arrives in milestone M2):

```csharp
using PowerSharp.Imaging;

using RasterImage image = RasterImage.Decode(File.ReadAllBytes("photo.png"));
Console.WriteLine($"{image.Width} x {image.Height}");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
