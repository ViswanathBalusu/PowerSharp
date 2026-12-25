# PowerSharp.Mcp.Tool

The `powersharp-mcp` .NET tool: an MCP server that lets any MCP client create, read, edit, convert and render presentations.

> **Status: pre-release.** The program works over standard input and output and over HTTP. It is a program only: to host the server in your own application, use the package `PowerSharp.Mcp`.

## Install

```shell
dotnet tool install --global PowerSharp.Mcp.Tool
```

## Use

```shell
powersharp-mcp --transport stdio --allow-root ./decks
```

An MCP client starts the program with such a command. The server opens and saves decks only below the directories of `--allow-root`; without the option it is the current directory. The root of a file system is refused.

```shell
powersharp-mcp --transport http --allow-root ./decks
```

This serves `http://127.0.0.1:8931/mcp`, for every program of this computer. An address that other computers can reach needs access tokens and TLS, which are set in the file of `--config`.

| Option | Meaning |
|---|---|
| `--transport`, `--bind`, `--port` | How clients reach the server |
| `--allow-root` | A directory for decks; can be given several times |
| `--config` | A JSON file with settings; the command line goes before it |
| `--limits`, `--max-open-decks`, `--max-file-size`, `--max-render-pixels`, `--max-result-tokens`, `--call-timeout`, `--idle-timeout` | Limits |
| `--approval`, `--allow-overwrite` | What happens to destructive calls when nobody can be asked |
| `--audit-log` | A line for each call that changes a deck or writes a file, without content of decks |
| `--print-config` | Prints the settings that would be used, with those that protect less than they could. Passwords and keys are never printed |

`--help` lists all options with their defaults. The pages `docs/mcp/clients.md` and `docs/mcp/container.md` of the repository show the settings of MCP clients and a container.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
