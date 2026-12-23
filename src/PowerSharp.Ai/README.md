# PowerSharp.Ai

AI function tool set and model-powered features (deck generation, alt text, speaker notes, translation, review) built on `Microsoft.Extensions.AI` abstractions. You supply the chat client; PowerSharp contains no vendor-specific client.

> **Status: pre-release.** The tool functions and the sessions are here. The features that need a model of your own (deck generation, alt text, notes, translation, review) are planned; they follow chapter 39 (AI services and MCP) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Ai
```

## Sample

```csharp
using Microsoft.Extensions.AI;
using PowerSharp.Ai;

using var session = new PresentationSession();
await session.CreateAsync("Plan");

// The tools are AIFunction objects for any IChatClient that supports function calling.
var options = new ChatOptions { Tools = [.. PowerSharpTools.Create(new ToolsetOptions { Session = session })] };
```

A session holds the open decks. `ToolsetOptions.Approval` asks for approval before a change that takes something away.
## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
