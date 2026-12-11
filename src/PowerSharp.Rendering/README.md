# PowerSharp.Rendering

Scene construction, the managed rasterizer and the raster outputs, plus the export types shared by every exporter.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M2; it follows chapter 24 (scene construction) and 25 (raster backend) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Rendering
```

## Sample

Planned API (arrives in milestone M2):

```csharp
using PowerSharp;
using PowerSharp.Rendering;

using var presentation = Presentation.Load("deck.pptx");
using RenderedImage image = presentation.Slides[0].RenderToImage();
image.Save("slide1.png");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
