# Connect an MCP client

`powersharp-mcp` is a Model Context Protocol server for presentations. A client on the same computer starts it as a program and speaks to it over standard input and output (`stdio`). Other clients reach it over HTTP. The [tool catalog](tool-catalog.md) lists what the server offers, and [container.md](container.md) shows how to run it in a container.

## What was tested

| Tested | How |
|---|---|
| Every JSON example on this page | `ClientDocumentationTests` checks the shape of each example, gives its arguments to the program and checks the settings files against [config.schema.json](../../schemas/mcp/config.schema.json) |
| The program over `stdio` and HTTP | `ProcessTests` starts it as a process, finds its tools, and makes, saves and exports a deck |

**Not tested:** the client applications themselves. The names and places of their settings files below were written from knowledge of these products, not checked by running them, and they change. If a client does not find the server, its own documentation decides.

## Install

```shell
dotnet tool install --global PowerSharp.Mcp.Tool
```

The package is not published yet. Until then, build the program from the source (`dotnet build src/PowerSharp.Mcp.Tool -c Release`), and use `dotnet` as the command with the path of `PowerSharp.Mcp.Tool.dll` as the first argument.

A client that was started from the desktop often does not know the search path of your shell. If it does not find `powersharp-mcp`, write the whole path of the program.

## Name the directories

`--allow-root` names a directory in which decks can be opened and saved. Give the directory with the decks, not your home directory. Without the option the server takes the directory in which the client starts it, and that is a different one for each client, so all examples name it. A relative path begins at that same directory.

## Claude Desktop

`claude_desktop_config.json`, which the developer settings of the application open:

```json client
{
  "mcpServers": {
    "powersharp": {
      "command": "powersharp-mcp",
      "args": ["--transport", "stdio", "--allow-root", "/path/to/decks"]
    }
  }
}
```

## Claude Code

`.mcp.json` in the directory of the project:

```json client
{
  "mcpServers": {
    "powersharp": {
      "type": "stdio",
      "command": "powersharp-mcp",
      "args": ["--allow-root", "./decks"]
    }
  }
}
```

## Cursor

`.cursor/mcp.json` in the project:

```json client
{
  "mcpServers": {
    "powersharp": {
      "command": "powersharp-mcp",
      "args": ["--allow-root", "/path/to/decks"]
    }
  }
}
```

## Visual Studio Code

`.vscode/mcp.json` in the workspace. The list is called `servers` here:

```json client
{
  "servers": {
    "powersharp": {
      "type": "stdio",
      "command": "powersharp-mcp",
      "args": ["--allow-root", "${workspaceFolder}/decks"]
    }
  }
}
```

## Over HTTP on this computer

Start the server yourself:

```shell
powersharp-mcp --transport http --allow-root ./decks
```

It listens on `http://127.0.0.1:8931/mcp`, and a client gets the address:

```json client
{
  "mcpServers": {
    "powersharp": {
      "type": "http",
      "url": "http://127.0.0.1:8931/mcp"
    }
  }
}
```

There is no authorization in this form: every program of the computer can use the server and the directories that it may use. Do not put a proxy or a tunnel in front of it.

## For other computers

An address that other computers can reach needs access tokens and TLS. The program does not start without them. Both are set in a file:

```json config
{
  "$schema": "https://schemas.powersharp.dev/mcp/config/1.0/config.schema.json",
  "transport": "http",
  "allowedRoots": ["decks"],
  "auditLog": "audit.jsonl",
  "limits": { "openDecks": 4, "fileBytes": 104857600 },
  "http": {
    "bind": "0.0.0.0",
    "port": 8931,
    "allowedHosts": ["slides.example.com"],
    "certificate": "server.pfx",
    "certificatePasswordFile": "certificate-password.txt",
    "authorization": {
      "resource": "https://slides.example.com:8931/mcp",
      "issuer": "https://login.example.com",
      "keysFile": "issuer-keys.json"
    }
  }
}
```

```shell
powersharp-mcp --config server.json
```

- Relative paths in the file begin at the directory of the file. Options of the command line go before the file, and the directories of the two add up.
- `keysFile` has the JSON Web Key Set of the issuer. The server opens no connection itself, so a job of yours has to fetch the keys and replace the file when they change. The server reads the file again when it is older than a minute.
- The password can also come from the variable `POWERSHARP_MCP_CERTIFICATE_PASSWORD`. There is no option for it, because every user of a computer can see command lines.
- Instead of a certificate, `"tlsTerminatedByProxy": true` says that a proxy with TLS is in front and that nobody else can reach the server.
- Tokens need the scopes `slides:read`, `slides:write` and `slides:export`. Each user has decks of their own in memory, but **all users see the same files** below the allowed directories.

## When something is deleted or replaced

Before a destructive call the server asks the person, if the client can show a question. `--approval` says what happens when it cannot:

| Mode | Client on this computer | Client on another computer |
|---|---|---|
| `ask` (default) | The call goes on, because the client is the one to ask | Refused |
| `allow` | Goes on | Goes on |
| `deny` | Refused | Refused |

A file that exists is replaced only after a question, or with `--allow-overwrite`.

## See the settings

```shell
powersharp-mcp --config server.json --print-config
```

This prints the settings that would be used and ends. `configuration` has the form of the file, and `weakened` lists each setting that protects less than it could. Passwords and keys are never printed.

## When it does not work

- The program writes its messages to standard error; clients show them in their log. Standard output has only messages of the protocol.
- Exit code 2 means that an option or a setting is wrong, 1 that the server could not start or stopped with an error.
- `powersharp-mcp --help` lists all options.
