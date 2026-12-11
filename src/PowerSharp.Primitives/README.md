# PowerSharp.Primitives

Shared value types used by every other PowerSharp package: lengths in EMU, geometry, colors, diagnostics, limits and the blob store.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M1; it follows chapter 04 (core primitives) and 05 (diagnostics and limits) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Primitives
```

## Sample

Planned API (arrives in milestone M1):

```csharp
using PowerSharp.Primitives;

Length width = Length.FromInches(13.333);
Length height = Length.FromMillimeters(190.5);
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
