# PowerSharp.Generators

Roslyn incremental source generator for typed templates. Build-time only: the package is a development dependency and adds nothing to your output.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for a later milestone (see the backlog); it follows chapter 40 (enhancements) and 01 (architecture) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Generators
```

The package is a development dependency: it is used while you build and is not added to the dependencies of your own package.

## Usage

The template attribute and the generated binding API are not specified yet. Once available, mark a template deck in your project and the generator emits a typed binding class.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
