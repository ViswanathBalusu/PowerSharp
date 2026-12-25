# PowerSharp.Graphics

The display list of PowerSharp: an immutable list of drawing commands for one page, with paths, strokes, paints and effects. Rendering backends and exporters read it.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- Build and measure paths, stroke and dash them, and combine them.
- Record a display list with `DisplayListBuilder`, and write and read it as text or binary.
- Plan what a backend that lacks a feature draws instead.
- It does not draw pixels. `PowerSharp.Rendering` does, and it makes the display list of a slide.

## Install

```shell
dotnet add package PowerSharp.Graphics
```

Install this package directly when you write a backend or an exporter.

To only convert a file from one format to another, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`.

## Sample

```csharp
using System.Numerics;
using PowerSharp.Graphics.Paths;

var triangle = new PathBuilder()
    .MoveTo(new Vector2(0, 0))
    .LineTo(new Vector2(100, 0))
    .LineTo(new Vector2(50, 80))
    .Close()
    .ToPath();
Console.WriteLine(PathBounds.Compute(triangle));
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
