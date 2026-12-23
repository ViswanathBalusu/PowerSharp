# PowerSharp.Mcp

Model Context Protocol server library: host PowerSharp's tools in your own ASP.NET Core application. It needs the ASP.NET Core shared framework.

> **Status: pre-release.** The server works over streams, such as standard input and output. HTTP hosting is planned; it follows chapter 39 (AI services and MCP) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Mcp
```

## Usage

```csharp
using PowerSharp.Mcp;

using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = [Environment.CurrentDirectory] });
await server.RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput());
```

The server reads and writes files only below `AllowedRoots`; without a directory it has no file access. It serves protocol revision 2026-07-28, and older clients after their handshake. The program must write nothing else to standard output.
## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
