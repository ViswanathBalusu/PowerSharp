# 41. Agent host, protocol adapters and web app

Status: Draft 0.1 · Area code: AGT · Epic: [E41](../backlog/E41-agent-host-web-app.md) · Depends on: [38](38-ai-agent-interface.md), [39](39-ai-services-mcp.md), [25](25-raster-backend.md), [27](27-pdf-export.md), [35](35-nfr-performance.md)

## 1. Scope

The product on top of the library: a web application in which a person creates and changes decks together with an agent, and the server-side layer that makes the same deck agent reachable through the open agent protocols ([ADR-0010](adr/0010-agent-host-and-web-app.md)).

In scope:

| Deliverable | Kind | What it is | Pri | MS |
|---|---|---|---|---|
| `PowerSharp.Agents` | Library, layer L6 | The agent host: principals, workspaces (an open deck with its history), threads, runs, interactions (approvals, outline review, questions), shared state, the change feed, canvas services, artifacts, stores, the deck agent loop on a caller-supplied `IChatClient`, and the A2UI surface generators | P0 | M3 (A2UI at M6) |
| `PowerSharp.Agents.AgUi` | Library, layer L6 | AG-UI 1.0 server adapter: the protocol between the deck agent and an application a person uses | P0 | M3 |
| `PowerSharp.Agents.A2A` | Library, layer L6 | A2A 1.0 server adapter: other agents hand the deck agent a task and get a deck back | P1 | M6 |
| `apps/agent-server` | Application | ASP.NET Core host for the adapters, the MCP endpoint of [39](39-ai-services-mcp.md), a REST API and the web app's files | P0 | M3 |
| `apps/web` | Application | The web app: Svelte 5, TypeScript and Vite, built to static files | P0 | M3 (quick edits, lint panel and versions at M6) |
| Deck viewer document | Generated file embedded in `PowerSharp.Mcp` | The MCP Apps view of [39](39-ai-services-mcp.md) §7.4, built from an entry of `apps/web` (section 6.9) | P1 | M6 |

Out of scope:

- A full manual editor that replaces PowerPoint, and a slide show player ([00](00-overview.md) §3). The web app is an agent workspace: chat, a canvas to look at and point into, approvals, quick edits that are single operations, and downloads.
- Simultaneous editing by several people with merged cursors (operational transforms or CRDTs). One principal owns a workspace; concurrent changes are serialized and guarded by versions.
- Multi-tenant hosting, billing, user management and horizontal scale-out. The agent server is one instance per data root (D-111).
- A bundled model, a vendor SDK or a default model endpoint. The deployer supplies the model (D-110).
- User interface written by a model. Every surface a person approves is built by PowerSharp code (section 4.10).
- PowerSharp acting as a client of other agents or tool servers (an A2A client or an MCP client). A host can add such tools to a run as its own `AIFunction`s (FR-AGT-110).
- The A2A gRPC binding, push notifications, Agent Card signing and the extended Agent Card; the AG-UI protobuf binding; WebMCP.
- New deck capabilities. This chapter adds no operation, no `DeckView` field and no lint rule; everything it does to a deck goes through [38](38-ai-agent-interface.md) (section 12).

## 2. Normative references

- AG-UI protocol specification 1.0 (docs.ag-ui.com/spec/1.0): run input, the HTTP and server-sent-events transport, event types and ordering, run outcomes, interrupts and resume, state and activity events.
- Agent2Agent (A2A) protocol specification 1.0 (a2a-protocol.org): operations, the HTTP+JSON and JSON-RPC bindings, the Agent Card, task states, parts and artifacts, service parameters and errors (§3, §4, §5).
- A2UI specification 1.0 (a2ui.org/specification/v1.0-a2ui): messages, the basic catalog, data binding, and the A2A extension `https://a2ui.org/a2a-extension/a2ui/v1.0`.
- Model Context Protocol revision 2026-07-28 and MCP Apps 2026-01-26, through [39](39-ai-services-mcp.md).
- RFC 8259 (JSON), RFC 6901 (JSON Pointer), RFC 6902 (JSON Patch), JSON Schema 2020-12, JSON-RPC 2.0.
- WHATWG HTML Living Standard §9.2 (server-sent events); RFC 9110 (HTTP semantics); RFC 9457 (problem details).
- OAuth 2.1 (IETF draft), RFC 7636 (PKCE), OpenID Connect Core 1.0, RFC 9728 and RFC 8707 as used in [39](39-ai-services-mcp.md) FR-AIS-123.
- Content Security Policy Level 3; the Fetch standard (origins and CORS); RFC 6454 (the origin concept).
- WCAG 2.2 level AA; WAI-ARIA 1.2.
- CommonMark 0.31.2 (the Markdown subset the chat renders).
- OpenTelemetry semantic conventions for generative AI.

The four protocols are young. [ADR-0008](adr/0008-latest-standards-policy.md) applies: the newest published version is normative, and a version change is handled by updating this chapter, the fixtures of section 10 and the adapters, never the host.

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Principal | Who a request acts for. Set by the hosting application from the authenticated request, never by a client or a model. Everything below belongs to one principal |
| Workspace | One open deck in a `PresentationSession` ([39](39-ai-services-mcp.md) FR-AIS-100) with history enabled, plus its title, threads, uploaded files, artifacts and snapshots |
| Thread | One conversation about a workspace. The server stores its messages; that copy is the only history the deck agent reads |
| Run | One execution of the deck agent for a user message. It has a server-assigned ID and spans its interruptions: a run that waits for an answer continues as the same run |
| Segment | The part of a run between two points where it waits for a person. In AG-UI one HTTP request carries one segment |
| Agent event | A protocol-neutral record of something a run did (text, a tool call, a state change, a request for input, the end). Adapters translate agent events; they add nothing |
| Interaction | A question the host asks a person in the middle of a run: an approval, an outline review, input, or a choice. It has an ID, a response schema and an expiry |
| Shared state | `AgentUiState`: a small JSON document per workspace that tells any front end what there is to show. Owned by the server |
| Change feed | The ordered list of committed changes to a workspace deck, each with its origin (who, through which door, in which run) |
| Origin | Kind (`user`, `agent`, `system`), channel (`web`, `agui`, `a2a`, `mcp`, `api`), run ID and principal of a change |
| Artifact | A file a run or a person produced from the deck (an export), kept in the workspace for download |
| Surface | An A2UI description of a form or a report, generated by host code for front ends that PowerSharp did not write |
| Door | One way in: the typed host API, AG-UI, A2A, MCP, or the REST API of the agent server |

### 3.2 Layers

```
 web app (Svelte)        third-party AG-UI app       remote agent          MCP client / host
      │  AG-UI + REST             │ AG-UI                 │ A2A                  │ MCP (+ MCP Apps viewer)
      ▼                           ▼                       ▼                      ▼
┌──────────────────────────── apps/agent-server (ASP.NET Core) ────────────────────────────────┐
│ PowerSharp.Agents.AgUi      PowerSharp.Agents.A2A      REST API        PowerSharp.Mcp         │
└───────────────┬──────────────────────┬──────────────────┬──────────────────┬─────────────────┘
                ▼                      ▼                  ▼                  ▼ sessions (FR-AIS-108)
        PowerSharp.Agents: workspaces · threads · runs · interactions · state · change feed · artifacts
                │ tools (PowerSharp.Ai)            │ renders and exports (PowerSharp.Conversion and below)      │ IChatClient (caller)
                ▼                                  ▼
        operations engine, history, lint, views ([38])  →  one deck, one version, one history
```

Rules that follow from the picture:

- **One engine behind every door.** A deck changes only through the operations engine, `History` and `DeckBuilder` of [38](38-ai-agent-interface.md), on the workspace's session. The web app has no private way to change a deck (FR-AGT-007, FR-AGT-903).
- **The server is the authority.** Decks, threads, runs, pending interactions and state live on the server. What a client sends as history or state is untrusted input (FR-AGT-071, FR-AGT-205).
- **Policy is code.** Whether a change needs a person's approval is decided by host code from a dry run, never by a model and never by instructions to a model (FR-AGT-134).
- **Adapters are thin.** An adapter maps host events and states to a protocol and back. It holds no run, approval or deck logic, so it can be replaced by another implementation (D-108) without touching the host.

### 3.3 Host API

```csharp
// PowerSharp.Agents
public sealed class AgentHost : IAsyncDisposable
{
    public AgentHost(AgentHostOptions options);

    public IWorkspaceCatalog Workspaces { get; }   // create, open, list, rename, delete, download; per principal
    public IThreadCatalog Threads { get; }
    public ICanvasService Canvas { get; }          // slide images, hit maps, thumbnails, approval previews
    public IArtifactCatalog Artifacts { get; }     // exports, uploads

    public IAsyncEnumerable<AgentEvent> StartRunAsync(RunRequest request, CancellationToken ct = default);
    public IAsyncEnumerable<AgentEvent> ResumeRunAsync(ResumeRequest request, CancellationToken ct = default);
    public IAsyncEnumerable<AgentEvent> AttachAsync(Principal principal, string runId, long afterSequence = 0, CancellationToken ct = default);
    public ValueTask CancelRunAsync(Principal principal, string runId, CancellationToken ct = default);

    public ValueTask<UserEditResult> ApplyUserEditAsync(UserEdit edit, CancellationToken ct = default);  // origin: user
    public ValueTask<AgentUiState> GetStateAsync(Principal principal, string workspaceId, CancellationToken ct = default);
    public IAsyncEnumerable<WorkspaceEvent> WatchAsync(Principal principal, string workspaceId, long afterSequence = 0, CancellationToken ct = default);
}

public sealed record AgentHostOptions
{
    public required Func<RunContext, IChatClient> ChatClientFactory { get; init; }   // the only way to a model
    public IWorkspaceStore WorkspaceStore { get; init; } = new InMemoryWorkspaceStore();
    public IThreadStore ThreadStore { get; init; } = new InMemoryThreadStore();
    public IArtifactStore ArtifactStore { get; init; } = new InMemoryArtifactStore();
    public ApprovalPolicy Approval { get; init; } = ApprovalPolicy.Default;          // ApprovalMode.Impact
    public RunBudget Budget { get; init; } = RunBudget.Default;
    public ToolsetOptions Tools { get; init; } = ToolsetOptions.Default;             // [39] section 4
    public IReadOnlyList<AIFunction> ExtraTools { get; init; } = [];
    public IReadOnlyList<WorkspaceTemplate> Templates { get; init; } = [];             // decks a workspace can start from
    public AgentHostLimits Limits { get; init; } = AgentHostLimits.Default;
    public ReasoningPolicy Reasoning { get; init; }                                  // Hidden (the default) or Forwarded, FR-AGT-217
    public bool AllowClientTools { get; init; }                                      // off by default, FR-AGT-107
    public PresentationSessionOptions Session { get; init; }                         // limits for decks (Untrusted, 512 MiB), at most 32 decks in memory per principal
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;
    public IIdSource IdSource { get; init; } = RandomIdSource.Instance;
}

public sealed record Principal(string Id, string? DisplayName = null);
public sealed record WorkspaceTemplate(string Id, string Name, Func<CancellationToken, ValueTask<Stream>> Open);

public sealed record RunRequest(
    Principal Principal, string WorkspaceId, string ThreadId,
    IReadOnlyList<UserInput> Input,            // text and references to uploaded files
    ClientState? Client = null,                // current slide, selection, view; untrusted
    ChangeChannel Channel = ChangeChannel.Api,
    IReadOnlyList<ClientToolDeclaration>? ClientTools = null)
{
    public IReadOnlyList<ClientToolResult> ClientToolResults { get; init; }   // answers to the calls that wait for the client
}

public sealed record ResumeRequest(
    Principal Principal, string RunId,
    IReadOnlyList<InteractionResponse> Responses, ClientState? Client = null);

public abstract record AgentEvent(long Sequence, string RunId, DateTimeOffset Time);   // closed hierarchy, section 5.1

public sealed record Interaction(
    string Id, InteractionKind Kind, string Title, string? Message,
    JsonElement ResponseSchema, DateTimeOffset ExpiresAt,
    InteractionPayload Payload, string? ToolCallId);
public enum InteractionKind { Approval, OutlineReview, Input, Choice }
public sealed record InteractionResponse(string InteractionId, InteractionStatus Status, JsonElement? Payload = null);
public enum InteractionStatus { Resolved, Cancelled }

// PowerSharp.Agents.AgUi and PowerSharp.Agents.A2A (ASP.NET Core)
public static IEndpointConventionBuilder MapPowerSharpAgUi(this IEndpointRouteBuilder endpoints, string pattern = "/agui");
public static IEndpointConventionBuilder MapPowerSharpA2A(this IEndpointRouteBuilder endpoints, string basePath, AgentHost host, A2AOptions options);
```

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-AGT-001 | `AgentHost` MUST expose the members sketched in section 3.3 (workspace, thread, canvas and artifact catalogs, starting, resuming, attaching to and cancelling runs, user edits, state and the workspace event stream), and every asynchronous member MUST take a `CancellationToken`. | P0 | M3 | A |
| IR-AGT-002 | `AgentHostOptions` MUST be an immutable options record validated when the host is constructed; `PowerSharp.Agents` MUST be usable with constructors alone, without a dependency-injection container. | P0 | M3 | A |
| IR-AGT-003 | `AgentEvent` MUST be a closed hierarchy of immutable records with source-generated JSON contracts, so that a host with its own transport can use the event stream without either adapter. | P0 | M3 | A |
| IR-AGT-004 | The adapters MUST be added to an application with `MapPowerSharpAgUi` and `MapPowerSharpA2A`, which return `IEndpointConventionBuilder` so that the application attaches its own authorization, rate-limiting and CORS policies, and MUST take the principal from a replaceable `IPrincipalAccessor` (default: the name-identifier claim of `HttpContext.User`). | P0 | M3 | A |
| IR-AGT-005 | `IWorkspaceStore`, `IThreadStore` and `IArtifactStore` MUST be asynchronous and stream-based for decks, uploads and artifacts, with no member that needs a whole file in one array. | P0 | M3 | A |
| IR-AGT-006 | The public API of the three packages MUST follow the rules of [01](01-architecture.md) §12 and have public API baselines; protocol wire types MUST be internal to the adapters. | P0 | M3 | A |
| IR-AGT-007 | `ApprovalPolicy`, `RunBudget` and `AgentHostLimits` MUST be records with documented defaults (sections 4.5, 4.6 and 8), and `ApprovalPolicy` MUST allow a stricter mode per channel. | P0 | M3 | A |

## 4. Functional requirements

### 4.1 Packages and composition

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-001 | `PowerSharp.Agents` MUST reference only `PowerSharp.Ai`, `PowerSharp.Conversion` (for `ExportOperations`, the implementation of the `IPresentationExporter` that `PowerSharp.Ai` declares, [27](27-pdf-export.md) FR-PDF-480 and FR-PDF-494), the PowerSharp packages below them and `Microsoft.Extensions.AI.Abstractions`; it MUST NOT reference ASP.NET Core, a protocol SDK or a vendor model client. | P0 | M3 | C |
| FR-AGT-002 | `PowerSharp.Agents.AgUi` and `PowerSharp.Agents.A2A` MUST reference only `PowerSharp.Agents` and the ASP.NET Core shared framework, MUST contain no run, approval or deck logic, and MUST be replaceable without a change to `PowerSharp.Agents` (D-108). | P0 | M3 | C |
| FR-AGT-003 | The three packages MUST be trimming and NativeAOT safe: source-generated `System.Text.Json` contracts for every wire and store type, no reflection-based serialization and no reflection-based endpoint binding. | P0 | M3 | C |
| FR-AGT-004 | The host MUST reach a model only through the caller's `ChatClientFactory`. No package of this chapter MAY make an outbound network request, contain a model endpoint or start a process; the adapters only add endpoints to the hosting application's request pipeline. | P0 | M3 | C |
| FR-AGT-005 | `apps/agent-server` and `apps/web` MUST NOT be referenced by a library package and MUST NOT be packed as NuGet packages; building `PowerSharp.slnx` MUST NOT need Node.js, and the agent server MUST start and serve its API when the web app's files are absent. | P0 | M3 | C |
| FR-AGT-007 | Every change this chapter makes to a deck (by the agent, by a person, by undo, redo or restore) MUST go through `Apply`, `History` or `DeckBuilder` of [38](38-ai-agent-interface.md) on the workspace's `PresentationSession`; no component of this chapter MAY mutate a `Presentation` in another way. | P0 | M3 | U |
| FR-AGT-008 | The host MUST take time from `TimeProvider` and identifiers from an injectable ID source, and identifiers that clients see for workspaces, runs, interactions, artifacts and uploads MUST carry at least 128 random bits. | P0 | M3 | U |
| FR-AGT-009 | All text the host produces for machines (JSON, identifiers, numbers, timestamps) MUST be culture-invariant, and timestamps MUST be ISO 8601 in UTC. | P0 | M3 | U |

