# PowerSharp.Agents

The agent host: workspaces, threads, runs, interactions and the deck agent loop. Usable with constructors alone, without a dependency-injection container.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M3; it follows chapter 41 (agent host and web app) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Agents
```

## Sample

Planned API (arrives in milestone M3):

```csharp
using PowerSharp.Agents;

await using var host = new AgentHost(new AgentHostOptions());
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
