# PowerSharp.Primitives

Shared types used by the other PowerSharp packages: lengths, geometry, colors, diagnostics, limits and the blob store. The other packages bring it in, so you rarely install it yourself.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- Lengths, angles and ratios with exact conversion between EMU, points, inches, millimeters and pixels.
- Points, sizes, rectangles and affine transforms; color specifications, color transforms and color spaces.
- Diagnostics with stable codes, resource limits, progress reports and resource resolvers.

## Install

```shell
dotnet add package PowerSharp.Primitives
```

To only convert a file from one format to another, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`.

## Sample

```csharp
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

Length width = Length.FromInches(13.333);
Length height = Length.FromMillimeters(190.5);
Console.WriteLine($"{width.Emu} x {height.Emu} EMU");

ColorSpec accent = ColorSpec.FromHex("#1F6FEB");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
