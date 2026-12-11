# PowerSharp.Cli

The `powersharp` .NET tool: convert, inspect, render, validate, describe, apply operations to and lint presentations from the command line.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for a later milestone (see the backlog); it follows chapter 38 (AI-first agent interface) and 34 (convenience APIs) of the PowerSharp specification.

## Install

```shell
dotnet tool install --global PowerSharp.Cli
```

## Sample

```shell
powersharp convert deck.pptx deck.pdf
powersharp inspect deck.pptx
powersharp lint deck.pptx
```

Planned commands; they are not implemented yet and the final syntax is defined in the specification.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
