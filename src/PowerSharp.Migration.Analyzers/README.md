# PowerSharp.Migration.Analyzers

Roslyn analyzers and code fixes for code migrating from Aspose.Slides to PowerSharp. Build-time only.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for a later milestone (see the backlog); it follows chapter 37 (compatibility facade and out-of-scope list) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Migration.Analyzers
```

The package is a development dependency: it is used while you build and is not added to the dependencies of your own package.

## Usage

Install the package and build: diagnostics appear on code that uses the compatibility facade or API without a PowerSharp equivalent, with code fixes where a mapping exists.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
