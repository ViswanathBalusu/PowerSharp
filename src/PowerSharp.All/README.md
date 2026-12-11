# PowerSharp.All

Meta-package that references the PowerSharp library packages in one line: core, rendering, exporters, importers, conversion, AI tools and the agent host. It excludes `PowerSharp.Mcp`, `PowerSharp.Agents.AgUi` and `PowerSharp.Agents.A2A`, which need the ASP.NET Core shared framework.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M1; it follows chapter 02 (platform, build and packaging) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.All
```

## Usage

Reference the package and use the namespaces of the packages it brings in, for example `PowerSharp` and `PowerSharp.Conversion`.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