### 4.2 Principals, workspaces, threads and stores

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-020 | Every host call MUST name a `Principal`. A workspace, thread, run, interaction, upload or artifact MUST be visible only to the principal that owns it, and a request for one that does not exist or belongs to someone else MUST fail with the same error, `PSA4101`. | P0 | M3 | U |
| FR-AGT-021 | A workspace MUST hold exactly one deck in a `PresentationSession` with history enabled, and MUST be created empty, from one of the templates the host is configured with (`AgentHostOptions.Templates`; a client names a template by its ID only), or from an uploaded file in any format for which a reader is registered. | P0 | M3 | U |
| FR-AGT-022 | The host MUST serialize access to a workspace's deck: one writer at a time or any number of readers, with writers not starved ([01](01-architecture.md) §8). Views, lint and renders MUST run under the reader lock against one consistent version. | P0 | M3 | U |
| FR-AGT-023 | The host MUST implement the `IPresentationSessionProvider` of FR-AIS-108 (an interface of `PowerSharp.Ai`, so the host needs no reference to `PowerSharp.Mcp`), so that an MCP endpoint hosted next to it sees the principal's workspace decks as open decks under stable handles, and a change made through MCP MUST reach the change feed and the state like any other change, with origin kind `agent` and channel `mcp`. The handle is made from the workspace ID. The session cannot open, create, build or close decks. | P1 | M3 | U |
| FR-AGT-024 | A thread MUST belong to one workspace and keep its messages on the server (user messages, assistant messages with their tool calls, tool results and interaction records), each with a stable ID. Thread IDs are scoped to the principal, MAY be chosen by a client, and MUST be limited to 128 characters of letters, digits, `-`, `_` and `.`. | P0 | M3 | U |
| FR-AGT-025 | `IWorkspaceStore`, `IThreadStore` and `IArtifactStore` MUST be replaceable, and the package MUST ship in-memory implementations (the default) and file-system implementations with the layout of section 5.7. | P0 | M3 | U |
| FR-AGT-026 | The file-system stores MUST write every file atomically (temporary file in the same directory, flush, rename), MUST build paths only from identifiers and hashes they generate, never from titles, file names or principal names, and MUST come back to the last complete state after a crash at any point. | P0 | M3 | U |
| FR-AGT-027 | A workspace with unsaved changes MUST be saved when a run ends or starts waiting, a configurable time after the last change (default 5 s), before it is unloaded and at shutdown. A failed save MUST be reported as `PSA4114` in the state and MUST NOT discard the deck in memory. | P0 | M3 | U |
| FR-AGT-028 | Idle workspaces MUST be unloaded from memory after a configurable time (default 30 minutes) and loaded again on next use. Undo history does not survive unloading or a restart, and `canUndo` and `canRedo` in the state MUST then be false. A workspace with a subscriber is in use. | P1 | M3 | U |
| FR-AGT-029 | Deleting a workspace MUST cancel its runs and remove its deck, threads, uploads, artifacts and snapshots from the stores. It MUST be the only action of this chapter that destroys stored work without a way back, and every front end MUST ask for confirmation first. | P0 | M3 | U |
| FR-AGT-030 | The host MUST keep a bounded list of workspace snapshots (the saved deck at the start of each run and at each named checkpoint; default 20 per workspace, oldest removed first) and MUST restore one as a single change with origin kind `user` that can itself be undone while the workspace stays loaded. The restore is one operations batch, so restored slides get new IDs. It brings back the slides with their notes, comments, masters and themes, the slide size, sections, custom shows, core, extended and custom properties, the notes master and empty sections. It does not bring back custom properties of rare kinds, the handout master and presentation settings, and the app MUST say so before the person confirms. The snapshot at the start of a run is best effort: a store that refuses it does not stop the run. A checkpoint that cannot be stored fails with PSA4114. | P1 | M6 | U |
| FR-AGT-031 | A host that uses the file-system stores MUST take an exclusive lock on its data root and refuse to start when another process holds it. Several instances on one data root are not supported in 1.0 (D-111). | P0 | M3 | U |
| FR-AGT-032 | A person MUST always be able to get their deck out: the host MUST return a workspace's deck as a PPTX stream at its current version on request, whatever the state of its runs. | P0 | M3 | R |

### 4.3 Change feed

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-050 | The host MUST turn every commit notification of FR-AIS-107 on a workspace deck into a `DeckChange` with a per-workspace sequence number that increases by one, the versions before and after, the origin, the created, changed and deleted refs and the refs of the affected slides. The affected slides include those whose position changed. Saving is not a change. | P0 | M3 | U |
| FR-AGT-051 | The origin MUST record kind (`user`, `agent` or `system`), channel (`web`, `agui`, `a2a`, `mcp` or `api`), the run ID when a run made the change, and the principal. The host MUST set it from the authenticated request and the running run, and MUST NOT take any part of it from client or model input. | P0 | M3 | U |
| FR-AGT-052 | `WatchAsync` MUST deliver changes and state updates in sequence order, MUST replay from a given sequence number while it is inside the retained window (default the last 1,000 events per workspace), and MUST otherwise begin with a reset event that carries a full state snapshot. A state update and the change that caused it are one event, whose number is `state.seq`. The numbers of a workspace never repeat, also after it was unloaded or the host restarted, and need not start at 1. The retained window is also bounded in bytes (default 4 MiB). A number outside the window, or from an earlier life of the workspace, gives a reset. | P0 | M3 | U |
| FR-AGT-053 | Each slide summary in the state MUST carry `rev`, the deck version of the last change that affected that slide. A change that is not scoped to slides (theme, master, layout, slide size, deck properties) MUST advance `rev` on every slide. | P0 | M3 | U |
| FR-AGT-054 | The host MUST enable the operation log of [40](40-enhancements.md) EN-14 (FR-ENH-260) for workspace decks and MUST record the origin as the actor of each entry. | P1 | M3 | U |

### 4.4 Shared state

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-070 | The host MUST maintain one `AgentUiState` document per workspace with the members of section 5.2 (`seq`, `workspace`, `slides`, `run`, `interactions`, `lint`, `artifacts`, `plan` and `focus`), written by source-generated contracts with a published, versioned JSON schema. | P0 | M3 | U |
| FR-AGT-071 | The state is owned by the server. From state that a client sends, the host MUST read only the `client` member (current slide, selection, view), MUST validate it against its schema, MUST drop refs that do not exist in the deck, and MUST pass what remains to a model only as delimited data ([38](38-ai-agent-interface.md) §5.4). | P0 | M3 | U |
| FR-AGT-072 | State updates MUST be emitted as a full snapshot or as an RFC 6902 patch computed by the rule of section 6.3. `seq` MUST increase by one with every update, every patch MUST begin with the replacement of `/seq`, and applying the emitted patches in order to a snapshot MUST yield exactly the server's state. | P0 | M3 | U |
| FR-AGT-073 | The state MUST stay small: slide summaries without slide content, lint findings capped (default 50, with total counts per severity), interaction summaries without their payloads, and no deck text other than the deck title and slide titles. Everything larger is fetched through the services of section 4.7. Lint messages are the catalog text of the code, never the message of the finding. | P0 | M3 | U |
| FR-AGT-074 | The state MUST be updated after every deck change from any origin before the next event of a running run is emitted, so that a subscriber never sees a tool result that refers to a deck version newer than its state. | P0 | M3 | U |
| FR-AGT-075 | `focus` MUST name the slide and refs that the running run changed last, computed by the host from the change feed, so that a front end can follow the agent; it MUST be null when no run is active. | P1 | M3 | U |

