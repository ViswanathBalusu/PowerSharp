# PowerSharp.Mcp

Model Context Protocol server library: host PowerSharp's tools in your own ASP.NET Core application. It needs the ASP.NET Core shared framework.

> **Status: pre-release.** The server works over standard input and output, over other streams and over HTTP. Chapter 39 (AI services and MCP) of the PowerSharp specification describes it.

## Install

```shell
dotnet add package PowerSharp.Mcp
```

## Standard input and output

<!-- snippet-context
using System.Net;
using Microsoft.Extensions.AI;
using PowerSharp.Mcp;
using PowerSharp.Ai;
static McpServerBuilder builder = null!;
static IChatClient chatClient = null!;
static PowerSharpMcpServer server = null!;
static HttpClient httpClient = null!;
static CancellationToken stop = default;
-->

```csharp
using PowerSharp.Mcp;

using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = [Environment.CurrentDirectory] });
await server.RunStdioAsync();
```

The server reads and writes files only below `AllowedRoots`; without a directory it has no file access. Files are not isolated: every user of the server sees all files below these directories, unless `RootsOfPrincipal` gives each one its own. It serves protocol revision 2026-07-28, and older clients after their handshake. The program must write nothing else to standard output.

## Build a host

`McpServerBuilder` puts the settings together and runs the server over one or both transports:

```csharp
await using McpServerHost host = new McpServerBuilder()
    .AllowDirectories(Path.GetFullPath("decks"))
    .UseLimits(new McpServerLimits { MaxOpenDecks = 4 })
    .UseHttp()
    .Build();
await host.RunAsync(stop);
```

`UseSessions` takes a session provider of your own, `UseApproval` an approval handler, and `UseModel` a model for tools that need one:

```csharp
builder.UseModel(new McpModelOptions { Client = chatClient, Redactor = new PatternRedactor() });
```

With a model there are the tools `generate_presentation`, `generate_alt_text`, `generate_notes`, `translate_presentation`, `summarize_presentation`, `review_presentation` and `ask_presentation`. What they read of a deck goes to that model. They can run as tasks, and they ask the person behind the client before they write over content or build a deck from the outline of the model.

## HTTP

```csharp
await using McpHttpHost http = await server.StartHttpAsync(new McpHttpOptions());
Console.Error.WriteLine(http.Address); // http://127.0.0.1:8931/mcp
```

Without `Authorization` the server listens only on the loopback address, where every program of the computer can use it. That holds only while nothing passes requests on: a proxy or tunnel on the same computer that sets the `Host` header to `127.0.0.1` or `localhost` opens such a server to everybody who reaches the proxy. Set `Authorization` whenever there is a proxy. For any other address, configure the authorization server whose tokens it accepts:

```csharp
var options = new McpHttpOptions
{
    Endpoint = new IPEndPoint(IPAddress.Any, 8931),
    AllowedHosts = ["slides.example.com"],
    TlsTerminatedByProxy = true, // or Certificate = ...
    Authorization = new McpAuthorizationOptions
    {
        Resource = new Uri("https://slides.example.com/mcp"),
        AuthorizationServers = [new Uri("https://login.example.com")],
        Validator = new JwtTokenValidator(new JwtTokenValidatorOptions
        {
            Issuer = "https://login.example.com",
            Audience = "https://slides.example.com/mcp",
            FetchKeys = async token => await httpClient.GetByteArrayAsync("https://login.example.com/jwks", token),
        }),
    },
};
```

The library opens no connection itself, so your program fetches the keys. Tokens must not travel in plain text, so an address other than loopback needs a `Certificate`, or `TlsTerminatedByProxy` when only a proxy with TLS can reach it. You can also map the endpoint into your own application with `MapPowerSharpMcp`. Each subject can run 16 calls and 16 subscriptions at a time (`MaxConcurrentCalls`, `MaxSubscriptions`), and gets status 429 for more. Tokens need the scopes `slides:read`, `slides:write` and `slides:export` for the tools of these groups. Each subject has its own decks.

## Approvals, progress and long calls

- Before a tool deletes or overwrites something, the server asks the person through the client when the client can show a form, and otherwise the `Approval` handler in `Tools`. Without either, a client on the same computer goes on without a question, because it is the one to ask, and a client that reaches the server from elsewhere is refused. A save over an existing file is refused in both cases unless `AllowOverwriteWithoutApproval` is set.
- A call with a progress token gets progress messages, and a cancelled call leaves the deck as it was.
- Clients that declare the Tasks extension get a task for `render_contact_sheet` and `build_from_outline`, and fetch the result later.
- `Audit` turns on a log of the changing calls, without text of the decks. It covers the tools that you add, and needs `Tools.UnexpectedError`, which hears of a line that could not be written.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
