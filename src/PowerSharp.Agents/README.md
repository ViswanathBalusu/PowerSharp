# PowerSharp.Agents

The agent host: workspaces, threads, runs, interactions and the deck agent loop. Usable with constructors alone, without a dependency-injection container.

> **Status: pre-release.** Workspaces, threads and their stores work. Runs, interactions, the change feed and the shared state are planned for milestone M3; they follow chapter 41 (agent host and web app) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Agents
```

## Sample

```csharp
using PowerSharp.Agents;

using var stores = FileSystemStores.Open(dataRoot);
await using var host = new AgentHost(new AgentHostOptions
{
    ChatClientFactory = run => chatClient,
    WorkspaceStore = stores.Workspaces,
    ThreadStore = stores.Threads,
    ArtifactStore = stores.Artifacts,
});

// Make the principal from the authenticated request, never from what the client sent.
var principal = new Principal(subject);
WorkspaceInfo workspace = await host.Workspaces.CreateAsync(principal, "Plan");
await using Stream deck = await host.Workspaces.DownloadAsync(principal, workspace.Id);
```

Without stores the host keeps everything in memory. One process at a time can use a data root.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
