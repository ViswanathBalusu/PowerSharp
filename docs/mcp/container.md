# Run the MCP server in a container

A container adds a border around the server: it sees only the directory that you mount, and it needs no network for a client on the same computer.

## What was tested

**The image was not built and the container was not run.** No container engine was available when this page was written, and no CI job builds it yet. These parts were checked without one:

| Checked | How |
|---|---|
| The arguments and the settings file | `ClientDocumentationTests` gives them to the program |
| The program itself over `stdio` and HTTP | `ProcessTests`, outside a container |

Names and tags of the base images were not checked against the registry. Treat the recipe as a draft until a job builds it.

## The image

Save this as `Dockerfile` outside of the source or in a folder of your own, and build it with the root of the repository as the context:

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /source
COPY . .
RUN dotnet publish src/PowerSharp.Mcp.Tool -c Release -o /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /decks
COPY --from=build /app /app
USER $APP_UID
ENTRYPOINT ["dotnet", "/app/PowerSharp.Mcp.Tool.dll"]
```

```shell
docker build -f Dockerfile -t powersharp-mcp .
```

- The SDK of the first stage must satisfy `global.json`. The program targets .NET 10, so the second stage has the ASP.NET Core runtime of that version.
- For a release, name the base images by digest.
- The copy takes everything in the directory. Build from a clean checkout, or leave out local files with a `.dockerignore`.
- Text is measured and drawn with the fonts that the server finds. The image installs none, so add those of your decks if pictures and PDF files have to look the same.

## For a client on the same computer

The client starts the container and speaks to it over standard input and output. `-i` keeps the input open; `-t` must not be there, because a terminal changes the messages.

```json client
{
  "mcpServers": {
    "powersharp": {
      "command": "docker",
      "args": [
        "run", "-i", "--rm",
        "--network", "none",
        "--read-only", "--tmpfs", "/tmp",
        "--cap-drop", "ALL",
        "--security-opt", "no-new-privileges",
        "-v", "/path/to/decks:/decks",
        "powersharp-mcp",
        "--transport", "stdio", "--allow-root", "/decks"
      ]
    }
  }
}
```

The user of the image is not root and has to be allowed to write to the mounted directory. On Linux, `--user "$(id -u):$(id -g)"` takes yours.

## Over HTTP

Inside a container the loopback address is that of the container, so a published port reaches the server only when it listens on all addresses. That makes it a server for other computers, and it does not start without access tokens and TLS. There is no switch to turn this off. Mount the settings beside the decks, read-only:

```json config
{
  "transport": "http",
  "allowedRoots": ["/decks"],
  "http": {
    "bind": "0.0.0.0",
    "certificate": "server.pfx",
    "certificatePasswordFile": "certificate-password.txt",
    "authorization": {
      "resource": "https://slides.example.com/mcp",
      "issuer": "https://login.example.com",
      "keysFile": "issuer-keys.json"
    }
  }
}
```

```shell
docker run --rm --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges \
  -p 443:8931 -v /path/to/decks:/decks -v /path/to/settings:/settings:ro \
  powersharp-mcp --config /settings/server.json
```

[clients.md](clients.md) explains the settings. `docker stop` sends the signal that ends the server in order.
