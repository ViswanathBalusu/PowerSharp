# PowerSharp.Graphics

The immutable display list that scene construction produces and every rendering backend and exporter consumes, with the path model, stroker, paints and effect descriptors.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M2; it follows chapter 03 (display list) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Graphics
```

## Usage

There is no standalone sample: a display list is produced by `PowerSharp.Rendering` for each slide and consumed by backends and exporters. Reference this package directly only when you write a backend.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
