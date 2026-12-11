# PowerSharp.Mcp.Tool

The `powersharp-mcp` .NET tool: an MCP server that lets any MCP client create, read, edit, convert and render presentations.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M3; it follows chapter 39 (AI services and MCP) of the PowerSharp specification.

## Install

```shell
dotnet tool install --global PowerSharp.Mcp.Tool
```

## Sample

```shell
powersharp-mcp --transport stdio --allow-root ./decks
```

Planned command line (spec 39, FR-AIS-140); the options are not implemented yet.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
