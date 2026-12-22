# PowerSharp.Rendering.Native

Bindings to the optional Rust rendering core. When no native build exists for a platform, PowerSharp uses the managed rasterizer instead.

> **Status: pre-release.** This package contains the loading options and the status of the native core; the raster backend that uses the core is not available yet. It follows chapter 26 (native core) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Rendering.Native
```

## Usage

Add this package to a project that already uses `PowerSharp.Rendering`; the native backend is then selected through the raster options. There is no code to write beyond that option.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
