# PowerSharp.Agents

The agent host: workspaces, threads, runs, interactions and the deck agent loop. Usable with constructors alone, without a dependency-injection container.

> **Status: pre-release.** Workspaces, threads, their stores, the shared state, the stream of changes and runs of the deck agent work. Interactions, with which a run asks a person, are planned for milestone M3; until then a run refuses each change that needs an approval. They follow chapter 41 (agent host and web app) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Agents
```

## Sample

<!-- snippet-context
using Microsoft.Extensions.AI;
static string dataRoot = null!;
static string subject = null!;
static IChatClient chatClient = null!;
static PowerSharp.Agents.AgentHost host = null!;
static PowerSharp.Agents.Principal principal = null!;
static PowerSharp.Agents.WorkspaceInfo workspace = null!;
static CancellationToken cancellationToken = default;
-->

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

Every front end shows the same state, and follows it from there:

```csharp
AgentUiState state = await host.GetStateAsync(principal, workspace.Id);
await foreach (WorkspaceEvent item in host.WatchAsync(principal, workspace.Id, state.Seq, cancellationToken))
{
    // A WorkspaceReset has the whole state. A WorkspaceUpdate has a JSON Patch (RFC 6902) or, when that is smaller, the whole state,
    // and the change of the deck with its origin.
}
```

The stream ends when the reader falls too far behind; call `WatchAsync` again with the last `Sequence`. `host.GetSessionProvider(ChangeChannel.Mcp)` serves the same workspaces to an MCP server, and `host.GetApprovalHandler(ChangeChannel.Mcp)` puts its changes under the approval policy of the host.

`AgentHostOptions.Disclosure` takes an `IAiDisclosureHook` that is told of every change a run makes, before it is saved.

A front end that does not know the questions of the host can show them with any renderer of A2UI 1.0: `A2uiSurface.OfInteraction(interaction)` makes the form, and `A2uiSurface.ReadAction(message, interactions)` makes the answer of what the renderer sends back.

A run lets the model work on the deck of one workspace:

```csharp
ThreadInfo thread = await host.Threads.CreateAsync(principal, workspace.Id);
await foreach (AgentEvent item in host.StartRunAsync(
    new RunRequest(principal, workspace.Id, thread.Id, [new TextInput("Make the titles shorter.")]), cancellationToken))
{
    // Text, tool calls and changes of the state, in one order. The last event is RunFinished or RunFailed.
}
```

One run at a time works on a workspace. `AttachAsync` follows a run again after a connection was lost, and `CancelRunAsync` ends one; the batches that it has applied stay and can be undone. `RunBudget` limits the calls, the tokens and the time of a run, `ApprovalPolicy` what it may change on its own. Why a model failed is told to `RunFailure` only, because the message of an exception can hold a key or an address.

Without stores the host keeps everything in memory. One process at a time can use a data root.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