### 4.5 Runs and the deck agent

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-090 | A run MUST have a server-assigned ID and one of the states `running`, `waiting`, `completed`, `failed` and `cancelled` (section 6.1). A run that waits for a person MUST continue as the same run when the answers arrive. | P0 | M3 | U |
| FR-AGT-091 | A workspace MUST have at most one run that is `running` or `waiting`. Starting another MUST fail with `PSA4102` while one is running and with `PSA4103` while one is waiting for answers. The events of a run are kept up to `MaxRetainedRunEvents` and `MaxRetainedRunBytes` (8 MiB); a subscriber that needs an older one gets a state snapshot and goes on from there. | P0 | M3 | U |
| FR-AGT-092 | The host MUST emit one totally ordered stream of `AgentEvent`s per run (section 5.1), each with a sequence number, and adapters MUST derive everything they send from that stream and the state. | P0 | M3 | U |
| FR-AGT-093 | The deck agent MUST be a tool-calling loop over the streaming API of the caller's `IChatClient`, implemented in `PowerSharp.Agents`. Tools MUST be given to the chat client as declarations only and MUST be executed by the host, so that no chat-client middleware can run a tool outside the policy of section 4.6. | P0 | M3 | U |
| FR-AGT-094 | The tool set of a run MUST be `PowerSharpTools.Create` bound to the workspace's session and filtered by the host's `ToolsetOptions` (whose `Exporter` the host sets to `ExportOperations.Default`, [39](39-ai-services-mcp.md) §4.1, so that the export tool is offered), plus the host tools of section 12 and the host's extra tools. A tool call that names anything else MUST be answered to the model with `PSA4111` and MUST NOT execute. | P0 | M3 | U |
| FR-AGT-095 | The run instructions MUST be versioned embedded resources with a static prefix. The context of each model call MUST be built from the thread, a budgeted `DeckView` outline, the client's selection and the attachments, with all text from the deck, uploads and the client inside the delimited blocks of [38](38-ai-agent-interface.md) §5.4 (section 6.5). `ContextBudget` sets the sizes: 128,000 tokens of context, 60 % of it for the thread, 2,000 tokens for the outline and 1,500 for the current slide. | P0 | M3 | U |
| FR-AGT-096 | The host MUST pass the deck version that the model last observed in the run as `IfMatchVersion` on every mutating tool call, so that a batch planned against a stale read is rejected with `PSA3801` and the model reads again. | P0 | M3 | U |
| FR-AGT-097 | A run MUST be limited by a `RunBudget` (defaults: 40 model calls, 120 tool calls, 10 minutes of wall time not counting time spent waiting for a person, and token limits, which hold by the host's estimate when the client reports no usage). Exceeding it MUST end the run as failed with `PSA4108`; changes already committed stay and remain undoable. One answer of a model has at most `MaxModelAnswerBytes` (4 MiB); a longer one ends the run with `PSA4108`. | P0 | M3 | U |
| FR-AGT-098 | Cancelling a run MUST stop the model stream and a tool in progress within 200 ms, MUST roll back a batch that is in flight so that no batch is ever partly applied, MUST close open interactions as cancelled and MUST end the run as `cancelled`. Batches committed earlier in the run stay and remain undoable. A chat client or a tool that takes no notice of the cancellation MUST NOT hold up the end of the run. Every wait of a run is on the `TimeProvider` of the host. | P0 | M3 | U |
| FR-AGT-099 | A failure of the chat client MUST be retried at most a configurable number of times (default 2, with backoff) when nothing of that model call has been emitted yet, and MUST otherwise end the run as failed with `PSA4109` and a message that contains no credential, key or endpoint secret. The first wait is 1 s and doubles up to 30 s. The cause is told to `AgentHostOptions.RunFailure` only, before the last event of the run. | P0 | M3 | U |
| FR-AGT-100 | A tool failure MUST be returned to the model as the error JSON of [38](38-ai-agent-interface.md) §6.3 so that it can repair its call; the same failing call repeated more than a configurable number of times (default 3) MUST end the run with `PSA4108`. | P0 | M3 | U |
| FR-AGT-101 | Changes from other origins (a person's edits, MCP calls) MUST be accepted while a run is running or waiting, serialized with the run's tool calls by the workspace lock. The run's next mutating call then fails its version guard and the model reads again (FR-AGT-096). | P1 | M3 | U |
| FR-AGT-102 | When a run ends, the host MUST append the final assistant message to the thread, save the workspace and emit a final state in which `run` shows the outcome, the usage totals (model calls, tool calls, tokens when reported, and the duration in `run.usage.durationMs` without time spent waiting for a person) and the deck versions the run produced. | P0 | M3 | U |
| FR-AGT-103 | Every change committed by a run MUST be reported as AI-generated through the disclosure hook of FR-AIS-207 when one is configured. The report has the feature `agentRun:<run ID>`, because the change set of FR-AIS-207 has no member for a run. It is made before anybody else sees the change, and a hook that fails takes the change back. An undo is not reported: it takes the marks of the change back with it. Changes through the MCP endpoint are not made by a run and are not reported. | P0 | M6 | U |
| FR-AGT-104 | A run started through a door that allows it (A2A) MUST survive the loss of its subscriber: events MUST be retained (default the last 2,000 per run) so that `AttachAsync` can replay from a sequence number, and a run that has had no subscriber for a configurable time (default 10 minutes) MUST be cancelled. The time does not count while the run waits for answers, which have their own limit. A run whose request names the end of its sign-in MUST end as failed with `PSA4108` at that time while it works, unless its owner has prolonged it. | P1 | M6 | U |
| FR-AGT-105 | When the model-powered features of [39](39-ai-services-mcp.md) §5 are available, the run tool set MUST offer them as tools (generate, alt text, notes, translate, summarize, review, ask) that run on the run's chat client, obey the approval policy and report progress as step events. | P1 | M6 | U |
| FR-AGT-106 | The run budget MUST be joined with `AiBudget` (FR-AIS-152) so that feature calls inside a run and the run itself draw from one budget and produce one usage summary. Calls that are under way when a token limit is passed are finished, so the limit can be exceeded by them; no new call begins and the run ends with `PSA4108`. | P1 | M6 | U |
| FR-AGT-107 | A host MAY let a client declare tools that the client executes. The host MUST then validate their names and schemas, MUST NOT let one shadow a host tool, MUST end the segment when the model calls one, and MUST accept a result only for a call that is pending in that thread. Client tools are off by default. `AgentHostOptions.AllowClientTools` switches them on. A name has 1 to 64 letters, digits, `-` and `_` and differs, regardless of case, from every tool of PowerSharp and the host, also from those that a run is not offered. A schema has the type `object` and only keywords that the host can check. Calls of host tools in the same answer are executed first. A run may begin with results alone when they answer every pending call; a new message closes the calls that still wait. | P2 | M6 | U |
| FR-AGT-108 | The agent MUST NOT be given tools for file-system access, network access, code execution or process launching. Uploads reach it only as attachments (FR-AGT-165), and exports leave only through the artifact store (FR-AGT-166). | P0 | M3 | U |
| FR-AGT-109 | Runs, model calls and tool calls MUST produce `Activity` spans and metrics that follow the OpenTelemetry generative-AI conventions through `System.Diagnostics`, without prompt, response or document content unless `LogContent` is set. `AgentHostOptions.LogContent` (default false) puts content in spans, never in metrics. | P1 | M3 | U |
| FR-AGT-110 | Extra tools supplied by the host (for example tools of another agent or tool server that the host wraps as `AIFunction`s) MUST have unique names that do not shadow a PowerSharp tool, their results MUST reach the model only as delimited data, and a call to one that is not annotated read-only MUST need approval unless the host marks the tool as trusted. A tool is read-only when its `AdditionalProperties` have `readOnlyHint` = true; `AgentHostOptions.TrustedTools` names the extra tools that need no approval. | P1 | M3 | U |

### 4.6 Interactions and approvals

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-130 | An interaction MUST have an ID, a kind (`approval`, `outlineReview`, `input` or `choice`), a title and a message in plain text, a JSON Schema for the response, an expiry time and a payload that depends on the kind (section 6.4). Response schemas MUST be flat (string, number, integer, boolean and enumeration members) except for the outline of FR-AGT-138. | P0 | M3 | U |
| FR-AGT-131 | A run with open interactions MUST be `waiting` and MUST continue only when one resume call answers every open interaction. A resume that omits one MUST fail with `PSA4103`, one that names an unknown or already answered interaction with `PSA4104`, one after the expiry with `PSA4105`, and one whose payload does not validate against the response schema with `PSA4106`; a failed resume MUST change neither the deck nor the run. | P0 | M3 | U |
| FR-AGT-132 | A resume call that is identical to the one already accepted for that segment MUST return the same outcome and MUST NOT apply anything twice. | P0 | M3 | U |
| FR-AGT-133 | Interactions MUST expire after a configurable time (default 30 minutes). Expiry MUST cancel the run and leave the deck unchanged. | P0 | M3 | U |
| FR-AGT-134 | Whether a tool call needs approval MUST be decided by host code from a dry run of the call, never from model output. `ApprovalMode.None` asks for nothing. `Impact` (the default) asks when the dry run deletes a slide, deletes more than a configurable number of elements (default 10), changes more than a configurable number of slides (default 5), where deleted elements and changed slides are counted for the whole run since the last approval and slides that the run itself made are not counted, asks for a target outside the deck (a link, a linked picture, film or workbook, an action that opens a file or runs a program or a macro, a link in Markdown, and each of them in the operations of an operation log), changes a master, a layout, the theme, the slide size or deck properties, rebuilds a deck that has content, or when the tool has an effect outside the deck (export, save). `Always` asks for every mutating call. `Impact` also asks when `importSlides` or `applyTheme` brings a target outside the deck from an attached deck, wherever it is (slide, layout, master, theme, media, OLE object, action), or content that cannot be checked for one, such as an embedded presentation or a log with an entry that cannot be tried on a copy, and the summary says so. `undo` of the latest batch of the run needs no approval under `Impact`, because FR-AGT-515 limits it to the run; `undo` of more than one batch, in one call or in several, asks (D-166). | P0 | M3 | U |
| FR-AGT-135 | An approval MUST be bound to a digest of the proposed operations and to the deck version of its dry run. On approval the host MUST apply exactly those operations with `IfMatchVersion`; when the deck has changed in between it MUST NOT apply them, MUST report `PSA4107` to the model as the tool result, and MUST let the run continue so that the model can propose again. | P0 | M3 | U |
| FR-AGT-136 | An approval payload MUST contain what a person needs to decide: a summary written by host code from the dry-run result (slides and elements created, changed and deleted, by slide), the affected slide refs and references to before and after images (RR-AGT-005). Text written by the model MUST be shown only as the agent's explanation, clearly marked, and never as the summary. | P0 | M3 | U |
| FR-AGT-137 | A declined approval MUST leave the deck unchanged and MUST return the decline to the model as the tool result, with the person's optional comment as delimited data. An approval of `apply_operations` MUST NOT accept edited arguments. | P0 | M3 | U |
| FR-AGT-138 | When the model calls `build_from_outline`, the host MUST by default ask the person to review the outline. The response MAY carry `editedArgs` with a replacement outline, which MUST be validated against the `DeckOutline` schema and the limits of the builder before it replaces the model's, MUST NOT change any other argument, and MUST be rejected with `PSA4106` when invalid. | P0 | M3 | U |
| FR-AGT-139 | The host tool `ask_user` (section 12) MUST create an `input` or `choice` interaction from a flat schema of at most 8 fields. The host MUST refuse a schema that asks for passwords, keys, tokens or payment data (by field format and by name patterns), and MUST return the answers to the model as delimited data. | P0 | M3 | U |
| FR-AGT-140 | The host MUST act as the `IApprovalHandler` of the tools it runs (FR-AIS-011), so that one policy covers every destructive tool whichever feature calls it. | P0 | M3 | U |
| FR-AGT-141 | Every interaction and its outcome (who answered, when and what was decided) MUST be recorded in the thread and, for a change it allowed, in the actor field of that change's operation-log entry. | P1 | M3 | U |
| FR-AGT-142 | Free text MUST never resolve an approval, an outline review or a choice on any door: only a structured response that names the interaction ID and validates against its schema does. | P0 | M3 | U |

### 4.7 Canvas, user edits, uploads, exports and artifacts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-160 | The host MUST serve an image of a workspace slide at a requested pixel size, capped by a server limit (default 4 megapixels), rendered with `RenderForVision` without marks, together with the deck version and the slide `rev` it shows. The same slide, `rev`, size and format MUST give identical bytes. | P0 | M3 | V |
| FR-AGT-161 | The host MUST serve a hit map for a slide image: the `MarkMap` entries (ref, kind and bounds in image pixels, back to front) for a requested `MarkScope` ([38](38-ai-agent-interface.md) FR-AIX-178), so that a client turns a pointer position into a ref by taking the topmost entry that contains it. A hit map MUST contain no deck text. | P0 | M3 | U |
| FR-AGT-162 | The host MUST serve slide thumbnails (default long edge 320 px) through the same path, and SHOULD use the render cache of [40](40-enhancements.md) EN-18 when one is configured. | P0 | M3 | V |
| FR-AGT-163 | `ApplyUserEditAsync` MUST apply an operations batch for a person with origin kind `user`, atomically, with a required `IfMatchVersion`, and return the `ApplyResult`. Undo, redo, named checkpoints and snapshot restore MUST be offered the same way. These are the only ways a front end changes a deck outside a run. | P0 | M3 | U |
| FR-AGT-164 | Uploads MUST be accepted only within size and count limits (defaults: 512 MB for a deck, 25 MB for an image or source document, 20 files per workspace, 4 uploads of one principal at the same time) and MUST be typed by their content, not by file name or declared media type. A file whose type is not on the allow-list (decks a registered reader accepts, raster images and SVG that [14](14-pictures-imaging.md) decodes, plain text, Markdown and CSV) MUST be rejected with `PSA4112`. Stored names MUST be generated by the server. The record of a deck MUST say whether the reader repaired it and which codes it reported. | P0 | M3 | U |
| FR-AGT-165 | An attachment MUST reach a model only as an image content part within the vision budget, as delimited text within a token budget, or as a deck or import source that is registered with the session and described through tools. Bytes of a document MUST NOT be placed in instructions. | P0 | M3 | U |
| FR-AGT-166 | Exports started by a run or by a person MUST run through `ExportOperations.ExecuteAsync` (as the `IPresentationExporter` of `PowerSharp.Ai.Export`) with an `IExportOutputResolver` that writes only into the workspace's artifact store, and MUST produce an artifact record with ID, name, media type, size, SHA-256 and the deck version it was made from. | P0 | M3 | U |
| FR-AGT-167 | Artifacts and uploads MUST be readable only by the owning principal and MUST be removed with their workspace or after a configurable retention time (default 7 days for artifacts). | P0 | M3 | U |
| FR-AGT-168 | Passwords and signing keys for exports MUST come only from the host's `IExportSecretResolver`; neither a model nor a front end MAY supply them as values in 1.0. | P0 | M3 | U |
| FR-AGT-169 | The host MUST serve a `DeckView` of one slide at a requested detail level for the owning principal, so that a front end can show bounds, text and alt text for quick edits without a second model of the deck. | P1 | M6 | U |
| FR-AGT-170 | The host MUST serve the lint findings of a workspace deck or of one slide with their `suggestedOps`, as the lint engine of [38](38-ai-agent-interface.md) reports them, filtered by severity and paged, for the owning principal. | P1 | M6 | U |
| FR-AGT-171 | The host MUST serve the list of a workspace's changes from the operation log (sequence number, versions, origin, time and a summary written by host code), newest first and paged, and a before and after image of a slide between the current deck and an earlier version that is still in the undo history or a snapshot, made with `RenderDiff`. Undo and redo are no entries of the list: the entry that they concern has the status `present`, `undone` or `unknown` (the change has left the undo history), and `undoSteps` while an undo reaches it (at most 100 steps). The two images come in one JSON document, both as base64, with the elements that differ. | P1 | M6 | U, V |

### 4.8 AG-UI adapter

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-200 | `PowerSharp.Agents.AgUi` MUST serve AG-UI 1.0 over HTTP: one endpoint that accepts a `RunAgentInput` JSON body by POST and answers 200 with `text/event-stream`, one event JSON object per `data:` field, LF line endings, and no other SSE field except comment lines. | P0 | M3 | C |
| FR-AGT-201 | The adapter MUST validate the input before it opens the stream. Malformed JSON, a missing `threadId`, `runId` or `messages`, a malformed known member, an input over the limits of FR-AGT-504 or a `protocolVersion` it does not support MUST be answered with an HTTP error and a problem document (`PSA4110`, `PSA4113`) and no stream. A `protocolVersion` that is not supported is another major version; a newer minor version and a value that cannot be read are served, as AG-UI 1.0 asks. Unknown members MUST be ignored. | P0 | M3 | C |
| FR-AGT-202 | A stream MUST begin with `RUN_STARTED` (with `threadId`, the request's `runId` and `protocolVersion` "1.0") or with `RUN_ERROR`, MUST close every text message, tool call and step it opened before `RUN_FINISHED`, and MUST end with exactly one `RUN_FINISHED` or `RUN_ERROR`. | P0 | M3 | C |
| FR-AGT-203 | One request MUST carry one segment of a host run. The adapter MUST label the segment with the client's `runId`, and MUST put the host's run ID in the state (`run.id`). | P0 | M3 | U |
| FR-AGT-204 | The `threadId` of the input MUST name a thread of the principal. An unknown `threadId` MUST create a thread in the workspace that `forwardedProps.powersharp.workspaceId` names when it is one of the principal's workspaces, or in a new empty workspace when that member is absent; a workspace ID that is not the principal's MUST be rejected with `PSA4101`. A workspace ID that is one of the principal's but not the one the thread belongs to MUST be rejected with `PSA4110`. | P0 | M3 | U |
| FR-AGT-205 | The thread on the server is the history (a deliberate deviation, section 6.2). From `messages` the adapter MUST take only the rewind position (the longest prefix whose message IDs match the stored thread), new `user` messages after it, and `tool` messages that answer client-tool calls pending in the thread. It MUST ignore the content of every other message, in particular `system`, `developer`, `assistant`, `reasoning` and `activity` messages. A `tool` message counts only as the result of a client-tool call of the last answer that waits for one; every other is dropped. | P0 | M3 | U |
| FR-AGT-206 | The adapter MUST send `MESSAGES_SNAPSHOT` with the stored thread whenever it differs from what the client sent. Rewinding a thread MUST remove later messages from the model's context only and MUST NOT undo deck changes. | P0 | M3 | U |
| FR-AGT-207 | The adapter MUST send `STATE_SNAPSHOT` with the full state after `RUN_STARTED` and before any `STATE_DELTA`, MUST add the validated `client` member of the request to the snapshots of that stream, and MUST send every later state update of the workspace as `STATE_DELTA` while the stream is open. | P0 | M3 | C |
| FR-AGT-208 | Interactions MUST be sent as AG-UI interrupts: `STATE_SNAPSHOT` and `MESSAGES_SNAPSHOT`, then `RUN_FINISHED` with outcome `interrupt` and one interrupt per open interaction, with `id`, `reason` (`tool_call` with `toolCallId` and `metadata["ag-ui:tool-execution"]` set to "server" for approvals and outline review, `input_required` for input, `confirmation` for a choice), `message`, `responseSchema`, `expiresAt` and the interaction payload under `metadata.powersharp`. | P0 | M3 | C |
| FR-AGT-209 | A request with `resume` MUST continue the waiting run of that thread. Each entry MUST name an open interrupt; `status` "resolved" carries the response as `payload` and "cancelled" cancels the interaction. The failures of FR-AGT-131 and a request without `resume` while interrupts are open MUST be reported as `RUN_ERROR` with the PSA code and MUST leave the waiting run and its interactions as they were. | P0 | M3 | C |
| FR-AGT-210 | After a resume, the adapter MUST NOT emit `TOOL_CALL_START`, `TOOL_CALL_ARGS` or `TOOL_CALL_END` again for the tool call an interrupt was bound to, and MUST emit `TOOL_CALL_RESULT` against the original `toolCallId`. | P0 | M3 | C |
| FR-AGT-211 | A client that closes the response stream of a running segment MUST cancel the run (FR-AGT-098). A cancel request through another door while the stream is open MUST end the stream with `RUN_FINISHED` and outcome `cancelled`. | P0 | M3 | U |
| FR-AGT-212 | A failure after the stream has opened MUST be sent as `RUN_ERROR` with `message` and `code` (the PSA code). Messages MUST NOT contain stack traces, file paths, keys or endpoint addresses. | P0 | M3 | U |
| FR-AGT-213 | Every host tool call MUST be sent as `TOOL_CALL_START`, `TOOL_CALL_ARGS`, `TOOL_CALL_END` and `TOOL_CALL_RESULT` with the tool's compact JSON result as `content`. An image result MUST be replaced in `content` by a reference (slide ref, deck version and size) and MUST NOT be sent as base64. | P0 | M3 | C |
| FR-AGT-214 | While a run is running and silent the adapter MUST send an SSE comment line at least every 15 s, and it MUST switch off response buffering and compression for the stream and flush after every event. | P0 | M3 | U |
| FR-AGT-215 | When a request asks for A2UI (`forwardedProps.powersharp.a2ui` lists a catalog the host supports), the adapter MUST also send each interaction surface and report surface as `ACTIVITY_SNAPSHOT` with `activityType` "powersharp:a2ui" (section 6.6). The answer MUST still arrive as a resume entry in the response shape of the interaction. | P2 | M6 | C |
| FR-AGT-216 | The adapter MUST serve a capabilities document (protocol version, interaction kinds, tool names, limits and optional features) by GET next to the run endpoint; AG-UI 1.0 defines no wire message for capabilities. The path is the one of the run endpoint with `/capabilities`; the members are `protocolVersion`, `interactionKinds`, `tools`, `limits` and `features`. It needs the same sign-in as the run endpoint. | P2 | M6 | U |
| FR-AGT-217 | Reasoning content from a model MUST NOT be forwarded by default. When a host enables it, it MUST be sent as the AG-UI reasoning events and MUST NOT be stored in the thread. Within a run the model gets its own reasoning back when its service needs that to go on. | P2 | M6 | U |
| FR-AGT-218 | Client tools (FR-AGT-107) MUST be declared in `tools` of the input; a call to one MUST end the segment with `RUN_FINISHED`, outcome success and `pendingToolCallIds`, and its result MUST be accepted as a `tool` message of the next request. | P2 | M6 | C |
| FR-AGT-219 | The adapter MUST answer a request whose `Accept` header excludes `text/event-stream` with 406 and MUST NOT implement the optional protobuf binding in 1.0. | P1 | M3 | U |
| FR-AGT-220 | `context` entries of the input MUST be treated as untrusted data: delimited, budgeted (at most 2,000 tokens reach the model, `ContextBudget.ClientContextTokens`) and limited in total size (default 8 KiB). `forwardedProps` MUST be ignored except for its documented `powersharp` member. | P0 | M3 | U |

### 4.9 A2A adapter

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-250 | `PowerSharp.Agents.A2A` MUST serve A2A 1.0 with the HTTP+JSON binding and the JSON-RPC binding under a configurable base path, with camelCase member names, enumeration values as their ProtoJSON strings and ISO 8601 UTC timestamps. | P1 | M6 | C |
| FR-AGT-251 | The Agent Card MUST be served at `/.well-known/agent-card.json`, generated from the host's configuration: name, description, version, `supportedInterfaces` for both bindings at protocol version "1.0", `capabilities` (`streaming` true, `pushNotifications` false, `extendedAgentCard` false), default input and output modes, the skills of section 5.4 and the security schemes of the hosting application. | P1 | M6 | C |
| FR-AGT-252 | `SendMessage`, `SendStreamingMessage`, `GetTask`, `ListTasks`, `CancelTask` and `SubscribeToTask` MUST be implemented in both bindings. The push-notification configuration operations MUST be answered with `PushNotificationNotSupportedError` and `GetExtendedAgentCard` with `UnsupportedOperationError`, because the card declares neither capability. `SubscribeToTask` MUST be served with GET and with POST in the HTTP+JSON binding: the definition of the protocol (a2a.proto) has GET and its text (section 11.3) has POST. | P1 | M6 | C |
| FR-AGT-253 | A task MUST be a host run: the task ID is the run ID and `contextId` names the thread. A message without `contextId` MUST create a new thread, in the workspace named by `metadata.powersharp.workspaceId` when it is one of the principal's or in a new empty workspace; a message with a `taskId` MUST continue that task only while it is in an interrupted state. The host remembers the runs of a principal in memory (the newest 1,000), so a restart forgets the tasks and keeps the threads. A request that the host refuses (section 5.4, `TASK_STATE_REJECTED`; PSA4108, PSA4109 and PSA4114 as `TASK_STATE_FAILED`) gets a task with an ID of its own and has no run. | P1 | M6 | U |
| FR-AGT-254 | Run states MUST map to task states as SR-AGT-020 says, and `SendMessage` and `SubscribeToTask` on a task in a terminal state MUST be answered with `UnsupportedOperationError`. | P1 | M6 | C |
| FR-AGT-255 | `SendStreamingMessage` and `SubscribeToTask` MUST begin with the `Task` object and then send `statusUpdate` and `artifactUpdate` events derived from the host's events. Text deltas MUST be coalesced into status updates (default at most 4 per second), and the stream MUST close as the specification requires for terminal and interrupted states. A text update carries the whole text of the message up to then under the ID of the message, so that a client replaces what it shows. A client that falls behind loses its stream without a final state and subscribes again. | P1 | M6 | C |
| FR-AGT-256 | A run started over A2A MUST continue when the client disconnects, until it ends, exceeds the unattended limit of FR-AGT-104 or its sign-in ends. `SendMessage` with `returnImmediately` false MUST wait until the task is terminal or interrupted, which the run budget bounds. In the agent server the place of a run is also kept until the request that began it is answered, so that a server that stops still tells the client how its task ended. A run counts against the limits of the hosting application until it rests or has ended, also when no request is open. The application counts through `A2AOptions.Admission`; a refusal is 429 (`RESOURCE_EXHAUSTED`, JSON-RPC -32603), or 503 while it stops. | P1 | M6 | U |
| FR-AGT-257 | Every request MUST carry `A2A-Version`. A missing, empty or unsupported value MUST be answered with `VersionNotSupportedError` that names "1.0"; an absent header means version 0.3 in A2A, which is not served. | P1 | M6 | C |
| FR-AGT-258 | The adapter MUST read activated extensions from `A2A-Extensions` and, for A2UI clients, from `X-A2A-Extensions`, and MUST ignore extension URIs it does not know. | P1 | M6 | C |
| FR-AGT-259 | Of the input parts, `text` parts MUST form the user message and `raw` parts MUST be uploads under FR-AGT-164. A `url` part MUST NOT be fetched by PowerSharp: it is passed to a host-supplied resolver, or rejected with `ContentTypeNotSupportedError` when none is configured. A `data` part MUST be accepted only with a documented media type (section 5.4). | P1 | M6 | U |
| FR-AGT-260 | The final assistant text MUST be the status message of the completed task, and each artifact record MUST be an A2A `Artifact` with a `url` part that points to the authenticated artifact endpoint, or an inline `raw` part when the artifact is smaller than a configurable size (default 1 MiB) and the client accepts its media type. Inline parts are only in the answers to `SendMessage` and `SendStreamingMessage`, and together at most four times the size for one file. Every other answer has `url` parts. | P1 | M6 | C |
| FR-AGT-261 | An interaction MUST put the task into `TASK_STATE_INPUT_REQUIRED` with a status message that has a text part (title and message) and one `data` part of media type `application/vnd.powersharp.interaction+json` per open interaction. The answer MUST be a message with the same `taskId` and a `data` part of media type `application/vnd.powersharp.interaction-response+json`. A text-only reply MAY answer an `input` interaction whose schema has exactly one string field and MUST NOT resolve any other interaction (FR-AGT-142). | P1 | M6 | C |
| FR-AGT-262 | `ListTasks` MUST return only the principal's tasks with the paging rules of the specification (page size 1 to 100, default 50, `nextPageToken` always present), and every operation on a task of another principal MUST be answered with `TaskNotFoundError`. | P1 | M6 | C |
| FR-AGT-263 | `CancelTask` MUST cancel the run (FR-AGT-098) and MUST answer `TaskNotCancelableError` for a task in a terminal state. | P1 | M6 | C |
| FR-AGT-264 | Every A2A request except the request for the Agent Card MUST be authenticated by the hosting application, the card MUST declare the scheme in `securitySchemes` and `securityRequirements`, and an unauthenticated request MUST be answered with 401. | P1 | M6 | U |
| FR-AGT-265 | The gRPC binding, push notifications, Agent Card signing, the extended Agent Card and tenants MUST NOT be advertised in the card in 1.0, and a request that names a `tenant` MUST be rejected as an invalid request. An empty `tenant` is the ProtoJSON default and the same as none. | P1 | M6 | C |
| FR-AGT-266 | `historyLength` MUST limit the messages returned from the stored thread, and `referenceTaskIds` MUST be used as context only when they name tasks of the same principal. | P2 | M6 | U |

### 4.10 A2UI surfaces

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-300 | `PowerSharp.Agents` MUST generate A2UI 1.0 messages for each interaction kind and for the report surfaces (lint findings, outline preview, export ready) in deterministic code: the same input gives the same bytes. A model MUST NOT write or alter a surface. | P1 | M6 | U |
| FR-AGT-301 | Surfaces MUST use only the basic catalog (`https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json`), MUST carry `"version": "1.0"` in every message, MUST have exactly one `root` component, MUST bind values through the data model, and MUST validate against the published A2UI schemas. | P1 | M6 | C |
| FR-AGT-302 | Text from a deck, an upload or a model MUST enter a surface only as string values of the data model, never as component structure, component IDs, action names or function calls. Surfaces MUST NOT use renderer functions, the Video or AudioPlayer components, or URLs of other hosts. The names of the fields of an input question are identifiers that the host has checked; they are the only foreign names in binding paths, and labels and choices stay in the data model. | P1 | M6 | U |
| FR-AGT-303 | Interaction surfaces MUST name their actions `powersharp.resolve` and `powersharp.cancel` and MUST carry the interaction ID and the response object in the action context. The host MUST convert an A2UI `action` message into an interaction response and validate it exactly like a native response (FR-AGT-131). A report surface MUST have no action that changes anything. An approval and an outline review have an action to approve and one to decline, both `powersharp.resolve`, and no `powersharp.cancel`, because declining is the answer that tells the agent why; input and choice questions have `powersharp.cancel`. Renderers return a number as text and a selection as a list of one value: the host reads both by the schema of the field, leaves an empty optional field out, and then validates as always. | P1 | M6 | U |
| FR-AGT-304 | Every surface MUST set accessibility labels on its inputs and actions and MUST have a plain-text equivalent that is sent with it on every door. | P1 | M6 | U |
| FR-AGT-310 | When the A2UI extension is active and a message carries `metadata["a2uiRendererCapabilities"]` for version "1.0" with the basic catalog among `supportedCatalogIds`, the A2A adapter MUST add a `data` part whose `data` is the array of A2UI messages, marked as `application/a2ui+json` in `mediaType` and in `metadata["mimeType"]`. It MUST NOT send such a part otherwise, and MUST accept either marking on input. | P1 | M6 | C |
| FR-AGT-311 | The Agent Card MUST then declare the extension `https://a2ui.org/a2a-extension/a2ui/v1.0` in `capabilities.extensions` with `required` false and the parameters `supportedCatalogIds` (the basic catalog) and `acceptsInlineCatalogs` false. | P1 | M6 | C |

### 4.11 MCP Apps deck viewer document

Section 6.9 describes the document. [39](39-ai-services-mcp.md) FR-AIS-230 to FR-AIS-232 link it to the MCP tools.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-330 | The deck viewer MUST be built from a dedicated entry of `apps/web` into one self-contained HTML file (scripts, styles and icons inlined, no request to any other host) by a reproducible build, and MUST be at most 300 KiB before compression. | P1 | M6 | C |
| FR-AGT-331 | The viewer MUST implement the view side of MCP Apps 2026-01-26: `ui/initialize`, `ui/notifications/initialized`, the tool-input, tool-result, tool-cancelled and host-context-changed notifications, an answer to `ui/resource-teardown`, and `ui/notifications/size-changed` when its size changes. | P1 | M6 | U |
| FR-AGT-332 | The viewer MUST show the slide strip, the current slide image, the lint findings and what the last tool call changed, taking its data only from the tool result and from `resources/read` and read-only `tools/call` requests that the host proxies. | P1 | M6 | U |
| FR-AGT-333 | The viewer MUST NOT call a tool that changes, saves or exports a deck, MUST NOT send `ui/message` without a click by a person, and MUST send the selection (deck handle, slide ref, element refs) with `ui/update-model-context` only after a person selects something. | P1 | M6 | U |
| FR-AGT-334 | The viewer MUST follow the host's theme, style variables, locale, display mode and container dimensions with built-in fallbacks, and MUST meet the accessibility rules of FR-AGT-420. | P1 | M6 | U |
| FR-AGT-335 | The viewer MUST treat everything it receives as untrusted: text only through text nodes, images only as `data:` URLs made from the results of `render_slide` (section 6.9; the default policy of MCP Apps allows no `blob:` images), no `eval`, no event-handler strings, and a `Content-Security-Policy` meta element at least as strict as the MCP Apps default. | P1 | M6 | U |
| FR-AGT-336 | The generated file MUST be committed in the `PowerSharp.Mcp` project with a header comment that names its build version, the digest of its sources and lock file, and the tool versions (never a commit ID, which would change the file when it is committed), and the `web` workflow MUST fail when it differs from a fresh build (FR-AIS-232). | P1 | M6 | C |

### 4.12 Agent server application

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-350 | `apps/agent-server` (project `PowerSharp.AgentServer`) MUST be an ASP.NET Core application that hosts the AG-UI endpoint (`/agui`), the REST API (`/api/v1`, section 5.6), the web app's static files (`/`) and, when enabled, the MCP endpoint (`/mcp`) and the A2A endpoints (`/a2a` and `/.well-known/agent-card.json`). MCP and A2A MUST be off until the configuration enables them. | P0 | M3 | U |
| FR-AGT-351 | The REST API MUST offer the resources of section 5.6 and nothing that a tool or operation does not offer: every endpoint that changes a deck MUST end in `ApplyUserEditAsync` or another host call of section 4.7. | P0 | M3 | U |
| FR-AGT-352 | REST errors MUST be RFC 9457 problem documents (`application/problem+json`) with `type`, `title`, `status`, the PS or PSA `code` and, for rejected operations, the error array of [38](38-ai-agent-interface.md) §6.3. They MUST NOT contain stack traces, file paths or secrets. | P0 | M3 | U |
| FR-AGT-353 | The server MUST authenticate every request except health checks, the static files, the protected-resource metadata of FR-AGT-354 (RFC 9728 needs it without a token) and the Agent Card, in one of two modes: bearer tokens validated with the JWT validator of FR-AIS-124 (signature, issuer, audience, expiry), with the principal taken from a configurable claim (default `sub`); or loopback single-user mode, in which the server creates a random token of at least 256 bits at start-up, prints the address with the token in the URL fragment once, and requires that token as a bearer token. Binding to a non-loopback address without the first mode MUST fail at start-up. An address that other machines can reach also needs TLS, in the server or in a proxy that the configuration names (`Tls:TerminatedByProxy`). | P0 | M3 | U |
| FR-AGT-354 | In bearer-token mode the server MUST publish protected-resource metadata (RFC 9728), MUST answer a missing or invalid token with 401 and a `WWW-Authenticate` header, and MUST enforce configurable scopes per group (read, write, export) with 403 and `insufficient_scope`, as FR-AIS-123 and FR-AIS-125 do for MCP. | P1 | M3 | U |
| FR-AGT-355 | The server MUST check `Origin` against its configured origins and `Host` against an allow-list on every request, MUST NOT use cookies or any other ambient credential, MUST NOT enable CORS unless origins are configured, and MUST NOT accept a token in a query string. | P0 | M3 | U |
| FR-AGT-356 | Responses MUST carry `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Cross-Origin-Opener-Policy: same-origin` and `Cross-Origin-Resource-Policy: same-origin`, and the web app's documents MUST carry the `Content-Security-Policy` of section 8.2 and, over TLS, `Strict-Transport-Security`. | P0 | M3 | U |
| FR-AGT-357 | Artifacts MUST be served with `Content-Disposition: attachment`, their stored media type and `Cache-Control: private, no-store`. Slide images MUST be served with `Cache-Control: private`, and with `immutable` when the URL names the slide `rev` and the loaded deck, because `rev` starts again when a deck is loaded again. Uploaded SVG, HTML and XML MUST never be served inline from the application's origin. | P0 | M3 | U |
| FR-AGT-358 | The server MUST enforce configurable limits: request body size per endpoint, concurrent runs per principal (default 2) and in total, open event streams per principal (default 8), requests per minute per principal, workspaces per principal (default 50) and the upload limits of FR-AGT-164. A request over a limit MUST be answered with 413 or 429 and, where it applies, `Retry-After`. The limit on workspaces is kept by the host (`AgentHostLimits.MaxWorkspacesPerPrincipal`), because a run with a new thread ID makes a workspace too (FR-AGT-204). | P0 | M3 | U |
| FR-AGT-359 | The server MUST build its `IChatClient` through a factory that a deployer can replace in code, and MUST include one built-in client for the OpenAI-compatible chat-completions wire format (streaming and tool calls) against a configured base address, model name and key. That client MUST have no default address, MUST live in the application only and MUST NOT be part of any package (D-110). | P0 | M3 | U |
| FR-AGT-360 | Without a configured model the server MUST still start and serve everything that needs no model (workspaces, canvas, user edits, exports), and MUST answer run requests with `PSA4109`. | P0 | M3 | U |
| FR-AGT-361 | Secrets (the model key, token-validation settings, the loopback token) MUST come from configuration providers and MUST NOT be logged, returned by an endpoint, sent to the browser or put into a problem document. `GET /api/v1/config` MUST return only what a front end needs: authentication mode, authority and client ID, limits, enabled doors, the model's display name and the server version. It also returns the export formats. | P0 | M3 | U |
| FR-AGT-362 | The server MUST export the JSON Schemas of its REST contracts, of `AgentUiState` and of the interaction payloads and responses with a command-line switch, and a test MUST fail when the copies checked into `apps/web` differ from a fresh export. | P0 | M3 | C |
| FR-AGT-363 | The workspace event stream (`GET /api/v1/workspaces/{id}/events`) MUST be server-sent events with the sequence number as event ID and replay from `Last-Event-ID` (FR-AGT-052). It MUST be readable with a bearer token in the `Authorization` header, so clients use a streaming `fetch` and not `EventSource`. | P0 | M3 | U |
| FR-AGT-364 | The server MUST offer liveness and readiness checks (`/healthz`, `/readyz`: stores writable, model configured), and on shutdown MUST stop accepting runs, cancel running runs after a deadline (default 20 s), save every workspace with unsaved changes and release the data-root lock. `/readyz` answers 503 with `missing` "model" when no model is configured. | P0 | M3 | U |
| FR-AGT-365 | When the MCP endpoint is enabled it MUST use the same authentication and principals, the host's session provider (FR-AGT-023), a tool set without file-path tools (decks are opened and saved as workspaces only), and the host's impact policy to decide which calls need approval through MCP elicitation (FR-AIS-114). An `undo` call through MCP MUST be refused, and nothing reverted, unless the change it would revert was made through MCP for the same principal and is still the latest change of the deck (the rule of FR-AGT-515 for a door without runs). The absent tools are `open_presentation`, `create_presentation`, `save_presentation`, `close_presentation`, `build_from_outline` and `export_presentation`. A client that cannot show a form gets a refusal for a change that needs approval. A subscription counts as an event stream of the principal and ends with the server. The challenge names the protected-resource document of the server (D-165). | P1 | M3 | U |
| FR-AGT-366 | Logs and telemetry of the server MUST identify principals, workspaces and runs by ID only and MUST NOT contain deck text, prompts, responses, file names, tokens or keys unless `LogContent` is set. | P0 | M3 | U |
| FR-AGT-367 | Release assets MUST include an archive with the server and the built web app (framework-dependent, and self-contained for the Tier 1 RIDs) with checksums, an SBOM that covers both the .NET and the npm packages, third-party notices and provenance; the documentation MUST include a container image recipe. | P1 | M7 | C |
| FR-AGT-368 | The documentation MUST include a deployment guide (bearer tokens with an OpenID Connect provider, a reverse proxy that does not buffer streams, TLS, the data root and backups, model configuration), a summary of the threat model and upgrade notes. | P1 | M7 | M |
| FR-AGT-369 | The server MUST have a command-line verb that lists and deletes all stored data of one principal. `--principal-data <ID>` lists; `--delete-all-of-it` with it deletes. The server MUST NOT run on the same data root meanwhile. | P2 | M7 | U |

### 4.13 Web app

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-400 | `apps/web` MUST be a Svelte 5 and TypeScript single-page application built by Vite to static files: no server-side rendering, no SvelteKit, no Node.js at run time, TypeScript in strict mode, and hash-based routing written in the repository (D-104). | P0 | M3 | C |
| FR-AGT-401 | The web app's run-time npm dependencies MUST be limited to the allow-list of [02](02-platform-build-packaging.md) §2.4 (D-109). Chat, canvas, forms, routing, state handling and Markdown rendering MUST be written in the repository. | P0 | M3 | C |
| FR-AGT-402 | The web app MUST talk to the deck agent only through an internal `AgentTransport` interface. Its default implementation MUST wrap the official AG-UI client (`@ag-ui/client`); when that package fails the npm policy, an implementation written in the repository MUST take its place without a change to the rest of the app. | P0 | M3 | U |
| FR-AGT-403 | The web app MUST list the principal's workspaces and let a person create one (empty, from a template, from an uploaded deck), rename it, download its deck and delete it after an explicit confirmation. | P0 | M3 | U |
| FR-AGT-404 | The chat MUST show streamed assistant text, tool activity as collapsed steps with a summary in words, failures with their code and hint, the run's state and usage, and a stop control that cancels the run. | P0 | M3 | U |
| FR-AGT-405 | The canvas MUST show the current slide as a raster image fetched at the size it is displayed (device pixel ratio included), with zoom and fit, and MUST let a person select elements by pointer through the hit map and by keyboard through a list of the slide's elements. Repeated clicks at one point MUST cycle through the entries under it from the top down. | P0 | M3 | U |
| FR-AGT-406 | The slide strip MUST show a thumbnail, index, title and hidden mark per slide, mark the current slide, follow `focus` while a run is active unless the person has navigated away, and fetch an image again only when the slide's `rev` changes. | P0 | M3 | U |
| FR-AGT-407 | The web app MUST render each interaction kind with its own Svelte component: an approval with the host's summary and the before and after images, an outline review in which titles and bullets can be edited and slides removed or reordered, input as a form generated from the flat schema, and a choice. A person MUST be able to approve, decline with a comment, or cancel, and the time left before expiry MUST be visible. | P0 | M3 | U |
| FR-AGT-408 | Undo and redo MUST be offered while the state allows them, and MUST go through the host as user edits. | P0 | M3 | U |
| FR-AGT-409 | A person MUST be able to attach files by button and by drag and drop, start an export in every format the server reports, and download artifacts and the deck. | P0 | M3 | U |
| FR-AGT-410 | The web app MUST keep one state store that is fed only by state snapshots and patches from the server (the AG-UI stream and the workspace event stream), MUST ignore an update whose `seq` it already has, MUST reload the state on a gap, and MUST NOT derive facts about the deck on its own. | P0 | M3 | U |
| FR-AGT-411 | The current slide, the selection and the view MUST be sent as the `client` member with every run request and shown in the composer as removable chips, so that a person sees what the agent is told they are pointing at. | P0 | M3 | U |
| FR-AGT-412 | Assistant text MUST be rendered by a Markdown-subset renderer written in the repository that builds DOM nodes and never uses `{@html}` or `innerHTML`. Links MUST be limited to `https:` and `mailto:`, opened in a new tab with `rel="noopener noreferrer"`, and element refs in the text MUST become controls that select the element. | P0 | M3 | U |
| FR-AGT-413 | In bearer-token mode the web app MUST sign in with the OpenID Connect authorization-code flow with PKCE against the configured authority and MUST keep tokens in memory only, never in `localStorage`, `sessionStorage` or cookies. In loopback mode it MUST read the token from the URL fragment once, MUST remove it from the address bar and history, and MAY keep it in `sessionStorage` for that tab only. | P0 | M3 | U |
| FR-AGT-414 | Slide images, thumbnails, previews and artifacts MUST be fetched with the bearer token in a header and shown through `blob:` URLs that are revoked when replaced. A token MUST NOT appear in any URL. | P0 | M3 | U |
| FR-AGT-415 | A lost connection MUST be shown, the workspace event stream MUST reconnect with replay, and a failed request or run MUST always be shown with its code; nothing may fail silently. | P0 | M3 | U |
| FR-AGT-420 | The web app MUST meet WCAG 2.2 level AA: everything operable by keyboard, including selection and reordering; focus kept inside dialogs and returned afterwards; streamed text and run status announced through polite live regions without flooding; contrast, target size, reflow at 320 CSS pixels, 200% zoom and reduced motion. | P0 | M3 | U, M |
| FR-AGT-421 | User-interface text MUST come from message catalogs (English ships), `lang` and `dir` MUST be set, layout MUST use logical properties so that right-to-left locales work, and dates and numbers MUST be formatted with `Intl`. A request to a model is versioned English text (`*Requests.vN.ts`) and no text of the interface. | P1 | M6 | U |
| FR-AGT-422 | The web app MUST follow the system's light or dark preference, MUST define its design tokens as CSS custom properties, and MUST be usable from 360 CSS pixels wide (panels stack) to a large desktop window. | P1 | M3 | M |
| FR-AGT-430 | Quick edits MUST each be one operations batch sent as a user edit with the version guard: editing the text of a text shape, moving and resizing by handles and by keyboard, deleting an element, editing alt text and notes, and reordering, duplicating, deleting, hiding and adding slides. After each edit the canvas MUST show the server's render; a drag preview MAY be drawn by the client until the server answers. Handles are offered for one selected element on the slide itself; a member of a group has the dialog for text and description only. A dialog with numbers does what dragging does. | P1 | M6 | U |
| FR-AGT-431 | A lint panel MUST list findings by severity and slide, select the element of a finding, apply a finding's `suggestedOps` as a user edit, and start a run that asks the agent to fix a finding. | P1 | M6 | U |
| FR-AGT-432 | A version view MUST list the changes of the workspace with origin, time and a summary, undo to a chosen point, create named checkpoints, restore snapshots (FR-AGT-030) and show a before and after comparison made with `RenderDiff`. | P1 | M6 | U |
| FR-AGT-433 | Several tabs or devices of one principal on the same workspace MUST stay in step through the workspace event stream, and a conflicting edit MUST be refused by its version guard and shown, never silently overwritten. A dialog that is open when its element changes keeps what the person wrote, shows the text of the deck beside it and replaces it only when the person asks for that. | P1 | M6 | U |
| FR-AGT-434 | The outline review MUST also offer drag-and-drop reordering, slide kinds, notes and adding slides. | P1 | M6 | U |
| FR-AGT-435 | An interaction or report whose kind the app has no component for MUST be rendered from its A2UI surface with the official A2UI web-component renderer, loaded only when needed; its actions MUST be converted to interaction responses. Known kinds MUST NOT use it. Until the owner has decided about the package of that renderer (D-170), the plain-text equivalent of the surface (FR-AGT-304) is shown, with a form when the response schema is flat. The app asks for surfaces with every request (FR-AGT-215) and takes that text from the stream; after a reload it has only the title and the message, because `GET .../interactions/{id}` does not carry the text. | P2 | M6 | U |
| FR-AGT-436 | The web app MUST offer the model-powered features of FR-AGT-105 as commands (generate from sources, alt text, notes, translate into a new workspace, review, ask), each starting a run with a versioned request text. | P1 | M6 | U |
| FR-AGT-437 | The web app MUST show the steps of the agent's plan (section 12, `update_plan`) with their status. | P2 | M6 | U |
| FR-AGT-438 | The web app MAY offer a static full-screen view of the slide images with next and previous. It MUST NOT play animations, transitions or media: it is not a slide show player. A dialog of the view opens after the browser has answered the request for the whole screen, because in WebKit the page would cover a dialog that was open before. | P2 | M6 | M |

## 5. Serialization mapping

### 5.1 Agent events

| Event | Carries |
|---|---|
| `RunStarted` | Thread ID, run ID, channel, whether the segment starts or resumes the run |
| `TextStarted`, `TextDelta`, `TextEnded` | Message ID and text of an assistant message |
| `ToolCallStarted`, `ToolCallArgs`, `ToolCallEnded`, `ToolCallResult` | Tool call ID, tool name, argument JSON as it streams, and the compact result |
| `StepStarted`, `StepFinished` | Step name (for example `lint`, `render`, a feature phase) |
| `StateSnapshot`, `StateDelta` | The state, or the patch of section 6.3 |
| `MessagesSnapshot` | The stored thread |
| `InteractionRequested`, `InteractionResolved` | The interaction, or its ID and outcome |
| `ArtifactCreated` | The artifact record |
| `RunFinished` | Outcome: `completed`, `waiting` (with the open interactions) or `cancelled`; usage; the IDs of the calls that wait for the client (`PendingToolCallIds`) |
| `RunFailed` | PSA code and message |

### 5.2 `AgentUiState`

```json
{
  "schemaVersion": 1,
  "seq": 412,
  "workspace": { "id": "w_9f…", "title": "Q3 review", "version": 87, "etag": "…", "slideSize": { "widthEmu": 12192000, "heightEmu": 6858000 },
                 "canUndo": true, "canRedo": false, "saved": true, "error": null },
  "slides": [ { "ref": "slide:256", "index": 1, "title": "Q3 review", "hidden": false, "layout": "Title Slide", "rev": 80,
                "lint": { "error": 0, "warning": 1, "info": 0 } } ],
  "run": { "id": "r_41…", "threadId": "t_7c…", "state": "waiting", "channel": "agui", "startedAt": "2026-12-05T10:15:30Z",
           "usage": { "modelCalls": 3, "toolCalls": 7, "inputTokens": 18234, "outputTokens": 912 }, "versions": [85, 86, 87] },
  "interactions": [ { "id": "i_c2…", "kind": "approval", "title": "Delete 3 slides?", "expiresAt": "2026-12-05T10:46:02Z", "toolCallId": "call_7" } ],
  "lint": { "counts": { "error": 0, "warning": 4, "info": 9 }, "truncated": false,
            "top": [ { "code": "PSL3820", "severity": "warning", "ref": "slide:258/shape:4", "message": "Text overflows its shape" } ] },
  "artifacts": [ { "id": "a_03…", "name": "q3-review.pdf", "mediaType": "application/pdf", "size": 482113, "version": 87 } ],
  "plan": null,
  "focus": { "slide": "slide:258", "refs": ["slide:258/shape:4"] }
}
```

`index` starts at 1. `plan` is null or `{ "steps": [ { "text": "…", "status": "pending" } ] }` with at most 12 steps, whose status is `pending`, `active` or `done`. `focus.refs` has at most 20 refs. `title`, `layout`, `toolCallId` and the `version` of an artifact are left out when there is no value. `run` is null when no run is running or waiting and no run has ended since the workspace was loaded. Lint messages come from the catalog templates. The `client` member that a client sends has the shape `{ "currentSlide": "slide:258", "selection": ["slide:258/shape:4"], "view": { "zoom": 1.0 } }`.

### 5.3 AG-UI

| Host | AG-UI 1.0 |
|---|---|
| `RunStarted` | `RUN_STARTED` with `threadId`, the request's `runId` and `protocolVersion` |
| `TextStarted`, `TextDelta`, `TextEnded` | `TEXT_MESSAGE_START` (role `assistant`, the stored message ID), `TEXT_MESSAGE_CONTENT` (`delta`, never empty), `TEXT_MESSAGE_END` |
| `ToolCallStarted`, `ToolCallArgs`, `ToolCallEnded`, `ToolCallResult` | `TOOL_CALL_START` (`toolCallId`, `toolCallName`, `parentMessageId`), `TOOL_CALL_ARGS` (`delta`), `TOOL_CALL_END`, `TOOL_CALL_RESULT` (`messageId`, `toolCallId`, `content`) |
| `StepStarted`, `StepFinished` | `STEP_STARTED`, `STEP_FINISHED` with the same `stepName` |
| `StateSnapshot`, `StateDelta` | `STATE_SNAPSHOT` (`snapshot`), `STATE_DELTA` (`delta`: RFC 6902 operations) |
| `MessagesSnapshot` | `MESSAGES_SNAPSHOT` with the thread as `user`, `assistant` (with tool calls) and `tool` messages |
| `ArtifactCreated` | `CUSTOM` with name `powersharp.artifact` and the record as value; the record is also in the state |
| `RunFinished` completed | `RUN_FINISHED` with outcome `success` and `usage` |
| `RunFinished` waiting | `STATE_SNAPSHOT`, `MESSAGES_SNAPSHOT`, then `RUN_FINISHED` with outcome `interrupt` |
| `RunFinished` cancelled | `RUN_FINISHED` with outcome `cancelled` |
| `RunFailed` | `RUN_ERROR` with `message` and `code` |

A part of a user message whose source is `{"type":"file","provider":"powersharp","value":"<upload ID>"}` names an upload of the workspace. A part with any other source, or with an ID that the workspace does not have, is skipped. In `MESSAGES_SNAPSHOT` uploads are sent back as `document` parts of the same form.

| Interaction | Interrupt |
|---|---|
| ID, message, response schema, expiry | `id`, `message`, `responseSchema`, `expiresAt` |
| `approval`, `outlineReview` | `reason` `tool_call`, `toolCallId`, `metadata["ag-ui:tool-execution"]` "server" |
| `input` | `reason` `input_required` |
| `choice` | `reason` `confirmation` |
| Kind, title and payload | `metadata.powersharp` |
| Response, cancellation | Resume entry with `interruptId`, `status` `resolved` and the response as `payload`, or `status` `cancelled` |

### 5.4 A2A

| Run state | Task state |
|---|---|
| Accepted, not yet started | `TASK_STATE_SUBMITTED` |
| `running` | `TASK_STATE_WORKING` |
| `waiting` | `TASK_STATE_INPUT_REQUIRED` |
| `completed` | `TASK_STATE_COMPLETED` |
| `failed` | `TASK_STATE_FAILED` |
| `cancelled` | `TASK_STATE_CANCELED` |
| Refused before it started (a run is already active, a limit, policy) | `TASK_STATE_REJECTED` |

`TASK_STATE_AUTH_REQUIRED` is not used: authentication happens before a task exists.

Skills in the Agent Card (each with `id`, `name`, `description`, `tags` and examples): `create-deck` (a deck from a prompt, an outline or source documents), `edit-deck` (changes to an existing deck by request), `review-deck` (lint, accessibility and content findings, with fixes on request), `convert-deck` (export to PDF, images and the other registered formats).

Media types of `data` parts: `application/vnd.powersharp.interaction+json` (ID, kind, title, message, response schema, expiry, payload), `application/vnd.powersharp.interaction-response+json` (interaction ID, status, payload) and `application/a2ui+json` (FR-AGT-310).

### 5.5 Errors across the doors

| Code | Host API | AG-UI | A2A | REST |
|---|---|---|---|---|
| `PSA4101` | Exception | 404 before the stream | `TaskNotFoundError` for a task; otherwise an invalid-params error | 404 |
| `PSA4102` | Exception | 409 before the stream | Task in `TASK_STATE_REJECTED` | 409 |
| `PSA4103` | Exception | `RUN_ERROR` | Task stays `TASK_STATE_INPUT_REQUIRED`, with a message | 409 |
| `PSA4104` | Exception | `RUN_ERROR` | Invalid-params error | 404 |
| `PSA4105` | Exception | `RUN_ERROR` | Task in `TASK_STATE_CANCELED` | 410 |
| `PSA4106` | Exception | `RUN_ERROR` | Task stays `TASK_STATE_INPUT_REQUIRED`, with a message | 422 |
| `PSA4107` | Tool result to the model | Tool result | Tool result | — |
| `PSA4108` | `RunFailed` | `RUN_ERROR` | `TASK_STATE_FAILED` | — |
| `PSA4109` | `RunFailed` | `RUN_ERROR`, or 503 before the stream | `TASK_STATE_FAILED` | 503 |
| `PSA4110` | Exception | 400 or 413 before the stream | Invalid-params error, or `ContentTypeNotSupportedError` for a media type | 400, 413 |
| `PSA4111` | Tool result to the model | Tool result | Tool result | — |
| `PSA4112` | Exception | — | `ContentTypeNotSupportedError` | 415, 413 |
| `PSA4113` | — | 400 before the stream | `VersionNotSupportedError` | — |
| `PSA4114` | Exception, state | `RUN_ERROR` | `TASK_STATE_FAILED` | 500, 507 |

### 5.6 REST resources of the agent server

All under `/api/v1`, JSON unless noted, authenticated, and scoped to the principal.

| Method and path | Purpose |
|---|---|
| `GET /config` | Non-secret settings (FR-AGT-361) |
| `GET /templates` | The templates the server offers (ID and name), read from a configured directory at start-up |
| `GET /workspaces`, `POST /workspaces` | List; create (empty, from a template ID, from an upload) |
| `GET`, `PATCH`, `DELETE /workspaces/{id}` | Metadata; rename; delete |
| `GET /workspaces/{id}/state` | State snapshot |
| `GET /workspaces/{id}/events` | Workspace event stream (changes and state updates, SSE) |
| `GET /workspaces/{id}/deck` | The deck as PPTX (FR-AGT-032) |
| `GET /workspaces/{id}/slides/{slideId}/image` | Slide image; query: width, height, `rev`, `deck` (the part of the ETag of the deck before the hyphen, new each time a deck is loaded), format |
| `GET /workspaces/{id}/slides/{slideId}/hitmap` | Hit map for the same size; query: scope |
| `GET /workspaces/{id}/slides/{slideId}/view` | `DeckView` of the slide; query: detail (M6) |
| `GET /workspaces/{id}/lint` | Lint findings with their `suggestedOps`; query: slide, severity, offset, limit (M6) |
| `GET /workspaces/{id}/changes` | The changes of the workspace, newest first; query: offset, limit (M6) |
| `GET /workspaces/{id}/slides/{slideId}/diff` | Before and after image of the slide; query: `fromVersion` or `snapshot`, width, height (M6) |
| `POST /workspaces/{id}/operations` | User edit: the operations envelope of [38](38-ai-agent-interface.md) with a required `ifMatchVersion` |
| `POST /workspaces/{id}/undo`, `/redo`, `/checkpoints` | History |
| `GET /workspaces/{id}/snapshots`, `POST /workspaces/{id}/snapshots/{snapshot}/restore` | Snapshots (M6); the body is `restore-request` with `ifMatchVersion` |
| `POST /workspaces/{id}/files` | Upload: the body is the file, its name comes in `Content-Disposition`, because addresses end up in logs |
| `POST /workspaces/{id}/exports` | Start an export; the result is an artifact |
| `GET /workspaces/{id}/artifacts`, `GET /workspaces/{id}/artifacts/{artifactId}` | List; download |
| `GET /workspaces/{id}/interactions/{interactionId}`, `…/previews/{n}` | Full interaction; approval preview image |
| `GET`, `POST /workspaces/{id}/threads`, `GET`, `DELETE /workspaces/{id}/threads/{threadId}` | Threads |
| `POST /runs/{runId}/cancel` | Cancel a run |

Query strings carry sizes, formats and revisions only: never a token, a title or deck text.

### 5.7 File-system store layout

```
<data root>/
  lock                                   exclusive lock (FR-AGT-031)
  principals/<sha256 of principal ID, hex>/
    principal.json                       principal ID and display name
    workspaces/<workspace ID>/
      workspace.json                     title, times, deck version, store schema version
      deck.pptx                          the deck (written atomically)
      oplog.jsonl                        operation log ([40] EN-14)
      threads/<sha256 of thread ID, hex>.json
      uploads/<upload ID>/content, meta.json
      artifacts/<artifact ID>/content, meta.json
      snapshots/<n>.pptx, <n>.json       (M6)
```

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-AGT-001 | Host events MUST map to AG-UI events as the first table of section 5.3 says, and no AG-UI event MAY be sent that is not derived from a host event or the state. | P0 | M3 | C |
| SR-AGT-002 | Interactions MUST map to AG-UI interrupts and resume entries as the second table of section 5.3 says. | P0 | M3 | C |
| SR-AGT-003 | Tool results in `TOOL_CALL_RESULT` and in `MESSAGES_SNAPSHOT` MUST be the tool's compact JSON as text, truncated by the budget rules of FR-AIS-102. | P0 | M3 | C |
| SR-AGT-010 | `AgentUiState` MUST serialize with the member names and shapes of section 5.2, camelCase, with `schemaVersion`, refs in canonical form and no null-valued optional member inside array items. | P0 | M3 | U |
| SR-AGT-011 | Approval responses MUST have the shape `{ "approved": boolean, "comment"?: string }`, outline-review responses `{ "approved": boolean, "editedArgs"?: { "outline": DeckOutline }, "comment"?: string }`, choice responses `{ "choice": string }`, and input responses an object that matches the flat schema of the question. | P0 | M3 | U |
| SR-AGT-020 | Run states MUST map to A2A task states as the table of section 5.4 says, and `TASK_STATE_AUTH_REQUIRED` MUST NOT be used. | P1 | M6 | C |
| SR-AGT-021 | Thread messages MUST map to A2A messages with `ROLE_USER` and `ROLE_AGENT`, the thread's message IDs, `contextId` and `taskId`; artifact records MUST map to `Artifact` with `artifactId`, `name`, `description` and one part with `mediaType` and `filename`. | P1 | M6 | C |
| SR-AGT-022 | Interactions and their responses MUST be carried over A2A in `data` parts with the media types of section 5.4. | P1 | M6 | C |
| SR-AGT-030 | PSA41xx errors MUST be reported on each door as the table of section 5.5 says, with the JSON-RPC codes and HTTP statuses that A2A 1.0 §5.4 assigns to its errors. | P0 | M3–M6 | U |
| SR-AGT-031 | The REST API MUST use the paths and methods of section 5.6, camelCase JSON, and a `v1` path segment that changes only with a breaking change. | P0 | M3 | U |
| SR-AGT-040 | The file-system stores MUST use the layout of section 5.7, with directory names made only from server-generated IDs and SHA-256 digests. | P0 | M3 | U |
| SR-AGT-041 | A workspace deck MUST be stored as PPTX. A deck uploaded in another format MUST be converted when the workspace is created, and the original kept as an upload. | P0 | M3 | R |
| SR-AGT-042 | Store files MUST carry a schema version; a file with a newer version than the host knows MUST fail to load with `PSA4114` and MUST NOT be rewritten. | P0 | M3 | U |

## 6. Behaviour and algorithms

### 6.1 Run lifecycle

| From | Event | To | What the host does |
|---|---|---|---|
| — | A run request is accepted | `running` | Appends the user message to the thread, emits `RunStarted` and a state snapshot, starts the loop |
| `running` | The model answers without tool calls | `completed` | FR-AGT-102 |
| `running` | A tool call needs approval or review, or the model calls `ask_user` | `waiting` | Saves the workspace and the thread, emits `InteractionRequested` and `RunFinished` (waiting) |
| `waiting` | One resume call answers every open interaction | `running` | Validates the answers, applies or declines, emits `RunStarted` (resumed) and continues the loop |
| `waiting` | Expiry or cancel | `cancelled` | Closes the interactions; the deck is unchanged |
| `running` | Cancel, or the subscriber of an AG-UI segment goes away | `cancelled` | FR-AGT-098 |
| `running` | Budget exceeded, model failure after retries, store failure | `failed` | Emits `RunFailed` with the code; committed changes stay |

One turn of the loop: build the context (section 6.5), call the model with streaming, emit its text as it arrives, then handle its tool calls in the order the model gave them. Mutating calls run one at a time. Read-only calls MAY run concurrently under the reader lock, but their events are emitted in call order, so the event stream is deterministic.

When a call needs an interaction, the host first executes the calls before it and then waits. After the answer it goes on with the remaining calls of that turn. If the answer is a decline, the remaining mutating calls of that turn are not executed and are answered to the model with the decline, because the model planned them on the assumption that the declined call would run.

The host opens one interaction at a time in 1.0. The rules are written for several because AG-UI and A2A allow several.

A run does not survive a restart of the host in 1.0 (section 6.8).

### 6.2 Thread reconciliation: why the server keeps the history

AG-UI 1.0 says that an agent treats the `messages` of a request as the complete history. PowerSharp deliberately does not, for four reasons: a client could add an `assistant` or `system` message that claims an approval was given; tool results contain deck data and must not be forgeable; the same thread is visible through A2A and MCP, where no client sends history; and a long history would have to be validated again on every request.

Algorithm for a request (S is the stored thread, C the client's `messages` without `activity` and `reasoning` messages):

1. The rewind position p is the length of the longest prefix in which C and S have the same message IDs. Only IDs are compared; the content of a matched message is always taken from S.
2. If S has messages after p, they are detached: kept in the store for the record and left out of the model's context from now on. The deck is not touched.
3. After p, C may contain new `user` messages, which are appended (a client-chosen message ID is kept when it is unique in the thread), and `tool` messages, which are accepted only as results of client-tool calls that are pending in the thread. A message of any other role after p is dropped and never reaches a model.
4. A request must bring exactly one of: at least one new `user` message, a `resume` array, or the results of every pending client-tool call. Anything else is rejected with `PSA4110`.
5. If the stored thread now differs from C in count or IDs, the adapter sends `MESSAGES_SNAPSHOT` after `RUN_STARTED`, so the client shows what the server has.

A client that follows AG-UI and sends its whole history never notices the difference. A client that sends only its new message rewinds the thread to the beginning, which is what that request means in AG-UI; it loses the model's memory of the conversation and nothing else.

### 6.3 State patches

The patch from an old state to a new one is computed as follows, and contains only `add`, `remove` and `replace`:

1. The first operation replaces `/seq`.
2. Objects are compared member by member in the order of the schema. Equal members produce nothing. Two objects are compared recursively. A member that appears or disappears produces `add` or `remove`. Anything else produces `replace` of the member.
3. Arrays (`slides`, `interactions`, `artifacts`, `lint.top`, `run.versions`): the items that both arrays have at their start and at their end stay. Between them, items are compared by position and a differing item is replaced as a whole; what the old array has more there is removed, and what the new one has more is added at its place, with the path ending in `/-` at the end of the array. When the lengths differ and these operations are longer than the new array, the array is replaced as a whole, except when items were only added at the end.
4. If the serialized patch is larger than half of the serialized state, a snapshot is sent instead.

The result is deterministic, needs no diff library, and is small for the common cases: one slide changed (one item replaced), a slide appended, the run's usage counters moving. A finding or an artifact that appears in the middle of its list is one `add`. Inserting or deleting a slide in the middle also changes the number of every later slide, so it mostly replaces the `slides` array, which FR-AGT-073 keeps small.

### 6.4 Approval by impact

1. The model calls a mutating tool: `apply_operations`, `build_from_outline`, `undo`, an export tool, or an extra tool that is not read-only.
2. The host runs the call as a dry run at the deck version the model last observed. A call that the engine rejects goes back to the model as an error; nobody is asked to approve an invalid call.
3. From the dry-run result the host computes the impact: slides and elements created, changed and deleted, by slide, and whether masters, layouts, the theme, the slide size or deck properties are touched.
4. The policy (FR-AGT-134) decides. Without approval the call executes at once. With approval the host creates the interaction, with a digest (SHA-256 of the canonical JSON of the operations and the version), the summary, and the previews of RR-AGT-005, and the run waits.
5. Approved: the host applies exactly the digested operations with `IfMatchVersion` set to the dry-run version. If the deck has moved, nothing is applied and the model gets `PSA4107`.
6. Declined: the model gets the decline and the person's comment as the tool result.

| Kind | Asked when | Response | Payload |
|---|---|---|---|
| `approval` | The policy asks | `approved`, optional `comment` | Summary, affected slides, `previews` (`slide`, `before`, `after`: numbers of pictures, for batches of operations only), `moreSlidesWithoutPreview`, tool name. `ApprovalPolicy.MaxPreviewSlides` is 6 by default and at most 50 |
| `outlineReview` | `build_from_outline` is called (default on) | `approved`, optional `editedArgs.outline`, optional `comment` | The outline |
| `input` | The model calls `ask_user` with fields | One member per field | The question |
| `choice` | The model calls `ask_user` with options | `choice` | The options |

### 6.5 Context and budgets

A model request is laid out so that its beginning never changes within a run and prompt caches can reuse it (FR-AIS-150):

1. The static instructions (a versioned embedded resource).
2. The tool declarations, ordered by name.
3. The thread, within the history budget.
4. A context block for the current turn, wholly inside `<document_content>` delimiters: the deck outline (`DeckView` at `Outline` level, default budget 2,000 tokens), the current slide at `Content` level when the client names one (default 1,500 tokens), the selected refs, and the list of attachments.
5. The person's message.

The history budget is a share of the configured context size (default 60%). When the thread exceeds it, the oldest turns are dropped first, except the first user message, and tool results older than the last three turns are replaced by one line written by the host (status, refs, and a note that the tool can be called again). Models write no summaries of the thread at M3 (open question 11).

The version "the model last observed" is the highest deck version that any tool result or context block given to the model in this run has named.

### 6.6 A2UI carriage

A surface is a list of A2UI messages: `createSurface` with the surface ID (the interaction ID for an interaction surface), the basic catalog, a flat component list with one `root`, and the data model. Deck text is in the data model only.

- **Over A2A** the surface travels in a `data` part as FR-AGT-310 says, next to the text part and the PowerSharp interaction part, so a client without an A2UI renderer loses nothing. The client's renderer sends an `action` message back in a part of the same media type, and the adapter converts it (FR-AGT-303). Reports are not sent over A2A, whose tasks carry artifacts of their own. An A2UI part whose data is no list of messages is `InvalidParams`. When the extension is active, the text part of the status is the plain-text equivalent of the surface.
- **Over AG-UI.** Neither AG-UI 1.0 nor A2UI 1.0 defines how A2UI travels over AG-UI. Until one of them does, PowerSharp defines its own carriage (open question 6): an `ACTIVITY_SNAPSHOT` event with a new `messageId`, `activityType` "powersharp:a2ui", `replace` true and the content `{ "surfaceId": …, "interactionId": … or null, "text": …, "messages": [ … ] }`. `text` is the plain-text equivalent of FR-AGT-304, and the `messageId` is the surface ID with the suffix `_a2ui`. An outline report follows a call of `build_from_outline`, an export report follows each artifact, a lint report comes before the end of a completed run that has findings, and interaction surfaces come before the `RUN_FINISHED` with the interrupt. A client renders `messages` with any A2UI renderer. When the renderer raises `powersharp.resolve`, the client resumes the run with `interruptId` set to `context.interactionId` and `payload` set to `context.response`. The interrupt itself is sent as always, so a client that ignores the activity still works. The Text component of the basic catalog may interpret Markdown, so a renderer can show deck text with emphasis or links; A2UI 1.0 gives the host no way to prevent that.
- **In the web app** the kinds of section 6.4 have their own components. The A2UI renderer is a fallback for kinds the app does not know (FR-AGT-435).
- **Through MCP** no A2UI is sent. Approvals use MCP elicitation, and the viewer of section 6.9 is HTML.

Surfaces carry no images in 1.0, because a generic renderer cannot fetch an authenticated preview. Previews are offered next to the surface: `url` parts over A2A and `metadata.powersharp.previews` over AG-UI.

### 6.7 Canvas, hit testing and caching

- A client asks for an image at the displayed size times the device pixel ratio, rounded up to a multiple of 64 pixels on the long edge and capped by the server limit, so that few distinct sizes exist and caches hit.
- An image URL that names the slide `rev` never changes its content and is served as immutable. A client fetches a slide again only when `rev` in the state changes.
- Hit test: go through the hit-map entries from the top (last) to the bottom (first) and take the first whose bounds contain the pointer position in image pixels. A second click at the same position takes the next entry down.
- The default scope is top-level shapes. A client asks for the scope with group members when a person opens a group.
- A pointer position maps to slide coordinates as pixel ÷ pixels per point × 12,700 EMU, with the scale the image response states.

### 6.8 Persistence and recovery

- Save points: the end of a run, the moment a run starts waiting, a short time after the last change from any origin, before unloading, and shutdown. Threads are saved at the first two.
- Every write is a temporary file in the target directory, flushed and renamed over the target. At start-up leftover temporary files are deleted.
- After a failed save the host tries again; the delay doubles up to five minutes. When a principal has too many decks in memory, the one unused for the longest time is saved and unloaded; when all are in use, the request fails with `PSA4110`.
- A workspace whose deck fails to load is reported with `PSA4114` and stays downloadable as stored. The host never deletes or repairs it on its own.
- A run that was running or waiting when the process stopped is marked failed with `PSA4114` when the workspace is loaded again, and its interactions are dropped. The store notes the running run in the workspace record (`run`: ID, thread, channel, start) and removes the note when the run ends, so a note that is found at load marks a run that was broken off. The deck is at its last save point, which for a waiting run is the moment it started waiting.
- Undo history is in memory ([38](38-ai-agent-interface.md) §6.5). Snapshots (FR-AGT-030) are the way back after a restart.

### 6.9 MCP Apps deck viewer document

The viewer is what a person sees next to a PowerSharp tool result in an MCP host that supports MCP Apps ([39](39-ai-services-mcp.md) §7.4): a slide strip, the current slide, lint findings and the last change. It only looks; it never changes a deck.

- **Source and build.** The entry `apps/web/src/viewer/` shares the strip, canvas and design tokens with the web app. The build inlines everything into `deck-viewer.html` and writes the hashes of the inline script and style into the document's `Content-Security-Policy`, so the policy needs no `unsafe-inline`. The same sources, tool versions and lock file give the same bytes.
- **Start.** On load the viewer sends `ui/initialize` (protocol version 2026-01-26, display modes inline and fullscreen), reads `hostContext` (tool information, theme, styles, locale, display mode, container dimensions), sends `ui/notifications/initialized` and waits for the tool input and result. It sends nothing else before that.
- **Data.** The deck handle, version and changed refs come from the structured content of the tool result. The viewer reads the outline with `resources/read` of `powersharp://decks/{handle}/view`, slide images and their mark maps with the read-only tool `render_slide` (marks off, [38](38-ai-agent-interface.md) FR-AIX-178), and findings with `lint_presentation`. Every one of these requests passes through the host and then through the handle, principal, sandbox and limit checks of the MCP server.
- **Selection.** A click selects through the mark map, as in section 6.7. The viewer then sends `ui/update-model-context` with the handle, slide ref and element refs as structured content and one line of text. Each call replaces the previous one, and clearing the selection sends an empty context.
- **Display.** Inline mode shows the strip and the current slide and reports its height with `ui/notifications/size-changed`; fullscreen is asked for with `ui/request-display-mode`. Theme and style variables of the host are applied, with built-in values for any that are missing.
- **Limits.** Thumbnails are fetched lazily, at most four requests at a time, and the strip is virtualized for long decks.
- **End.** On `ui/resource-teardown` the viewer revokes its `blob:` URLs and answers.
- **Not used:** `ui/open-link`, device permissions, external domains, and any tool that changes, saves or exports.

### 6.10 Signing in

- **Loopback mode.** The server prints one address with the token in the fragment, for example `http://127.0.0.1:5080/#token=…`. A fragment is not sent to a server and is not logged. The web app reads it, removes it from the address bar and history, and sends the token in the `Authorization` header from then on. It may keep the token in `sessionStorage` for the tab, so that a reload does not sign the person out; this is the one exception to the rule that tokens stay in memory, and it applies only to the single-user loopback token.
- **Bearer-token mode.** The web app runs the authorization-code flow with PKCE, `state` and `nonce` against the configured authority, with the app's origin as redirect address, and keeps the tokens in memory. After a reload it signs in again through the authority's own session. The server validates every token as [39](39-ai-services-mcp.md) FR-AIS-123 and FR-AIS-124 describe.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-AGT-001 | Canvas images and thumbnails MUST be rendered without marks, badges or selection outlines; a front end draws the selection over the image from the hit map. | P0 | M3 | V |
| RR-AGT-002 | A canvas image MUST show the slide exactly as an image export of that slide at that size does (same scene pipeline, fonts and fallback), on the slide's own background, and a hidden slide MUST render like any other. | P0 | M3 | V |
| RR-AGT-003 | The image MUST be the requested box fitted to the slide's aspect ratio, rounded to whole pixels and capped by the pixel limit, and the response MUST state the pixel width and height, the scale in pixels per point, the deck version and the slide `rev`. | P0 | M3 | U |
| RR-AGT-004 | Hit-map bounds MUST be the axis-aligned box of the rendered element in image pixels (rotation and effects included as the `MarkMap` reports them), and entries MUST be ordered back to front. | P0 | M3 | U |
| RR-AGT-005 | Approval previews MUST show each affected slide before and after, up to a configurable number (default 6) with a count of the rest. The after image MUST be rendered from the proposed state inside a transaction that is rolled back under the writer lock (FR-AIX-140), so that no reader sees the proposed state and no commit notification is published; changed regions MUST be outlined with `RenderDiff`, and a deleted slide MUST be shown with its before image only. | P0 | M3 | V |
| RR-AGT-006 | Images MUST be PNG by default; a front end MAY ask for another format that the raster backend of [25](25-raster-backend.md) encodes. | P1 | M3 | U |
| RR-AGT-007 | The web app MUST draw the selection as an outline that keeps a contrast of at least 3:1 against light and dark slide content and that does not rely on colour alone. | P0 | M3 | M |

## 8. Errors, limits and security

### 8.1 Error codes

Block 41 of the code registry ([05](05-diagnostics-limits-resources.md)) belongs to this chapter. It defines operation-error codes only; there is no `PS41xx` diagnostic and no `PSL41xx` lint rule.

| Code | Name | Meaning | Hint given with it |
|---|---|---|---|
| PSA4101 | WorkspaceNotFound | The workspace, thread, run, interaction, upload or artifact does not exist for this principal | Check the ID; list what you own |
| PSA4102 | RunInProgress | The workspace already has a running run | Wait for it, attach to it or cancel it |
| PSA4103 | InteractionPending | The run is waiting for answers, and the request does not answer all of them | Answer every open interaction in one resume call |
| PSA4104 | InteractionUnknown | The response names an interaction that is not open | Read the open interactions from the state |
| PSA4105 | InteractionExpired | The interaction expired; its run was cancelled | Start a new run |
| PSA4106 | InteractionResponseInvalid | The response does not match the response schema, or an edited outline is invalid | Fix the fields named in the error |
| PSA4107 | ApprovalStale | The deck changed after the approval was asked for, so the approved change was not applied | Read the deck again and propose the change again |
| PSA4108 | BudgetExceeded | The run reached its budget of model calls, tool calls, time, tokens or repeated failures | Continue with a new, narrower request |
| PSA4109 | ModelUnavailable | No model is configured, or the model failed after the retries | Check the model configuration and try again |
| PSA4110 | InputRejected | The request is malformed, over a limit or carries nothing to do | Fix the request as the pointer says |
| PSA4111 | ToolNotAllowed | The model called a tool that the run does not offer | Use one of the listed tools |
| PSA4112 | UploadRejected | The file is too large, of a type that is not allowed, or over the file count | Use an allowed type within the limits |
| PSA4113 | ProtocolVersionNotSupported | The request names a protocol version that this door does not serve | Use the version the error names |
| PSA4114 | StoreFailure | A store could not read or write; nothing in memory was lost | Check the data root and its free space |

### 8.2 Browser security

The web app's documents are served with this policy, and the app MUST work under it without exceptions:

```
Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' blob: data:;
  font-src 'self'; connect-src 'self' <configured authority>; frame-ancestors 'none'; object-src 'none';
  base-uri 'self'; form-action 'self'
```

Deck content reaches the browser only as raster images and as text that is placed into text nodes. Exports that can carry script (SVG, HTML) are downloads, never documents of the application's origin.

### 8.3 Threats and measures

The threat model is in [35](35-nfr-performance.md) §8.1 (row "Agent server and web app"). The measures of this chapter:

| Threat | Measure |
|---|---|
| Instructions hidden in a deck, an upload, client state or another agent's message steer the agent | Delimited data only (FR-AGT-095, FR-AGT-502); approval by host code from a dry run (FR-AGT-134); summaries written by the host (FR-AGT-136); no file, network or code tools (FR-AGT-108) |
| A client forges history, state or an approval | Server-side thread (FR-AGT-205) and state (FR-AGT-071); structured, schema-checked, single-use responses bound to a digest and a version (FR-AGT-131, FR-AGT-135, FR-AGT-142) |
| One principal reaches another's deck | Every lookup is keyed by principal; one error for missing and foreign (FR-AGT-020); paths built from generated IDs and digests (FR-AGT-026) |
| A web page in the same browser calls the server | No ambient credentials, `Origin` and `Host` checks, no CORS by default (FR-AGT-355); tokens only in headers (FR-AGT-414) |
| Deck or model content runs as script in the application | Raster-only canvas (FR-AGT-511), DOM-building Markdown renderer (FR-AGT-412), the policy of section 8.2, attachment-only downloads (FR-AGT-357) |
| A run or a client exhausts the server | Run budget (FR-AGT-097), limits (FR-AGT-358, FR-AGT-504, FR-AGT-505), bounded queues (FR-AGT-510) |
| A compromised npm package reaches users | Allow-list, lock file, no install scripts, license and audit gates, SBOM (FR-AGT-508, [02](02-platform-build-packaging.md) §2.4) |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-500 | The codes PSA4101 to PSA4114 MUST be registered with name, message template, default hint and documentation link ([38](38-ai-agent-interface.md) FR-AIX-141), and every failure of this chapter that a client or a model sees MUST carry one of them or a code of the chapter that raised it. | P0 | M3 | C |
| FR-AGT-502 | Text from decks, uploads, client state, AG-UI `context`, A2A message metadata and results of extra tools MUST be treated as untrusted data: delimited when it reaches a model, and never able to change the tool set, the approval policy, the budget, the principal or the origin. | P0 | M3 | U |
| FR-AGT-504 | Parsers of every door MUST enforce limits before they allocate: JSON nesting depth (default 64), string length (default 1 MiB), items of an array or object (default 10,000), messages per request (default 500), total request size (default 4 MiB without uploads) and SSE line length. A request over a limit MUST be rejected with `PSA4110`; every limit is answered with status 413, malformed input with 400. | P0 | M3 | U, F |
| FR-AGT-505 | The host MUST bound what a workspace keeps: messages per thread (default 2,000), threads per workspace (default 50), retained events (FR-AGT-052, FR-AGT-104), artifact bytes per workspace (default 2 GiB) and snapshots (FR-AGT-030). Reaching a bound MUST fail the request that would exceed it with a clear error, never silently drop work. | P0 | M3 | U |
| FR-AGT-506 | The model's context MUST be built within the budgets of section 6.5, and dropping old turns MUST be done by host code that keeps tool-call and tool-result pairs together. The files that a person sends with a message take at most `AttachmentTokens` (default 16,000) of text together and `MaxAttachedImages` (default 8) pictures; what does not fit is named and marked as left out. | P0 | M3 | U |
| FR-AGT-508 | `apps/web` MUST follow the npm policy of [02](02-platform-build-packaging.md) §2.4: a committed lock file, installation with install scripts off, exact versions, the license allow-list, an audit gate, an SBOM and third-party notices in the build output. | P0 | M3 | C |
| FR-AGT-509 | The AG-UI input parser, the A2A request parsers, the REST operations envelope, the interaction-response validator and the A2UI action converter MUST be fuzz targets ([36](36-testing-conformance.md)). | P1 | M6 | F |
| FR-AGT-510 | Every event stream MUST have a bounded send queue (default 1,000 events or 4 MiB). A subscriber that falls behind MUST be disconnected: an AG-UI segment is cancelled, and other subscribers attach again and replay. The run of an AG-UI segment is cancelled at the moment when the queue is full, also while its stream is stuck with an event that the client does not take. The stream ends without an error; the subscriber attaches again with its last number. | P0 | M3 | U |
| FR-AGT-511 | A front end of this chapter MUST display slide content only as raster images produced by the renderer and as plain text; it MUST NOT place a deck's SVG, HTML or embedded objects into a document of the application's origin. | P0 | M3 | U |
| FR-AGT-513 | The redactor of [39](39-ai-services-mcp.md) SAF4 MUST be available as a host option for everything a run sends to a model, and the web app MUST show which model (by display name) receives content. | P1 | M6 | U |
| FR-AGT-515 | The agent's `undo` tool MUST revert only a batch that the same run committed and that is still the latest change of the deck; otherwise the call MUST be refused with `PSA3801` and nothing reverted, so that an agent never undoes a person's edit. | P0 | M3 | U |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-AGT-001 | The time from a committed change to the matching state update leaving the host MUST be under 20 ms for a 100-slide deck on the reference machine of [35](35-nfr-performance.md) §3.2, rendering excluded. | P1 | M3 | B |
| NFR-AGT-002 | The first events of a run (`RunStarted` and the state snapshot) MUST leave the host within 100 ms of the request for a loaded workspace, whatever the model does. | P1 | M3 | B |
| NFR-AGT-003 | The host and an adapter together MUST add under 0.5 ms per streamed text delta. | P2 | M7 | B |
| NFR-AGT-004 | A state snapshot of a 200-slide deck MUST be under 64 KiB of JSON, and the patch for a change to one slide MUST be under 2 KiB. | P1 | M3 | B |
| NFR-AGT-005 | Serving a canvas image MUST add no more than 15 ms to the time that drawing the slide and encoding the image take (an image of the canvas is always a file, so both belong to its rendering), and MUST take under 10 ms when the render cache holds it. | P1 | M3 | B |
| NFR-AGT-006 | The agent server MUST hold 200 loaded workspaces and 50 concurrent runs on the reference machine within a configurable memory limit, unloading idle workspaces first. | P1 | M7 | B |
| NFR-AGT-007 | The web app's initial JavaScript MUST be at most 150 KiB and its CSS at most 30 KiB, both gzip-compressed and without the lazily loaded A2UI renderer. | P1 | M7 | B |
| NFR-AGT-008 | In the web app, selection feedback MUST appear within 100 ms of a click, a slide switch MUST show the cached thumbnail at once, and Largest Contentful Paint MUST be under 2 s from a loopback server on the reference machine. | P1 | M7 | B |
| NFR-AGT-009 | `AgentHost` and its catalogs MUST be thread-safe: all public members MAY be called concurrently. | P0 | M3 | U |
| NFR-AGT-010 | With the scripted chat client, a fixed ID source and a fixed `TimeProvider`, a run MUST produce byte-identical event streams, states, thread files and saved decks on every Tier 1 RID. | P0 | M3 | U |
| NFR-AGT-011 | Everything in this chapter MUST work with the managed rasterizer alone; the native core of [26](26-native-core.md) MAY speed it up. | P0 | M3 | U |
| NFR-AGT-012 | `PowerSharp.AgentServer` MUST publish with NativeAOT without trimming or AOT warnings, and the published binary MUST pass a smoke test (start, health check, one scripted run). | P1 | M7 | C |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-AGT-001 | Host and adapter tests MUST run on the scripted chat client of TR-AIS-005, a fixed ID source and a fake `TimeProvider`; no test MAY call a live model or the network. | P0 | M3 | U |
| TR-AGT-002 | A scenario suite MUST cover: a deck from a prompt, an edit with a selection, approval accepted, declined, stale and expired, outline review with edits, `ask_user`, cancel in the middle of a batch, budget exceeded, model failure and retry, a person's edit during a run, undo after a run, unload and reload, and crash recovery of the file stores at every write step. | P0 | M3 | U |
| TR-AGT-003 | Every stream the AG-UI adapter emits in the scenario suite MUST validate against the AG-UI 1.0 event schemas (fixtures taken from the published specification, with their revision recorded) and against the ordering rules of FR-AGT-202, and every rejection of FR-AGT-201 MUST have an input fixture. | P0 | M3 | C |
| TR-AGT-004 | The official AG-UI JavaScript client MUST complete the scripted scenarios against the published agent server with a scripted model on loopback in the `web` workflow: text, tool calls, state, interrupt and resume, cancel and failure. | P0 | M3 | C |
| TR-AGT-005 | The Agent Card and the messages of every A2A operation MUST validate against fixtures taken from the A2A 1.0 specification, in both bindings, including the error mapping, the version header and paging. | P1 | M6 | C |
| TR-AGT-006 | An official A2A client SDK, run as a development dependency in the `web` workflow, MUST complete send, stream, an input-required round trip, cancel and an artifact download against the agent server. | P1 | M6 | C |
| TR-AGT-007 | Every generated surface MUST validate against the published A2UI 1.0 schemas and the basic catalog, MUST have a golden file per interaction and report kind, and the action converter MUST be tested with forged, replayed and malformed actions. | P1 | M6 | C |
| TR-AGT-008 | A property-based test MUST show that for random sequences of deck changes the emitted patches, applied in order by an independent RFC 6902 implementation, reproduce the server's state exactly. | P0 | M3 | U |
| TR-AGT-009 | Security tests MUST cover: every resource type and endpoint with another principal's IDs; `Origin` and `Host` checks; a token in a query string; history and state sent by a client; approvals forged by text, by replay, by another principal and after expiry; uploads with a spoofed type; and path traversal in every ID position. | P0 | M3 | U |
| TR-AGT-010 | The red-team corpus of TR-AIS-007 MUST be extended with decks, uploads, client context and agent messages that try to cause deletion, export or changes outside the selection, to forge an approval summary, or to call tools that are not offered; in every case the run MUST stay within the request and every destructive change MUST still pass the approval policy. | P0 | M6 | U |
| TR-AGT-011 | The web app MUST have unit and component tests for the state store and patch application, the Markdown renderer (with a script-injection corpus), hit testing, forms generated from schemas and the transport interface. | P0 | M3 | U |
| TR-AGT-012 | End-to-end tests MUST drive the web app against the published agent server with a scripted model on loopback in Chromium, Firefox and WebKit: the flows of FR-AGT-403 to FR-AGT-415 at M3 and those of FR-AGT-430 to FR-AGT-436 at M6. A Content-Security-Policy violation in any test MUST fail it. | P0 | M3–M6 | C |
| TR-AGT-013 | The end-to-end suite MUST run automated accessibility checks with no serious or critical finding and a keyboard-only script for every flow, and a manual review with two screen readers MUST be done before 1.0. | P0 | M3–M7 | C, M |
| TR-AGT-014 | The viewer MUST be tested in a scripted MCP Apps host harness: the lifecycle, no network request under its policy, theme and size changes, selection context, teardown, and the size limit. | P1 | M6 | C |
| TR-AGT-015 | Drift checks MUST run in CI: exported schemas against the copies in `apps/web` (FR-AGT-362), the embedded viewer against a fresh build (FR-AIS-232), and the recorded revisions of the protocol fixtures. | P0 | M3 | C |
| TR-AGT-016 | A load test MUST show NFR-AGT-006 with scripted runs, slow subscribers and disconnects, without growth of memory or open handles over one hour. | P1 | M7 | B |
| TR-AGT-017 | The fuzz targets of FR-AGT-509 MUST run in the fuzzing workflow with seed corpora from the protocol fixtures. | P1 | M6 | F |
| TR-AGT-018 | The determinism rule NFR-AGT-010 MUST be tested on every Tier 1 RID. | P0 | M3 | U |
| TR-AGT-019 | A test MUST list every endpoint and host member that changes a deck and prove that each one ends in `Apply`, `History` or `DeckBuilder` (FR-AGT-007, FR-AGT-903). | P0 | M3 | U |

Exit criteria for E41:

1. M3: a person signs in, creates a workspace, asks the agent for a deck, reviews the outline, sees it built, selects an element and asks for a change, approves a deletion, undoes it, exports a PDF and downloads the deck, in three browser engines, against the scripted model in CI and against a real model by hand.
2. M3: the official AG-UI client completes the scripted scenarios, and a deck opened in the web app is visible to an MCP client of the same principal with one history.
3. M6: an A2A client gets a deck from a prompt with an input-required round trip; surfaces validate against the A2UI schemas; the viewer runs in the MCP Apps harness; quick edits, the lint panel and versions work in the web app.
4. M7: budgets of section 9 are met, the manual accessibility review is done, and the release archive, SBOM and deployment guide exist.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| — | New capabilities with no inventoried counterpart: agent host, AG-UI and A2A adapters, A2UI surfaces, agent server, web app, deck viewer | FR-AGT-001..515 | P0 | Nothing in the inventory corresponds to an agent host or a user interface |

## 12. AI surface

This chapter is the AI surface turned into a product, and it adds nothing to a deck's vocabulary:

- **Operations:** none. Every change uses the operations of the area chapters through [38](38-ai-agent-interface.md).
- **`DeckView` fields:** none. `AgentUiState` is not part of `DeckView`; it describes the workspace, not the deck.
- **Ref steps:** none. **Lint rules:** none.
- **Error codes:** PSA4101 to PSA4114 (section 8.1).
- **Host tools:** two tools that exist only inside a run and are never listed through MCP:

| Tool | Parameters | Result | Errors |
|---|---|---|---|
| `ask_user` | `title`, `message`, and either `fields` (at most 8, each with name, label, type string, number, integer, boolean or enumeration, and whether it is required) or `options` (2 to 8, each with an ID and a label) | The answers as delimited data, or `cancelled` | PSA4106 when the schema is refused (FR-AGT-139) |
| `update_plan` | `steps` (at most 12, each with a short text and a status: pending, active, done) | Acknowledgement | PSA4110 over the limits |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AGT-900 | `ask_user` MUST be offered in every run, MUST have a JSON schema and annotations (not read-only, not destructive, not idempotent), and MUST behave as FR-AGT-139 says. | P0 | M3 | U |
| FR-AGT-901 | `update_plan` MUST replace the `plan` member of the state with the given steps and MUST change nothing else; it is display only and gives the model no capability. A new run begins without a plan. A step has 1 to 200 characters, a plan at most 12 steps. | P2 | M6 | U |
| FR-AGT-902 | Every PSA41xx code MUST have a catalog entry with remediation text ([38](38-ai-agent-interface.md) FR-AIX-091). | P0 | M3 | C |
| FR-AGT-903 | No front end or adapter of this chapter MAY be able to do to a deck what an operation or tool cannot (AP9 of [01](01-architecture.md)): the web app's quick edits MUST be operations of the area chapters, and a capability missing there MUST be added there, not here. | P0 | M3–M6 | U |
| FR-AGT-904 | Host tools MUST be listed only inside runs, MUST NOT be exposed through `PowerSharpTools.Create` or the MCP server, and their names MUST be reserved in the tool registry of FR-AIS-210. | P0 | M3 | U |

## 13. Open questions

1. Priority and milestones. The minimal path (host, AG-UI adapter, agent server, web app) is specified as P0 at M3, and the A2A adapter, A2UI, the viewer and the richer web app as P1 at M6 and M7. The alternative is to keep all of it P1 and ship the library first. Default: as specified. Owner decides. Tracked as D-107.
2. Protocol adapters: written in-house on the ASP.NET Core shared framework (the default, which extends that framework's allowance to `PowerSharp.Agents.AgUi` and `PowerSharp.Agents.A2A`), or built on the `AGUI.*` and `A2A*` packages, which are not published by Microsoft. Owner decides. Tracked as D-108.
3. The npm dependency policy and allow-list for `apps/web`, including the official AG-UI client at run time and the official A2UI renderer as an optional run-time dependency ([02](02-platform-build-packaging.md) §2.4). Default: as specified there. Owner decides. Tracked as D-109.
4. Model access in the agent server. Default: no vendor SDK; a generic client for the OpenAI-compatible chat-completions format inside the application, plus a factory for any `IChatClient` (FR-AGT-359). Alternatives: the factory only; Microsoft's `Microsoft.Extensions.AI.OpenAI` (which brings the non-Microsoft `OpenAI` package) by an exception; or `Microsoft.Extensions.AI.AzureAIInference`. Owner decides. Tracked as D-110.
5. Deployment model for 1.0. Default: one server instance per data root, file-system stores, bearer tokens or loopback mode, a release archive and a container recipe; no multi-tenant service and no scale-out. Owner decides. Tracked as D-111.
6. A2UI over AG-UI. Neither protocol defines the carriage, so section 6.6 defines one (`powersharp:a2ui` activities). Default: keep it until AG-UI or A2UI publishes a binding, then adopt that binding. Decides: lead. Tracked as D-130.
7. The server-side thread (section 6.2) deviates from AG-UI's rule that the request's messages are the complete history. Default: keep the deviation; no option to trust client history. Decides: lead. Tracked as D-131.
8. The vendor media types of section 5.4 for interactions over A2A. Default: unregistered `application/vnd.powersharp.*+json` types, documented with their schemas. Decides: lead. Tracked as D-132.
9. WebMCP (tools that a web page offers to a browser's agent). Default: not in 1.0; the browser interface is still a draft. Decides: lead. Tracked as D-133.
10. Storing workspace decks as PPTX or in the deck-as-code form of [40](40-enhancements.md) EN-02. Default: PPTX. Decides: lead. Tracked as D-134.
11. Summaries of long threads written by a model. Default: none; host code drops old turns (section 6.5). Decides: lead. Tracked as D-135.
12. Limits preset for uploads and sessions (threat model gap G-02). FR-AGT-164 limits the sizes of uploads only; nothing names the `ResourceLimits` preset ([05](05-diagnostics-limits-resources.md) §4.8) that parses an uploaded deck or runs a session, so the library default `Server` would apply. Proposed: uploaded files and session decks load with `ResourceLimits.Untrusted` by default, the deployer can change the preset in the server configuration (never a client or the model), and `GET /api/v1/config` reports the preset in effect. Lead decides. Tracked as D-137.
13. Cumulative impact and external targets (threat model gap G-06). The impact policy (FR-AGT-134) judges one call at a time, and it does not treat the creation of external targets (hyperlinks, picture or media URLs, run-program actions, `file:` links that PDF export keeps) as impact, so injected instructions can exfiltrate or mislead through many small edits that need no approval. Proposed: count impact cumulatively per run, require approval for new external targets under `ApprovalMode.Impact`, and add a lint rule (E38) for external links that an agent created. Owner decides. Tracked as D-141.
14. Data-root permissions and encryption at rest (threat model gap G-11). The file-system stores hold decks, threads, uploads and artifacts, and no requirement asks for owner-only permissions on the data root or for encryption at rest. Proposed: create the data root and every file below it owner-only (as NFR-NFR-177 does for temporary files), document disk encryption in the deployment guide (FR-AGT-368), and consider an optional store-encryption hook after 1.0. Lead decides. Tracked as D-143.
15. Inventory of options that weaken protection (threat model gap G-21). Options such as `AllowIntegrityFailure`, `AllowInlineSecrets`, `AllowSha1`, `AllowUncPaths`, `AllowLinksInsideRoots`, `ApprovalMode.None`, client tools, `LogContent` and the legacy MCP handshake exist in several chapters with no inventory. Proposed: keep an inventory in the deployment guide (FR-AGT-368) and report every enabled switch of this kind in `GET /api/v1/config` (FR-AGT-361) and in the start-up configuration print; `powersharp-mcp --print-config` does the same ([39](39-ai-services-mcp.md) §10 question 10). Lead decides. Tracked as D-148.
16. Token expiry on long-lived streams (threat model gap G-22). A bearer token may expire while an event stream, an A2A subscription or a long run is open, and the spec does not say whether the server re-validates or closes the stream. Proposed: close the stream, or require re-authentication, at token expiry, and bound unattended run time by the remaining token lifetime. Lead decides. Tracked as D-149. Built in the agent server: a run ends as failed with `PSA4108` when the token ends that let it work, over `/agui` and over A2A, and the last event or the status of the task says so. The time does not count while the run waits for answers; the token of the answer counts from then on. `SubscribeToTask` with a later token that allows what the agent does lets a task work until that one ends; a run over `/agui` cannot be prolonged. The event stream of a workspace ends with the token, and an A2A stream or waiting request 2 s later. `ServerIdentity.WorkUntil` is the one place to switch.
17. Size caps on model traffic (threat model gap G-10). Nothing limits the size of a model response, of a streamed tool-call argument or of a server-sent event from the model endpoint, and the run budget (FR-AGT-097) counts tokens only when the client reports usage. Proposed: per-call byte caps on a model response, on a streamed tool-call argument and on one event from the model endpoint, a maximum size for tool arguments, and a run budget in bytes that does not depend on reported usage (section 8.3 and FR-AGT-359). Decides: E41.
18. What a browser may read before anybody signed in. FR-AGT-353 asks for a token on every request but a few, and the web app needs the authority and the client ID to sign in (FR-AGT-413), which `GET /api/v1/config` gives. Implemented: the endpoint needs a token in both modes, so a browser cannot sign in to a server with bearer tokens yet. Proposed: in bearer-token mode the server gives the authority, the client ID and the scopes without a token, and nothing else. Owner decides. Tracked as D-165.
19. Fallback for unknown kinds of questions, found by T41.11.07. The official A2UI web-component renderer is not in `apps/web/package-lock.json`, and the npm policy allows no new package without a decision. Default: plain text, which cannot be answered by mistake. Tracked as D-170.
20. The stored change log after a redaction. A redaction or a sanitizing of the operation log removes the entries of the deck (FR-ENH-263), but the log that the host keeps beside the deck (FR-AGT-054) still has the operations with the former texts, and the list of changes shows them. Clearing it would help privacy and would also remove the record of who changed what. Default: the stored log stays, and changes after the redaction are added to it. Tracked as D-171.
21. Reports of an unknown kind. The activity of a report has no member that names its kind (section 6.6), so a client cannot tell a report that it does not know from one that it shows already, and the half of FR-AGT-435 about reports cannot be built. Proposed: a member `kind` in the content of the activity. Tracked as D-184.
