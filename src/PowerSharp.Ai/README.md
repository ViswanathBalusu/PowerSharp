# PowerSharp.Ai

AI function tool set and model-powered features (deck generation, alt text, speaker notes, translation, review) built on `Microsoft.Extensions.AI` abstractions. You supply the chat client; PowerSharp contains no vendor-specific client.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M3; it follows chapter 38 (AI-first agent interface) and 39 (AI services and MCP) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Ai
```

## Sample

Planned API (arrives in milestone M3):

```csharp
using PowerSharp.Ai;

// tools is an IReadOnlyList<AIFunction> for any IChatClient that supports function calling.
var tools = PowerSharpTools.Create(new ToolsetOptions());
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
