# E41 — Agent host, protocol adapters and web app

- Status: todo
- Milestones: M3, M6, M7
- Priority: P0
- Spec: [41-agent-host-web-app.md](../spec/41-agent-host-web-app.md)
- Depends on: E01, E02, E05, E14, E27, E35, E36, E38, E39, E40
- Goal: A person creates and changes decks together with an agent in a web app, and the same deck agent is reachable through the open agent protocols: the agent host `PowerSharp.Agents` (workspaces, threads, runs, approvals, shared state, change feed, canvas and artifacts on a caller-supplied `IChatClient`), the AG-UI and A2A adapters, the A2UI surface generators, the agent server application, the Svelte web app and the MCP Apps deck viewer, all on the one operations engine of chapter 38.

## Scope

Everything in spec 41: the three library packages `PowerSharp.Agents`, `PowerSharp.Agents.AgUi` and `PowerSharp.Agents.A2A`; the applications `apps/agent-server` and `apps/web` with their `web` CI workflow and npm supply-chain policy (spec 02 §2.4 and FR-PLT-080..086, which E02 cannot hold because its milestones end at M3 and it has no Node.js toolchain); the deck viewer document that E39 story S39.23 embeds in `PowerSharp.Mcp`; the error codes PSA4101 to PSA4114; protocol fixtures and interoperability tests with the official AG-UI and A2A clients; security, red-team and fuzz additions for the new doors; benchmarks for NFR-AGT-001..008; release packaging of the agent server; and the host, deployment and protocol guides.

Out of scope: the operations engine, history, lint, views and vision renders (E38); the tool functions, sessions, model-powered features, the MCP server and the linkage of the viewer to MCP tools (E39); exports (E27 and the other export epics); the operation log and the render cache (E40); a full manual editor, a slide show player, simultaneous editing by several people, multi-tenant hosting, a bundled model or vendor SDK, and PowerSharp as a client of other agents or tool servers (spec 41 §1).

## Exit criteria

1. M3: a person signs in, creates a workspace, asks the agent for a deck, reviews the outline, sees it built, selects an element and asks for a change, approves a deletion, undoes it, exports a PDF and downloads the deck, in three browser engines, against the scripted model in CI and against a real model by hand.
2. M3: the official AG-UI client completes the scripted scenarios, and a deck opened in the web app is visible to an MCP client of the same principal with one history.
3. M6: an A2A client gets a deck from a prompt with an input-required round trip; surfaces validate against the A2UI schemas; the viewer runs in the MCP Apps harness; quick edits, the lint panel and versions work in the web app.
4. M7: the budgets of spec 41 §9 are met, the manual accessibility review is done, and the release archive, SBOM and deployment guide exist.
5. Every P0 and P1 requirement of spec 41 is implemented and tested; P2 items are done or explicitly deferred with a decision.
6. Building, testing and packing `PowerSharp.slnx` needs no Node.js, and no library package references an application.

## Stories

### S41.01 — Agent host core: principals, workspaces, threads and stores

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: T39.01.01, T01.03.01
- Spec: IR-AGT-001, IR-AGT-002, IR-AGT-005..007, FR-AGT-001, FR-AGT-003, FR-AGT-004, FR-AGT-008, FR-AGT-009, FR-AGT-020..022, FR-AGT-024..029, FR-AGT-031, FR-AGT-032, FR-AGT-500, FR-AGT-902, SR-AGT-040..042, NFR-AGT-009
- Story: As a developer who hosts a deck agent, I want a library that keeps each person's decks, conversations and files apart and safe on disk, so that I can put any front end or protocol on top of it.
- Acceptance criteria:
  1. `PowerSharp.Agents` is usable with constructors alone and references no web framework, protocol SDK or model client.
  2. A workspace holds one deck with history; everything is visible only to the principal that owns it, and a missing and a foreign ID give the same error.
  3. The file-system stores survive a crash at any write step and never build a path from a title, a file name or a principal name.
  4. A person can always download their deck as PPTX.

#### T41.01.01 — Package setup and host options

- Status: done
- Estimate: M
- Depends on: T01.01.02
- Spec: FR-AGT-001, FR-AGT-004, IR-AGT-002, IR-AGT-007
- Files: src/PowerSharp.Agents/PowerSharp.Agents.csproj, src/PowerSharp.Agents/AgentHostOptions.cs, src/PowerSharp.Agents/ApprovalPolicy.cs, src/PowerSharp.Agents/RunBudget.cs, src/PowerSharp.Agents/AgentHostLimits.cs, src/PowerSharp.Agents/WorkspaceTemplate.cs
- Done when: `PowerSharp.Agents` references only `PowerSharp.Ai`, `PowerSharp.Conversion`, the PowerSharp packages below them and `Microsoft.Extensions.AI.Abstractions`, and the layering test accepts exactly that; `AgentHostOptions`, `ApprovalPolicy` (with a stricter mode per channel), `RunBudget` and `AgentHostLimits` are immutable records with the documented defaults, validated when the host is constructed; a model is reached only through `ChatClientFactory`; and the package contains no model endpoint, makes no outbound request and starts no process, which the banned-API rules of E01 check.
- Tests: tests/PowerSharp.Agents.Tests/AgentHostOptionsTests.cs covers the defaults, each validation failure and the per-channel mode; the layering test of T01.02.01 covers the references.

#### T41.01.02 — Principals, identifiers and time

- Status: done
- Estimate: S
- Depends on: T41.01.01, T36.01.02
- Spec: FR-AGT-008, FR-AGT-009, FR-AGT-020
- Files: src/PowerSharp.Agents/Principal.cs, src/PowerSharp.Agents/Ids/IIdSource.cs, src/PowerSharp.Agents/Ids/RandomIdSource.cs, src/PowerSharp.Agents/Ids/EntityId.cs, tests/PowerSharp.Agents.TestKit/PowerSharp.Agents.TestKit.csproj, tests/PowerSharp.Agents.TestKit/FixedIdSource.cs
- Done when: Every host call names a `Principal`; identifiers that clients see for workspaces, runs, interactions, artifacts and uploads come from `IIdSource` and carry at least 128 random bits from the default source; time comes only from `TimeProvider`; JSON, identifiers, numbers and timestamps are culture-invariant, with timestamps in ISO 8601 UTC; and a test kit project, shared by the test projects of this epic, has a fixed ID source.
- Tests: tests/PowerSharp.Agents.Tests/Ids/IdSourceTests.cs (length, alphabet, a fixed source for tests); tests/PowerSharp.Agents.Tests/CultureInvarianceTests.cs serializes host records under tr-TR, ar-SA and de-DE.

#### T41.01.03 — Error codes PSA4101 to PSA4114

- Status: done
- Estimate: S
- Depends on: T41.01.01, T38.10.05, T05.01.05
- Spec: FR-AGT-500, FR-AGT-902
- Files: eng/diagnostics/registry.json, src/PowerSharp.Agents/Catalog/AgentHostCodes.cs, src/PowerSharp.Agents/AgentHostException.cs, docs/reference/codes.md (generated)
- Done when: The fourteen codes of spec 41 §8.1 are registered with name, message template, default hint, remediation text and documentation link; `AgentHostException` carries a code and a hint and never a path, a key or a stack trace in its message; and the code registry of E05 accepts block 41 with no `PS41xx` or `PSL41xx` code.
- Tests: tests/PowerSharp.Agents.Tests/Catalog/AgentHostCodeCatalogTests.cs checks that every code of §8.1 has an entry and that every PSA41xx code used in the sources of the three packages is one of them.

#### T41.01.04 — Store interfaces and in-memory stores

- Status: done
- Estimate: M
- Depends on: T41.01.02, T41.01.03
- Spec: IR-AGT-005, FR-AGT-025, FR-AGT-003
- Files: src/PowerSharp.Agents/Stores/IWorkspaceStore.cs, src/PowerSharp.Agents/Stores/IThreadStore.cs, src/PowerSharp.Agents/Stores/IArtifactStore.cs, src/PowerSharp.Agents/Stores/InMemoryWorkspaceStore.cs, src/PowerSharp.Agents/Stores/InMemoryThreadStore.cs, src/PowerSharp.Agents/Stores/InMemoryArtifactStore.cs, src/PowerSharp.Agents/Stores/StoreJsonContext.cs
- Done when: The three store interfaces are asynchronous, keyed by principal and stream-based for decks, uploads and artifacts, with no member that needs a whole file in one array; the in-memory stores are the defaults; store records have source-generated JSON contracts; and a store contract suite exists that any implementation can run.
- Tests: tests/PowerSharp.Agents.Tests/Stores/StoreContractTests.cs (the shared suite, run on the in-memory stores) and a large-stream test that asserts bounded allocation.

#### T41.01.05 — Workspace model and catalog

- Status: done
- Estimate: M
- Depends on: T41.01.04, S01.09
- Spec: FR-AGT-021, FR-AGT-029, FR-AGT-032, SR-AGT-041, FR-AGT-020
- Files: src/PowerSharp.Agents/Workspaces/Workspace.cs, src/PowerSharp.Agents/Workspaces/IWorkspaceCatalog.cs, src/PowerSharp.Agents/Workspaces/WorkspaceCatalog.cs, src/PowerSharp.Agents/Workspaces/WorkspaceInfo.cs
- Done when: A workspace holds exactly one deck in a `PresentationSession` with history enabled and is created empty, from a configured template named by its ID, or from a stream in any format for which a reader is registered; the deck is stored as PPTX, and a source in another format is converted at creation and kept as an upload; the catalog lists, renames and deletes the workspaces of the calling principal only, with `PSA4101` for one that is missing or foreign; deleting removes the deck, threads, uploads, artifacts and snapshots from the stores; and the deck is returned as a PPTX stream at its current version on request.
- Tests: tests/PowerSharp.Agents.Tests/Workspaces/WorkspaceCatalogTests.cs (each way to create, an unknown template ID, rename, delete, a foreign principal, the same error for missing and foreign); WorkspaceDownloadTests.cs loads the downloaded stream and compares it with the session's deck.

#### T41.01.06 — Workspace lock and consistent reads

- Status: done
- Estimate: M
- Depends on: T41.01.05
- Spec: FR-AGT-022, NFR-AGT-009
- Files: src/PowerSharp.Agents/Workspaces/WorkspaceLock.cs, src/PowerSharp.Agents/Workspaces/WorkspaceAccess.cs
- Done when: Access to a workspace's deck is serialized by an asynchronous lock with one writer at a time or any number of readers, and writers are not starved; views, lint and renders run under the reader lock against one consistent version; waiting for the lock honours cancellation; and the catalogs may be called concurrently.
- Tests: tests/PowerSharp.Agents.Tests/Workspaces/WorkspaceLockTests.cs (writer preference, cancellation while waiting, a reader never sees a half-applied batch) and a stress test with a fixed seed.

#### T41.01.07 — Threads

- Status: done
- Estimate: M
- Depends on: T41.01.05
- Spec: FR-AGT-024, FR-AGT-505
- Files: src/PowerSharp.Agents/Threads/AgentThread.cs, src/PowerSharp.Agents/Threads/ThreadMessage.cs, src/PowerSharp.Agents/Threads/IThreadCatalog.cs, src/PowerSharp.Agents/Threads/ThreadCatalog.cs
- Done when: A thread belongs to one workspace and keeps its user messages, assistant messages with their tool calls, tool results and interaction records on the server, each with a stable ID; thread IDs are scoped to the principal, may be chosen by a client and are limited to 128 characters of letters, digits, `-`, `_` and `.`; and the bounds on messages per thread (default 2,000) and threads per workspace (default 50) fail the request that would exceed them with `PSA4110` and drop nothing.
- Tests: tests/PowerSharp.Agents.Tests/Threads/ThreadCatalogTests.cs (ID validation, the same ID under two principals, both bounds, message order and IDs, a foreign principal).

#### T41.01.08 — File-system stores

- Status: done
- Estimate: L
- Depends on: T41.01.04, T41.01.07
- Spec: FR-AGT-025, FR-AGT-026, FR-AGT-031, SR-AGT-040, SR-AGT-042
- Files: src/PowerSharp.Agents/Stores/FileSystem/FileSystemWorkspaceStore.cs, src/PowerSharp.Agents/Stores/FileSystem/FileSystemThreadStore.cs, src/PowerSharp.Agents/Stores/FileSystem/FileSystemArtifactStore.cs, src/PowerSharp.Agents/Stores/FileSystem/AtomicFile.cs, src/PowerSharp.Agents/Stores/FileSystem/DataRootLock.cs, src/PowerSharp.Agents/Stores/FileSystem/StoreLayout.cs, src/PowerSharp.Agents/Stores/FileSystem/FileSystemStores.cs, src/PowerSharp.Agents/Stores/FileSystem/StoreAccess.cs, src/PowerSharp.Agents/Stores/FileSystem/StoreFiles.cs
- Done when: The file-system stores use the layout of spec 41 §5.7, with directory names made only from server-generated IDs and SHA-256 digests; every file is written to a temporary file in the target directory, flushed and renamed over the target, and leftover temporary files are deleted at start-up; store files carry a schema version, and a file with a newer version than the host knows fails to load with `PSA4114` and is not rewritten; and a host takes an exclusive lock on its data root and refuses to start when another process holds it.
- Tests: tests/PowerSharp.Agents.Tests/Stores/FileSystemStoreTests.cs runs the store contract suite; CrashInjectionTests.cs stops a write at every step through an injected file-system shim and checks that the store comes back to the last complete state; PathSafetyTests.cs passes hostile titles, file names, thread IDs and principal names and checks that none reaches a path; DataRootLockTests.cs starts a second host on the same root.

#### T41.01.09 — Save points, unloading and recovery

- Status: done
- Estimate: M
- Depends on: T41.01.06, T41.01.08
- Spec: FR-AGT-027, FR-AGT-028
- Files: src/PowerSharp.Agents/Workspaces/WorkspaceSaver.cs, src/PowerSharp.Agents/Workspaces/WorkspaceLoader.cs, src/PowerSharp.Agents/Workspaces/IdleUnloader.cs
- Done when: A workspace with unsaved changes is saved a configurable time after the last change (default 5 s), before it is unloaded and at shutdown, and through the save call that runs use when they end or start waiting; a failed save keeps the deck in memory and is reported as `PSA4114`; an idle workspace is unloaded after a configurable time (default 30 minutes, P1) and loaded again on next use, with an empty undo history; and a workspace whose deck fails to load is reported with `PSA4114` and stays downloadable as stored, never deleted or repaired by the host.
- Tests: tests/PowerSharp.Agents.Tests/Workspaces/SavePointTests.cs with the test clock (the delay, a failing store, shutdown); UnloadReloadTests.cs (unload, reload, deck equality, empty history, a deck file that no longer loads).

#### T41.01.10 — Host facade, thread safety and API baseline

- Status: done
- Estimate: S
- Depends on: T41.01.09
- Spec: IR-AGT-001, IR-AGT-006, NFR-AGT-009, FR-AGT-003
- Files: src/PowerSharp.Agents/AgentHost.cs, src/PowerSharp.Agents/PublicAPI.Unshipped.txt
- Done when: `AgentHost` is constructed from `AgentHostOptions`, exposes the workspace and thread catalogs, saves every workspace with unsaved changes when it is disposed and may be called concurrently; every asynchronous member takes a `CancellationToken`; the public API follows the rules of spec 01 §12 and has a baseline; and the package builds with the trimming and AOT analyzers and no warning.
- Tests: tests/PowerSharp.Agents.Tests/AgentHostLifetimeTests.cs (construction, concurrent calls, disposal with unsaved changes); the baseline check of T01.03.01.

### S41.02 — Change feed and shared state

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S41.01, T39.01.09
- Spec: FR-AGT-023, FR-AGT-050..054, FR-AGT-070, FR-AGT-072..075, FR-AGT-505, FR-AGT-510, SR-AGT-010, NFR-AGT-001, NFR-AGT-004, TR-AGT-008
- Story: As a front end or an adapter, I want one small state document and an ordered change feed per workspace, so that I can show what the deck and the agent are doing without a second model of the deck.
- Acceptance criteria:
  1. Every committed change, from any origin, becomes one `DeckChange` with a sequence number and an origin that the host set.
  2. The state stays small and is emitted as snapshots or RFC 6902 patches; the patches applied in order reproduce the server's state exactly.
  3. `WatchAsync` replays inside the retained window and otherwise begins with a reset.
  4. A change made through an MCP endpoint that uses the host's session provider appears in the same feed.

#### T41.02.01 — Deck changes and origins

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-AGT-050, FR-AGT-051
- Files: src/PowerSharp.Agents/Changes/DeckChange.cs, src/PowerSharp.Agents/Changes/ChangeOrigin.cs, src/PowerSharp.Agents/Changes/ChangeFeed.cs, src/PowerSharp.Agents/Changes/OriginScope.cs
- Done when: Every commit notification of a workspace session becomes a `DeckChange` with a per-workspace sequence number that increases by one, the versions before and after, the origin, the created, changed and deleted refs and the refs of the affected slides; the origin (kind, channel, run ID, principal) is set by the host from the authenticated call and the running run and travels as the session's origin tag; no part of it is read from client or model input; and dry runs and rejected batches produce nothing.
- Tests: tests/PowerSharp.Agents.Tests/Changes/ChangeFeedTests.cs (sequence numbers, refs and affected slides for element, slide and deck-level changes, nothing for a dry run); OriginTests.cs (the origin of a user, an agent and a system change; origin fields forged in a request are ignored).

#### T41.02.02 — Operation log with origins

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T41.02.01, T40.30.02
- Spec: FR-AGT-054
- Files: src/PowerSharp.Agents/Changes/OperationLogBinding.cs
- Done when: The operation log of spec 40 EN-14 is enabled for workspace decks, each entry records the origin as its actor, and the file-system store keeps the log as `oplog.jsonl` in the workspace directory.
- Tests: tests/PowerSharp.Agents.Tests/Changes/OperationLogBindingTests.cs compares the log with the change feed for a scripted sequence of user, agent and system changes.

#### T41.02.03 — AgentUiState contracts and schema

- Status: done
- Estimate: M
- Depends on: T38.10.01
- Spec: FR-AGT-070, FR-AGT-073, SR-AGT-010
- Files: src/PowerSharp.Agents/State/AgentUiState.cs, src/PowerSharp.Agents/State/ClientState.cs, src/PowerSharp.Agents/State/AgentUiStateJsonContext.cs
- Done when: `AgentUiState` has the members and shapes of spec 41 §5.2 (`seq`, `workspace`, `slides`, `run`, `interactions`, `lint`, `artifacts`, `plan`, `focus`) with source-generated contracts: camelCase, `schemaVersion`, refs in canonical form and no null-valued optional member inside array items; the schema generator of E38 publishes its versioned JSON Schema and that of the `client` member; and the type has no member that can hold slide content, an interaction payload or deck text other than the deck title and slide titles.
- Tests: tests/PowerSharp.Agents.Tests/State/AgentUiStateContractTests.cs (the §5.2 sample as a golden file, validation against the published schema, stable bytes) and a snapshot of the schema.

#### T41.02.04 — State builder

- Status: done
- Estimate: M
- Depends on: T41.02.01, T41.02.03, T38.04.06
- Spec: FR-AGT-053, FR-AGT-073, FR-AGT-074, FR-AGT-075, FR-AGT-027, FR-AGT-028
- Files: src/PowerSharp.Agents/State/StateBuilder.cs, src/PowerSharp.Agents/State/SlideSummaryIndex.cs, src/PowerSharp.Agents/State/LintSummary.cs
- Done when: The state is updated after every deck change from any origin, under the workspace lock and before the change feed hands the change to any subscriber, so that a run can emit it before its next event; each slide summary carries `rev`, and a change that is not scoped to slides advances `rev` on every slide; lint findings are capped (default 50) with total counts per severity and refreshed for the slides a change affected; `canUndo`, `canRedo`, `saved` and `error` follow the workspace, with a failed save shown as `PSA4114` and both undo flags false after a reload; and `focus` names the slide and refs the running run changed last (P1) and is null when no run is active.
- Tests: tests/PowerSharp.Agents.Tests/State/StateBuilderTests.cs (the `rev` rule for each kind of change, the lint cap and counts, `focus`, the undo flags after a reload, a failed save).

#### T41.02.05 — State patches

- Status: done
- Estimate: M
- Depends on: T41.02.04
- Spec: FR-AGT-072, TR-AGT-008, NFR-AGT-004
- Files: src/PowerSharp.Agents/State/StatePatch.cs, src/PowerSharp.Agents/State/StatePatchWriter.cs
- Done when: The patch from one state to the next follows spec 41 §6.3: only `add`, `remove` and `replace`, the replacement of `/seq` first, arrays compared by position with appended items added at `/-` and replaced as a whole otherwise, and a snapshot instead of a patch larger than half of the state; `seq` increases by one with every update; and the same two states always give the same bytes.
- Tests: tests/PowerSharp.Agents.Tests/State/StatePatchTests.cs (a golden patch per rule; a snapshot of a 200-slide deck under 64 KiB and the patch for a change to one slide under 2 KiB); StatePatchPropertyTests.cs generates random sequences of deck changes from a fixed seed, applies the emitted patches in order with an RFC 6902 applier that is written in the test project and shares no code with the writer, and compares the result with the server's state byte for byte.

#### T41.02.06 — Workspace event stream

- Status: done
- Estimate: M
- Depends on: T41.02.05
- Spec: FR-AGT-052, FR-AGT-510, FR-AGT-505, IR-AGT-001
- Files: src/PowerSharp.Agents/Events/WorkspaceEvent.cs, src/PowerSharp.Agents/Events/WorkspaceEventLog.cs, src/PowerSharp.Agents/Events/BoundedSendQueue.cs, src/PowerSharp.Agents/AgentHost.Watch.cs
- Done when: `GetStateAsync` returns the current snapshot; `WatchAsync` delivers changes and state updates in sequence order, replays from a given sequence number inside the retained window (default the last 1,000 events per workspace) and otherwise begins with a reset event that carries a full snapshot; and every subscriber has a bounded send queue (default 1,000 events or 4 MiB), so that one that falls behind is disconnected and can attach again and replay.
- Tests: tests/PowerSharp.Agents.Tests/Events/WorkspaceEventStreamTests.cs (order, replay, a reset outside the window, a slow subscriber, cancellation, a foreign principal).

#### T41.02.07 — Session provider and changes from other doors

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T41.02.01, T39.01.10
- Spec: FR-AGT-023, FR-AGT-051
- Files: src/PowerSharp.Agents/Sessions/WorkspaceSessionProvider.cs
- Done when: The host implements `IPresentationSessionProvider` of `PowerSharp.Ai` without a reference to `PowerSharp.Mcp`: a caller sees the principal's workspace decks as open decks under stable handles, a call through the provider takes the workspace lock like any other, and a change made through it reaches the change feed and the state with origin kind `agent` and the channel the provider was created for (`mcp`).
- Tests: tests/PowerSharp.Agents.Tests/Sessions/WorkspaceSessionProviderTests.cs (handles stable across unload and reload, no deck of another principal, a change through the provider in the feed with its origin).

#### T41.02.08 — State and change-feed benchmarks

- Status: todo
- Priority: P1
- Estimate: S
- Depends on: T41.02.06, T35.02.06
- Spec: NFR-AGT-001, NFR-AGT-004
- Files: benchmarks/PowerSharp.Benchmarks/Agents/StateUpdateBenchmarks.cs
- Done when: Benchmarks with budget metadata measure the time from a committed change to the matching state update leaving the host for a 100-slide deck (budget 20 ms, rendering excluded), the size of a state snapshot of a 200-slide deck (budget 64 KiB) and the size of the patch for a change to one slide (budget 2 KiB).
- Tests: The benchmarks in the nightly job.

### S41.03 — Runs and the deck agent loop

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: T41.02.06, T39.01.08, T39.16.02
- Spec: IR-AGT-003, FR-AGT-071, FR-AGT-090..102, FR-AGT-108, FR-AGT-109, FR-AGT-502, FR-AGT-506, FR-AGT-515, NFR-AGT-002, NFR-AGT-010, TR-AGT-001, TR-AGT-018
- Story: As a person working on a deck, I want an agent that plans and applies changes through PowerSharp's tools while I watch, within limits I can rely on, so that I can ask for a deck in words.
- Acceptance criteria:
  1. The deck agent is a tool loop that the host executes over the caller's streaming chat client; tools reach the model as declarations only.
  2. Each run has one ordered event stream, and a workspace has at most one active run.
  3. Budgets, retries, cancellation and version guards work as specified, and no batch is ever partly applied.
  4. With the scripted chat client a run is byte-identical on every Tier 1 RID.

#### T41.03.01 — Agent events

- Status: done
- Estimate: S
- Depends on: none
- Spec: IR-AGT-003, FR-AGT-092
- Files: src/PowerSharp.Agents/Events/AgentEvent.cs, src/PowerSharp.Agents/Events/AgentEventJsonContext.cs, src/PowerSharp.Agents/Events/RunEventLog.cs
- Done when: `AgentEvent` is a closed hierarchy of immutable records with the events of spec 41 §5.1 and source-generated JSON contracts, and each run has one totally ordered stream in which every event has a sequence number.
- Tests: tests/PowerSharp.Agents.Tests/Events/AgentEventContractTests.cs (a golden file per event, sequence rules, no public constructor outside the assembly).

#### T41.03.02 — Run registry and lifecycle

- Status: done
- Estimate: M
- Depends on: T41.03.01
- Spec: FR-AGT-090, FR-AGT-091, FR-AGT-029, FR-AGT-102, IR-AGT-001
- Files: src/PowerSharp.Agents/Runs/AgentRun.cs, src/PowerSharp.Agents/Runs/RunRegistry.cs, src/PowerSharp.Agents/Runs/RunState.cs, src/PowerSharp.Agents/AgentHost.Runs.cs, tests/PowerSharp.Agents.TestKit/AgentTestHost.cs
- Done when: `StartRunAsync` creates a run with a server-assigned ID in the state machine of spec 41 §6.1, appends the user message to the thread and emits `RunStarted` and a state snapshot; a workspace has at most one run that is running or waiting, and another start fails with `PSA4102` or `PSA4103`; `AttachAsync` delivers a run's events from a sequence number to the owning principal and `CancelRunAsync` reaches the run; when a run ends the final assistant message is appended to the thread, the workspace is saved and a final state shows the outcome, the usage totals and the deck versions the run produced; deleting a workspace cancels its runs; and the test kit builds an `AgentHost` with the scripted chat client, a fixed ID source and the test clock.
- Tests: tests/PowerSharp.Agents.Tests/Runs/RunLifecycleTests.cs (each transition of §6.1 on the scripted chat client, both refusals, the final state and thread, attach by the owner and by another principal, delete during a run).

#### T41.03.03 — Model loop

- Status: done
- Estimate: L
- Depends on: T41.03.02
- Spec: FR-AGT-093, FR-AGT-094, FR-AGT-074, FR-AGT-108, TR-AGT-001
- Files: src/PowerSharp.Agents/Runs/DeckAgentLoop.cs, src/PowerSharp.Agents/Runs/ToolDispatcher.cs, src/PowerSharp.Agents/Runs/RunToolSet.cs
- Done when: The deck agent is a tool-calling loop over the streaming API of the chat client from `ChatClientFactory`; tools are given to it as declarations only and executed by the host, so that function-invoking middleware in the chat client cannot run one; the tool set is `PowerSharpTools.Create` bound to the workspace's session and filtered by `ToolsetOptions`, plus the host tools and the extra tools, and a call that names anything else is answered with `PSA4111` and not executed; no tool for file-system access, network access, code execution or process launching is offered; text is emitted as it arrives; tool calls are handled in the order the model gave them, mutating calls one at a time and read-only calls concurrently under the reader lock with their events in call order; and the state update for a change is emitted before the tool result that names its version.
- Tests: tests/PowerSharp.Agents.Tests/Runs/DeckAgentLoopTests.cs on the scripted chat client (text only, tool calls, an unknown tool, concurrent read-only calls with a fixed event order, a chat client wrapped in function-invoking middleware that must not execute anything, the list of offered tools against a deny-list of capabilities); StateBeforeResultTests.cs.

#### T41.03.04 — Instructions and context builder

- Status: done
- Estimate: M
- Depends on: T41.03.03, T38.02.07, T38.02.08
- Spec: FR-AGT-095, FR-AGT-071, FR-AGT-502, FR-AGT-506
- Files: src/PowerSharp.Agents/Runs/Prompts/RunInstructions.v1.md, src/PowerSharp.Agents/Runs/ContextBuilder.cs, src/PowerSharp.Agents/Runs/HistoryBudget.cs, src/PowerSharp.Agents/Runs/ClientStateValidator.cs
- Done when: The instructions are a versioned embedded resource with a static prefix; each model request is laid out as spec 41 §6.5 says (instructions, tool declarations ordered by name, the thread within the history budget, one context block inside the delimiters of spec 38 §5.4 with the budgeted outline, the current slide, the selected refs and the attachment list, then the person's message); from state that a client sends only the `client` member is read, validated against its schema, with refs that do not exist in the deck dropped; old turns are dropped by host code, oldest first except the first user message, with tool-call and tool-result pairs kept together and tool results older than the last three turns replaced by one host-written line; and no text from a deck, an upload or a client can change the tool set, the approval policy, the budget, the principal or the origin.
- Tests: tests/PowerSharp.Agents.Tests/Runs/ContextBuilderTests.cs (golden requests, a prefix that is byte-stable across the turns of a run, delimiter spoofing in deck text and client state, trimming that keeps pairs together); ClientStateValidatorTests.cs (unknown members, refs of another deck, oversized values).

#### T41.03.05 — Version guard and the agent's undo

- Status: done
- Estimate: S
- Depends on: T41.03.03, T38.11.01
- Spec: FR-AGT-096, FR-AGT-101, FR-AGT-515
- Files: src/PowerSharp.Agents/Runs/ObservedVersion.cs, src/PowerSharp.Agents/Runs/RunUndoGuard.cs
- Done when: The host tracks the highest deck version that a tool result or context block of the run has named and passes it as `IfMatchVersion` on every mutating tool call, so that a batch planned against a stale read is rejected with `PSA3801` and the model reads again; changes from other origins are accepted while a run is running or waiting and serialized with the run's calls by the workspace lock; and the run's `undo` reverts only a batch that the same run committed and that is still the latest change of the deck, and is otherwise refused with `PSA3801` with nothing reverted.
- Tests: tests/PowerSharp.Agents.Tests/Runs/VersionGuardTests.cs (a change from another origin between a read and a write of the run, then the model's new read and retry); RunUndoGuardTests.cs (the run's own batch, a person's later edit, a batch of an earlier run).

#### T41.03.06 — Budgets, retries and failures

- Status: done
- Estimate: M
- Depends on: T41.03.03
- Spec: FR-AGT-097, FR-AGT-099, FR-AGT-100
- Files: src/PowerSharp.Agents/Runs/RunBudgetTracker.cs, src/PowerSharp.Agents/Runs/ModelCallRetry.cs, src/PowerSharp.Agents/Runs/RepeatedFailureGuard.cs
- Done when: A run is limited by `RunBudget` (defaults: 40 model calls, 120 tool calls, 10 minutes of wall time without the time spent waiting for a person, and token limits when the client reports usage) and ends as failed with `PSA4108` when it exceeds one, with committed changes kept and undoable; a failure of the chat client is retried at most a configurable number of times (default 2, with backoff from `TimeProvider`) only when nothing of that model call has been emitted, and otherwise ends the run with `PSA4109` and a message that contains no credential, key or endpoint secret; and a tool failure goes back to the model as the error JSON of spec 38 §6.3, while the same failing call repeated more than a configurable number of times (default 3) ends the run with `PSA4108`.
- Tests: tests/PowerSharp.Agents.Tests/Runs/RunBudgetTests.cs (each limit with the test clock, waiting time not counted); ModelFailureTests.cs (a failure before and after the first delta, a client whose exception text carries a key and an address); RepeatedFailureTests.cs.

#### T41.03.07 — Cancellation

- Status: done
- Estimate: M
- Depends on: T41.03.03
- Spec: FR-AGT-098
- Files: src/PowerSharp.Agents/Runs/RunCancellation.cs
- Done when: Cancelling a run stops the model stream and a tool in progress within 200 ms, rolls back a batch that is in flight so that no batch is ever partly applied, and ends the run as `cancelled`; batches committed earlier in the run stay and remain undoable.
- Tests: tests/PowerSharp.Agents.Tests/Runs/RunCancellationTests.cs cancels a scripted run at every await point through an injected checkpoint hook and checks the deck version, the history, the final event and the 200 ms bound.

#### T41.03.08 — Telemetry

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T41.03.03, T01.08.03
- Spec: FR-AGT-109
- Files: src/PowerSharp.Agents/Diagnostics/AgentTelemetry.cs
- Done when: Runs, model calls and tool calls produce `Activity` spans and metrics with the names and attributes of the OpenTelemetry generative-AI conventions through `System.Diagnostics`, without prompt, response or document content unless `LogContent` is set.
- Tests: tests/PowerSharp.Agents.Tests/Diagnostics/AgentTelemetryTests.cs with an `ActivityListener` and a `MeterListener` (the span tree, the names, and a canary string in the deck and the prompt that must not appear by default).

#### T41.03.09 — Determinism of runs

- Status: todo
- Estimate: S
- Depends on: T41.03.06, T41.03.07, T36.16.03
- Spec: NFR-AGT-010, TR-AGT-018, TR-AGT-001
- Files: tests/PowerSharp.Agents.Tests/Determinism/RunDeterminismTests.cs, tests/PowerSharp.Agents.TestKit/NetworkGuard.cs
- Done when: With the scripted chat client, a fixed ID source and the test clock, a scripted run with tool calls produces byte-identical event streams, states, thread files and saved decks on repeated runs and, through the cross-RID comparison, on every Tier 1 RID; and a guard in the test kit, built on the runtime's socket and name-resolution events, fails any test of this epic's test projects that reaches an address other than loopback.
- Tests: The tests themselves, in the cross-RID job of T36.16.03.

#### T41.03.10 — First-events latency benchmark

- Status: todo
- Priority: P1
- Estimate: XS
- Depends on: T41.03.02, T35.02.06
- Spec: NFR-AGT-002
- Files: benchmarks/PowerSharp.Benchmarks/Agents/RunStartBenchmarks.cs
- Done when: A benchmark with budget metadata shows that `RunStarted` and the state snapshot leave the host within 100 ms of the request for a loaded workspace, with a chat client that never answers.
- Tests: The benchmark in the nightly job.

#### T41.03.11 — Runs that a restart broke off

- Status: done
- Estimate: S
- Depends on: T41.03.06
- Spec: FR-AGT-091
- Files: src/PowerSharp.Agents/Runs/RunRegistry.cs, src/PowerSharp.Agents/Workspaces/WorkspaceLoader.cs
- Done when: When a workspace is loaded whose saved state has a run that was `running` or `waiting`, its interactions are dropped, the run is marked failed with `PSA4114` as spec section 6.8 says, the thread stays usable, and a new run can start.
- Tests: tests/PowerSharp.Agents.Tests/Runs/RunRecoveryTests.cs loads a workspace that was saved in the middle of a run.

### S41.04 — Interactions and approvals

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: T41.03.04, T41.03.05, T41.03.06, T41.03.07
- Spec: FR-AGT-110, FR-AGT-130..142, FR-AGT-900, FR-AGT-904, SR-AGT-011, RR-AGT-005, TR-AGT-002
- Story: As a person, I want to be asked before the agent does anything destructive, with a summary I can trust and a picture of before and after, so that I stay in control of my deck.
- Acceptance criteria:
  1. Whether a call needs approval is decided by host code from a dry run, and the summary a person reads is written by host code.
  2. An approval applies exactly what was shown, or nothing.
  3. Only a structured response that names the interaction and validates against its schema resolves it; free text never does.
  4. Outline review and `ask_user` work, interactions expire, and the scenario suite passes.

#### T41.04.01 — Interaction model and response schemas

- Status: done
- Estimate: S
- Depends on: T38.03.04
- Spec: FR-AGT-130, SR-AGT-011
- Files: src/PowerSharp.Agents/Interactions/Interaction.cs, src/PowerSharp.Agents/Interactions/InteractionPayload.cs, src/PowerSharp.Agents/Interactions/InteractionResponse.cs, src/PowerSharp.Agents/Interactions/ResponseSchemas.cs, src/PowerSharp.Agents/Interactions/InteractionJsonContext.cs
- Done when: An interaction has an ID, a kind (`approval`, `outlineReview`, `input`, `choice`), a title and a message in plain text, a JSON Schema for the response, an expiry time and a payload that depends on the kind; response schemas are flat (string, number, integer, boolean and enumeration members) except for the outline; the response shapes are those of SR-AGT-011; and responses are checked with the schema validator of spec 38.
- Tests: tests/PowerSharp.Agents.Tests/Interactions/InteractionContractTests.cs (a golden file per kind, the flatness rule, valid and invalid responses per shape).

#### T41.04.02 — Waiting, resume, idempotency and expiry

- Status: done
- Estimate: M
- Depends on: T41.04.01
- Spec: FR-AGT-131, FR-AGT-132, FR-AGT-133, FR-AGT-142, FR-AGT-098, IR-AGT-001
- Files: src/PowerSharp.Agents/Interactions/InteractionRegistry.cs, src/PowerSharp.Agents/Runs/ResumeHandler.cs, src/PowerSharp.Agents/AgentHost.Resume.cs
- Done when: A run with open interactions is `waiting`: it saves the workspace and the thread and emits `InteractionRequested` and `RunFinished` (waiting); `ResumeRunAsync` continues it as the same run only when one call answers every open interaction, and the failures `PSA4103`, `PSA4104`, `PSA4105` and `PSA4106` change neither the deck nor the run; a resume call identical to the one already accepted for that segment returns the same outcome and applies nothing twice; interactions expire after a configurable time (default 30 minutes), which cancels the run and leaves the deck unchanged; cancelling a run closes its open interactions as cancelled; and no free text resolves an approval, an outline review or a choice.
- Tests: tests/PowerSharp.Agents.Tests/Interactions/ResumeTests.cs (each failure code, an identical resume sent twice, expiry with the test clock, cancel while waiting, a user message that says "approved" instead of a response).

#### T41.04.03 — Impact policy from a dry run

- Status: done
- Estimate: M
- Depends on: T41.04.02, T39.01.05
- Spec: FR-AGT-134, FR-AGT-140, IR-AGT-007
- Files: src/PowerSharp.Agents/Approvals/ImpactAnalyzer.cs, src/PowerSharp.Agents/Approvals/ApprovalDecider.cs, src/PowerSharp.Agents/Approvals/HostApprovalHandler.cs
- Done when: For every mutating tool call the host runs a dry run at the deck version the model last observed, returns an engine rejection to the model as an error without asking anyone, and computes the impact (slides and elements created, changed and deleted, by slide, and whether masters, layouts, the theme, the slide size or deck properties are touched); `ApprovalMode.None`, `Impact` and `Always` decide as FR-AGT-134 says, with the configurable thresholds and the stricter mode per channel; nothing in the model's output can change the decision; and the host is the `IApprovalHandler` of the tools it runs, so that one policy covers a destructive tool whichever feature calls it.
- Tests: tests/PowerSharp.Agents.Tests/Approvals/ImpactPolicyTests.cs (a case on each side of every threshold of FR-AGT-134, the three modes, a stricter mode for one channel, tool arguments that claim approval was given).

#### T41.04.04 — Approval binding and application

- Status: done
- Estimate: M
- Depends on: T41.04.03
- Spec: FR-AGT-135, FR-AGT-137
- Files: src/PowerSharp.Agents/Approvals/ApprovalDigest.cs, src/PowerSharp.Agents/Approvals/ApprovalExecutor.cs
- Done when: An approval is bound to the SHA-256 of the canonical JSON of the proposed operations and the deck version of its dry run; on approval the host applies exactly those operations with `IfMatchVersion`; when the deck has changed in between it applies nothing, reports `PSA4107` to the model as the tool result and lets the run continue; a decline leaves the deck unchanged and goes to the model as the tool result with the person's comment as delimited data; an approval of `apply_operations` accepts no edited arguments; and after a decline the remaining mutating calls of that turn are not executed and are answered with the decline (spec 41 §6.1).
- Tests: tests/PowerSharp.Agents.Tests/Approvals/ApprovalExecutorTests.cs (approved, stale, declined with a comment that contains an instruction, edited arguments, the remaining calls of a turn, a stable digest).

#### T41.04.05 — Approval summaries and previews

- Status: done
- Estimate: M
- Depends on: T41.04.04, T41.05.01, T38.05.08, T38.03.06
- Spec: FR-AGT-136, RR-AGT-005
- Files: src/PowerSharp.Agents/Approvals/ImpactSummaryWriter.cs, src/PowerSharp.Agents/Canvas/ApprovalPreviewRenderer.cs
- Done when: An approval payload contains a summary that host code writes from the dry-run result with catalog templates (slides and elements created, changed and deleted, by slide), the affected slide refs and references to before and after images; text written by the model appears only as the agent's explanation, marked as such; previews show each affected slide before and after up to a configurable number (default 6) with a count of the rest; the after image is rendered from the proposed state inside a transaction that is rolled back under the writer lock, so that no reader sees the proposed state and no commit notification is published; changed regions are outlined with `RenderDiff`; and a deleted slide is shown with its before image only.
- Tests: tests/PowerSharp.Agents.Tests/Approvals/ImpactSummaryTests.cs (golden summaries, a model explanation that imitates a summary); ApprovalPreviewTests.cs (visual baselines, no change-feed entry and no version change after rendering, a concurrent reader that never sees the proposed state, more affected slides than the limit).

#### T41.04.06 — Outline review

- Status: done
- Estimate: S
- Depends on: T41.04.04, T38.08.01
- Spec: FR-AGT-138
- Files: src/PowerSharp.Agents/Approvals/OutlineReview.cs
- Done when: A call to `build_from_outline` asks the person to review the outline by default; the response may carry `editedArgs` with a replacement outline, which is validated against the `DeckOutline` schema and the limits of the builder before it replaces the model's, changes no other argument, and is rejected with `PSA4106` when it is invalid.
- Tests: tests/PowerSharp.Agents.Tests/Approvals/OutlineReviewTests.cs (approved as it is, approved with edits, invalid edits, an attempt to change another argument, review switched off by the policy).

#### T41.04.07 — The ask_user host tool

- Status: done
- Estimate: S
- Depends on: T41.04.02
- Spec: FR-AGT-139, FR-AGT-900, FR-AGT-904
- Files: src/PowerSharp.Agents/Runs/HostTools/AskUserTool.cs, src/PowerSharp.Agents/Runs/HostTools/HostToolRegistry.cs, src/PowerSharp.Ai/Tools/ReservedToolNames.cs
- Done when: `ask_user` is offered in every run with a JSON schema and annotations (not read-only, not destructive, not idempotent); it creates an `input` interaction from a flat schema of at most 8 fields or a `choice` interaction from 2 to 8 options; a schema that asks for passwords, keys, tokens or payment data, by field format or by name pattern, is refused with `PSA4106`; the answers go back to the model as delimited data; and host tools are listed only inside runs, are not created by `PowerSharpTools.Create` or listed by the MCP server, and have their names reserved in the tool registry of `PowerSharp.Ai`, so that registering another tool under one of them fails.
- Tests: tests/PowerSharp.Agents.Tests/Runs/AskUserToolTests.cs (fields, options, both limits, each refused pattern, an answer that contains an instruction); tests/PowerSharp.Ai.Tests/Tools/ReservedToolNamesTests.cs.

#### T41.04.08 — Interaction records

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T41.04.04, T41.02.02
- Spec: FR-AGT-141
- Files: src/PowerSharp.Agents/Interactions/InteractionRecorder.cs
- Done when: Every interaction and its outcome (who answered, when and what was decided) is recorded in the thread and, for a change it allowed, in the actor field of that change's operation-log entry.
- Tests: tests/PowerSharp.Agents.Tests/Interactions/InteractionRecorderTests.cs (approved, declined, cancelled and expired interactions in the thread; the log entry of an approved change).

#### T41.04.09 — Extra tools under the policy

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T41.04.03
- Spec: FR-AGT-110, FR-AGT-502
- Files: src/PowerSharp.Agents/Runs/ExtraToolAdapter.cs
- Done when: Extra tools supplied by the host have unique names that shadow no PowerSharp tool and no host tool, which is checked when the host is constructed; their results reach the model only as delimited data; and a call to one that is not annotated read-only needs approval unless the host marks the tool as trusted.
- Tests: tests/PowerSharp.Agents.Tests/Runs/ExtraToolTests.cs (a name clash, a result that contains an instruction, approval for a tool that is not read-only, a trusted tool).

#### T41.04.10 — Host scenario suite

- Status: done
- Estimate: L
- Depends on: T41.04.05, T41.04.06, T41.04.07, T41.05.04, T41.03.09, T36.20.01
- Spec: TR-AGT-002, TR-AGT-001
- Files: tests/PowerSharp.Agents.Tests/Scenarios/ScenarioTests.cs, tests/PowerSharp.Agents.Tests/Scenarios/Scripts/*.json, tests/PowerSharp.Agents.TestKit/ScenarioRunner.cs
- Done when: A scenario suite on the scripted chat client, a fixed ID source and the test clock covers: a deck from a prompt, an edit with a selection, approval accepted, declined, stale and expired, outline review with edits, `ask_user`, cancel in the middle of a batch, budget exceeded, model failure and retry, a person's edit during a run, undo after a run, unload and reload, and crash recovery of the file stores at every write step; each scenario stores its event stream and final state as snapshots; and the runner is reusable by the adapter and server tests.
- Tests: The suite itself, on the Tier 1 CI legs.

### S41.05 — Canvas, user edits, uploads, exports and artifacts

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: T41.02.06, T38.05.09
- Spec: FR-AGT-007, FR-AGT-160..168, FR-AGT-903, RR-AGT-001..004, RR-AGT-006, NFR-AGT-005, NFR-AGT-011, TR-AGT-019
- Story: As a person, I want to see my slides, point at an element, make a direct change, attach files and download results, through the same engine the agent uses, so that nothing I do can disagree with what the agent sees.
- Acceptance criteria:
  1. Slide images, hit maps and thumbnails are served to the owning principal and are byte-stable per slide `rev`, size and format.
  2. A person's edits, undo, redo and checkpoints go through the operations engine with a required version guard and origin `user`.
  3. Uploads are typed by their content and limited; exports write only into the artifact store.
  4. A test proves that every member that changes a deck ends in `Apply`, `History` or `DeckBuilder`.

#### T41.05.01 — Slide images

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-AGT-160, RR-AGT-001, RR-AGT-002, RR-AGT-003, RR-AGT-006, NFR-AGT-011
- Files: src/PowerSharp.Agents/Canvas/ICanvasService.cs, src/PowerSharp.Agents/Canvas/CanvasService.cs, src/PowerSharp.Agents/Canvas/SlideImage.cs, src/PowerSharp.Agents/Canvas/ImageSizing.cs
- Done when: The canvas service returns an image of a workspace slide to the owning principal for a requested box, fitted to the slide's aspect ratio, rounded to whole pixels and capped by the server limit (default 4 megapixels), rendered under the reader lock with `RenderForVision` without marks, badges or outlines; the response states the pixel width and height, the scale in pixels per point, the deck version and the slide `rev`; the image shows the slide exactly as an image export of that slide at that size does, and a hidden slide renders like any other; the format is PNG by default or another format that the raster backend encodes; the same slide, `rev`, size and format give identical bytes; and all of it works with the managed rasterizer alone.
- Tests: tests/PowerSharp.Agents.Tests/Canvas/CanvasImageTests.cs (the sizing rules, the cap, the stated metadata, identical bytes, equality with the image export, a hidden slide, a second format, a foreign principal) and visual baselines for three fixture slides.

#### T41.05.02 — Hit maps

- Status: done
- Estimate: S
- Depends on: T41.05.01
- Spec: FR-AGT-161, RR-AGT-004
- Files: src/PowerSharp.Agents/Canvas/HitMap.cs, src/PowerSharp.Agents/Canvas/HitMapJsonContext.cs
- Done when: The canvas service returns the hit map of a slide image for a requested `MarkScope` (top-level shapes by default, or with group members): ref, kind and the axis-aligned box of the rendered element in image pixels as the `MarkMap` reports it, ordered back to front, for the same version and size as the image; and a hit map contains no deck text.
- Tests: tests/PowerSharp.Agents.Tests/Canvas/HitMapTests.cs (rotated, grouped and overlapping shapes against the `MarkMap`, the order, both scopes, a canary text in the deck that must not appear).

#### T41.05.03 — Thumbnails

- Status: done
- Estimate: XS
- Depends on: T41.05.01
- Spec: FR-AGT-162
- Files: src/PowerSharp.Agents/Canvas/CanvasService.Thumbnails.cs
- Done when: Slide thumbnails (default long edge 320 px) are served through the same path and by the same rules as slide images.
- Tests: tests/PowerSharp.Agents.Tests/Canvas/ThumbnailTests.cs.

#### T41.05.04 — User edits, undo, redo and checkpoints

- Status: done
- Estimate: M
- Depends on: T38.06.04, T38.11.01
- Spec: FR-AGT-163, FR-AGT-007, IR-AGT-001
- Files: src/PowerSharp.Agents/Edits/UserEdit.cs, src/PowerSharp.Agents/Edits/UserEditResult.cs, src/PowerSharp.Agents/AgentHost.Edits.cs
- Done when: `ApplyUserEditAsync` applies an operations batch for a person atomically with origin kind `user` and a required `IfMatchVersion`, and returns the `ApplyResult`; undo, redo and named checkpoints are offered the same way through `History`; a stale or missing version changes nothing; and every call takes the writer lock and reaches the change feed and the state.
- Tests: tests/PowerSharp.Agents.Tests/Edits/UserEditTests.cs (apply, a stale and a missing guard, undo and redo across agent and user changes, checkpoints, the origin in the feed, a foreign principal).

#### T41.05.05 — Uploads

- Status: done
- Estimate: M
- Depends on: S14.07, S01.09
- Spec: FR-AGT-164, FR-AGT-167
- Files: src/PowerSharp.Agents/Uploads/UploadService.cs, src/PowerSharp.Agents/Uploads/ContentTypeSniffer.cs, src/PowerSharp.Agents/Uploads/UploadRecord.cs, src/PowerSharp.Agents/Artifacts/IArtifactCatalog.cs
- Done when: Uploads are accepted only within the size and count limits (defaults: 512 MB for a deck, 25 MB for an image or source document, 20 files per workspace), enforced while the stream is read; the type is decided from the content, never from the file name or the declared media type; a type outside the allow-list (decks that a registered reader accepts, raster images and SVG that spec 14 decodes, plain text, Markdown and CSV) is rejected with `PSA4112`; stored names are generated by the server; and uploads are readable only by the owning principal and removed with their workspace.
- Tests: tests/PowerSharp.Agents.Tests/Uploads/UploadTests.cs (a limit reached in the middle of a stream, the file count, each allowed type, a spoofed extension and media type, a polyglot file, text that is not valid UTF-8, a foreign principal).

#### T41.05.06 — Attachments for the model

- Status: done
- Estimate: S
- Depends on: T41.05.05, T41.03.04
- Spec: FR-AGT-165, FR-AGT-108
- Files: src/PowerSharp.Agents/Runs/AttachmentBuilder.cs
- Done when: An attachment reaches a model only as an image content part within the vision budget, as delimited text within a token budget, or as a deck or import source that is registered with the session and described through tools; no bytes of a document are placed in instructions; and a run has no other way to read an upload.
- Tests: tests/PowerSharp.Agents.Tests/Runs/AttachmentBuilderTests.cs (an image scaled to the budget, text cut at the budget with a marker, a deck registered as a source, an instruction inside a Markdown upload that stays inside the delimiters).

#### T41.05.07 — Exports and artifacts

- Status: done
- Estimate: M
- Depends on: T41.05.05, T41.03.03, T27.22.04, T39.01.06
- Spec: FR-AGT-166, FR-AGT-167, FR-AGT-168, FR-AGT-505
- Files: src/PowerSharp.Agents/Artifacts/ArtifactCatalog.cs, src/PowerSharp.Agents/Artifacts/ArtifactRecord.cs, src/PowerSharp.Agents/Artifacts/WorkspaceExportOutputResolver.cs, src/PowerSharp.Agents/Artifacts/ExportService.cs, src/PowerSharp.Agents/Artifacts/RetentionSweeper.cs
- Done when: Exports started by a run or by a person run through `ExportOperations.ExecuteAsync` with an `IExportOutputResolver` that writes only into the workspace's artifact store; each produces an artifact record with ID, name, media type, size, SHA-256 and the deck version it was made from, and an `ArtifactCreated` event when a run started it; passwords and signing keys come only from the host's `IExportSecretResolver`, and a value that a model or a front end supplies is refused; artifacts are readable only by the owning principal and are removed with their workspace or after the retention time (default 7 days); and the bound on artifact bytes per workspace (default 2 GiB) fails the export that would exceed it.
- Tests: tests/PowerSharp.Agents.Tests/Artifacts/ExportServiceTests.cs (a PDF and a PNG export, the record fields, an output request outside the store, a password in tool arguments, retention with the test clock, the byte bound, a foreign principal, an export started by a scripted run).

#### T41.05.08 — Render cache and canvas benchmarks

- Status: todo
- Priority: P1
- Estimate: S
- Depends on: T41.05.03, T40.34.03, T35.02.06
- Spec: FR-AGT-162, NFR-AGT-005
- Files: src/PowerSharp.Agents/Canvas/CanvasCacheBinding.cs, benchmarks/PowerSharp.Benchmarks/Agents/CanvasBenchmarks.cs
- Done when: The canvas service uses the render cache of spec 40 EN-18 when the host configures one; and benchmarks with budget metadata show that serving a canvas image adds no more than 15 ms to the render time of the slide, and stays under 10 ms when the render cache holds it.
- Tests: tests/PowerSharp.Agents.Tests/Canvas/CanvasCacheTests.cs (a hit, a miss after a change to that slide, the same bytes with and without the cache); the benchmarks in the nightly job.

#### T41.05.09 — One engine behind every door

- Status: done
- Estimate: S
- Depends on: T41.05.04, T41.05.07, T41.04.04
- Spec: TR-AGT-019, FR-AGT-007, FR-AGT-903, IR-AGT-001
- Files: tests/PowerSharp.Agents.Tests/Architecture/DeckMutationPathTests.cs
- Done when: A test lists every member of `AgentHost` and its catalogs that changes a deck, calls each one on a session with a recording engine, and proves that the deck's version moves only through `Apply`, `History` or `DeckBuilder`; a new public member that takes a workspace and is not on the read-only list or the tested list fails the test; and the public API baseline contains every member of the spec 41 §3.3 sketch, except `RunRequest.ClientTools`, which T41.15.01 adds in M6 (the test names it and fails when it is there, so that the exception has to go).
- Tests: The test itself.

#### T41.05.10 — Uploads that the reader repaired

- Status: done
- Estimate: S
- Depends on: T41.05.05
- Spec: FR-AGT-164
- Files: src/PowerSharp.Agents/Uploads/UploadRecord.cs
- Done when: The record of an uploaded deck says whether the reader had to repair the file and which diagnostics it gave, so that a person and the model learn that content may be missing; a deck that was read without repair says so too.
- Tests: tests/PowerSharp.Agents.Tests/Uploads/UploadTests.cs (a PPTX whose second half is missing, a whole one).

### S41.06 — AG-UI adapter

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: T41.03.04, T41.03.06, T41.03.07
- Spec: IR-AGT-004, IR-AGT-006, FR-AGT-002, FR-AGT-003, FR-AGT-200..214, FR-AGT-219, FR-AGT-220, FR-AGT-504, FR-AGT-510, SR-AGT-001..003, SR-AGT-030, TR-AGT-003
- Story: As a developer of an application that people use, I want to talk to the deck agent over AG-UI 1.0, so that any AG-UI client, ours included, can show runs, state and approvals.
- Acceptance criteria:
  1. One POST carries one segment of a run and answers with a valid AG-UI 1.0 event stream.
  2. The thread on the server is the history; a client cannot forge messages, state or an approval.
  3. Interactions are AG-UI interrupts, and a resume continues the same run.
  4. Every emitted stream validates against the AG-UI 1.0 fixtures.

#### T41.06.01 — Package setup, endpoint mapping and principal accessor

- Status: done
- Estimate: S
- Depends on: T01.01.02
- Spec: FR-AGT-002, FR-AGT-003, IR-AGT-004, IR-AGT-006
- Files: src/PowerSharp.Agents.AgUi/PowerSharp.Agents.AgUi.csproj, src/PowerSharp.Agents.AgUi/AgUiEndpointRouteBuilderExtensions.cs, src/PowerSharp.Agents.AgUi/PublicAPI.Unshipped.txt, src/PowerSharp.Agents/Hosting/IPrincipalAccessor.cs, tests/PowerSharp.Agents.TestKit/InMemoryHttpServer.cs
- Done when: `PowerSharp.Agents.AgUi` references only `PowerSharp.Agents` and the ASP.NET Core shared framework and holds no run, approval or deck logic; `MapPowerSharpAgUi` adds the endpoint and returns `IEndpointConventionBuilder`, so that the application attaches its own authorization, rate-limiting and CORS policies; the principal comes from a replaceable `IPrincipalAccessor` (defined in `PowerSharp.Agents` over `ClaimsPrincipal`; default: the name-identifier claim of the request's user), and a request without one is answered with 401; contracts are source-generated with no reflection-based endpoint binding; wire types are internal; the package has a public API baseline and builds with the trimming and AOT analyzers and no warning; and the test kit has an in-memory HTTP server that calls mapped endpoints without a socket and without a package beyond the shared framework.
- Tests: tests/PowerSharp.Agents.AgUi.Tests/EndpointMappingTests.cs (mapping under a custom pattern, a custom accessor, 401, an application policy attached to the endpoint).

#### T41.06.02 — Run input parsing and limits

- Status: done
- Estimate: M
- Depends on: T41.06.01
- Spec: FR-AGT-201, FR-AGT-504, FR-AGT-219, FR-AGT-220
- Files: src/PowerSharp.Agents/Json/JsonInputGuard.cs, src/PowerSharp.Agents.AgUi/Wire/RunAgentInput.cs, src/PowerSharp.Agents.AgUi/Wire/RunAgentInputReader.cs, src/PowerSharp.Agents.AgUi/Wire/AgUiJsonContext.cs
- Done when: A JSON guard in `PowerSharp.Agents`, shared by every door, enforces nesting depth (default 64), string length, array length and total size (default 4 MiB without uploads) before anything is allocated; the adapter reads `RunAgentInput` through it with at most 500 messages per request by default; malformed JSON, a missing `threadId`, `runId` or `messages`, a malformed known member, an input over a limit or a `protocolVersion` it does not support is answered with an HTTP error and a problem document (`PSA4110` or `PSA4113`) and no stream; unknown members are ignored; a request whose `Accept` header excludes `text/event-stream` is answered with 406 and no protobuf binding exists (P1); `context` entries are delimited, budgeted and limited in total size (default 8 KiB); and `forwardedProps` is ignored except for its `powersharp` member.
- Tests: tests/PowerSharp.Agents.Tests/Json/JsonInputGuardTests.cs (each limit at and over its bound, allocation stays bounded for a hostile input); tests/PowerSharp.Agents.AgUi.Tests/RunAgentInputReaderTests.cs with one input fixture per rejection of FR-AGT-201, unknown members, the `Accept` header and oversized `context`.

#### T41.06.03 — Event stream writer and event mapping

- Status: done
- Estimate: M
- Depends on: T41.06.02
- Spec: FR-AGT-200, FR-AGT-202, FR-AGT-212, FR-AGT-213, FR-AGT-214, FR-AGT-510, SR-AGT-001, SR-AGT-003
- Files: src/PowerSharp.Agents.AgUi/Sse/SseWriter.cs, src/PowerSharp.Agents.AgUi/EventMapper.cs, src/PowerSharp.Agents.AgUi/Wire/AgUiEvents.cs
- Done when: The endpoint accepts a POST and answers 200 with `text/event-stream`, one event JSON object per `data:` field, LF line endings and no other SSE field except comment lines; host events map to AG-UI events as the first table of spec 41 §5.3 says, and nothing is sent that is not derived from a host event or the state; a stream begins with `RUN_STARTED` or `RUN_ERROR`, closes every text message, tool call and step it opened before `RUN_FINISHED`, and ends with exactly one `RUN_FINISHED` or `RUN_ERROR`; every host tool call is sent as start, args, end and result with the tool's compact JSON as `content`, truncated by the budget rules of FR-AIS-102, and an image result is replaced by a reference (slide ref, deck version, size) and never sent as base64; a failure after the stream has opened is `RUN_ERROR` with a message and the PSA code and without stack trace, file path, key or endpoint address; a comment line is sent at least every 15 s while a run is silent; response buffering and compression are switched off and every event is flushed; and the send queue is bounded, so that the segment of a subscriber that falls behind is cancelled.
- Tests: tests/PowerSharp.Agents.AgUi.Tests/SseWriterTests.cs (the exact bytes); EventMapperTests.cs (a golden stream per host event); StreamOrderingTests.cs; HeartbeatTests.cs with the test clock; SlowClientTests.cs; ErrorScrubbingTests.cs with an exception that carries a path and a key.

#### T41.06.04 — Segments, threads and reconciliation

- Status: done
- Estimate: M
- Depends on: T41.06.03
- Spec: FR-AGT-203, FR-AGT-204, FR-AGT-205, FR-AGT-206
- Files: src/PowerSharp.Agents.AgUi/SegmentRunner.cs, src/PowerSharp.Agents.AgUi/ThreadReconciler.cs, src/PowerSharp.Agents/Threads/ThreadCatalog.Rewind.cs
- Done when: One request carries one segment of a host run, labelled with the client's `runId`, with the host's run ID in the state (`run.id`); the `threadId` names a thread of the principal, an unknown one creates a thread in the workspace that `forwardedProps.powersharp.workspaceId` names or in a new empty workspace, and a workspace ID that is not the principal's is rejected with `PSA4101`; reconciliation follows spec 41 §6.2: the rewind position is the longest prefix with matching message IDs, content is always taken from the stored thread, new `user` messages are appended, `tool` messages are accepted only for client-tool calls that are pending in the thread, every other message is ignored, and a request that brings none of a new user message, a `resume` array or the pending tool results is rejected with `PSA4110`; `MESSAGES_SNAPSHOT` is sent whenever the stored thread differs from what the client sent; and a rewind, which the host offers as a thread operation, removes later messages from the model's context only and never undoes a deck change.
- Tests: tests/PowerSharp.Agents.AgUi.Tests/ThreadReconcilerTests.cs (a full history, a new message only, forged `assistant`, `system` and `developer` messages, a forged `tool` message, a rewind, client-chosen message IDs, nothing to do); SegmentTests.cs (thread creation in a named, a new and a foreign workspace).

#### T41.06.05 — State events

- Status: done
- Estimate: S
- Depends on: T41.06.04
- Spec: FR-AGT-207
- Files: src/PowerSharp.Agents.AgUi/StateEvents.cs
- Done when: `STATE_SNAPSHOT` with the full state follows `RUN_STARTED` and precedes any `STATE_DELTA`; the validated `client` member of the request is added to the snapshots of that stream; and every later state update of the workspace, from the run or from another origin, is sent as `STATE_DELTA` while the stream is open.
- Tests: tests/PowerSharp.Agents.AgUi.Tests/StateEventTests.cs (the order, the `client` member, an update from another origin during the stream, and the deltas applied to the snapshot by the test applier of T41.02.05).

#### T41.06.06 — Interrupts and resume

- Status: done
- Estimate: M
- Depends on: T41.06.05, T41.04.02
- Spec: FR-AGT-208, FR-AGT-209, FR-AGT-210, FR-AGT-142, SR-AGT-002
- Files: src/PowerSharp.Agents.AgUi/InterruptMapper.cs, src/PowerSharp.Agents.AgUi/Wire/ResumeEntry.cs
- Done when: Interactions are sent as AG-UI interrupts: `STATE_SNAPSHOT` and `MESSAGES_SNAPSHOT`, then `RUN_FINISHED` with outcome `interrupt` and one interrupt per open interaction, mapped as the second table of spec 41 §5.3 says, with the payload under `metadata.powersharp`; a request with `resume` continues the waiting run of that thread, each entry naming an open interrupt with `status` "resolved" and a `payload` or "cancelled"; the failures of FR-AGT-131 and a request without `resume` while interrupts are open are reported as `RUN_ERROR` with the PSA code and leave the waiting run and its interactions as they were; after a resume the tool call an interrupt was bound to is not started again, and its `TOOL_CALL_RESULT` goes against the original `toolCallId`; and a user message never resolves an interrupt.
- Tests: tests/PowerSharp.Agents.AgUi.Tests/InterruptTests.cs (a golden interrupt per interaction kind, resolved and cancelled entries, each failure with the run unchanged, a new user message while interrupts are open, the events after a resume).

#### T41.06.07 — Cancellation and error mapping

- Status: done
- Estimate: S
- Depends on: T41.06.06
- Spec: FR-AGT-211, SR-AGT-030
- Files: src/PowerSharp.Agents.AgUi/AgUiErrorMapper.cs
- Done when: A client that closes the response stream of a running segment cancels the run; a cancel request through another door while the stream is open ends it with `RUN_FINISHED` and outcome `cancelled`; and every PSA41xx error is reported as the AG-UI column of spec 41 §5.5 says, as an HTTP status with a problem document before the stream and as `RUN_ERROR` after it.
- Tests: tests/PowerSharp.Agents.AgUi.Tests/CancellationTests.cs (a closed stream, a cancel through the host API); ErrorMappingTests.cs (one case per row of §5.5).

#### T41.06.08 — AG-UI conformance fixtures

- Status: done
- Estimate: M
- Depends on: T41.06.07, T41.04.10
- Spec: TR-AGT-003, TR-AGT-001
- Files: tests/PowerSharp.Agents.AgUi.Tests/Fixtures/ag-ui-1.0/*.schema.json, tests/PowerSharp.Agents.AgUi.Tests/Fixtures/ag-ui-1.0/REVISION.md, tests/PowerSharp.Agents.AgUi.Tests/ConformanceTests.cs
- Done when: Event schemas taken from the published AG-UI 1.0 specification are checked in with the revision they were taken from; every stream the adapter emits for the host scenario suite validates against them and against the ordering rules of FR-AGT-202; and every rejection of FR-AGT-201 has an input fixture.
- Tests: The suite itself, on the Tier 1 CI legs.

### S41.07 — A2A adapter

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S41.04, S41.05
- Spec: IR-AGT-004, IR-AGT-006, FR-AGT-002, FR-AGT-104, FR-AGT-250..266, SR-AGT-020..022, SR-AGT-030, TR-AGT-005, TR-AGT-006
- Story: As the builder of another agent, I want to hand the deck agent a task over A2A 1.0 and get a deck back, so that my agent can delegate presentation work without knowing PowerSharp's tools.
- Acceptance criteria:
  1. The Agent Card and all six task operations work in the HTTP+JSON and the JSON-RPC binding.
  2. A task is a host run; it continues when the client disconnects and can be subscribed to again.
  3. Approvals and questions travel as input-required states with typed data parts, and a text reply cannot approve anything.
  4. An official A2A client SDK completes send, stream, an input-required round trip, cancel and an artifact download.

#### T41.07.01 — Package setup, bindings and version header

- Status: done
- Estimate: M
- Depends on: T41.06.02
- Spec: FR-AGT-002, FR-AGT-250, FR-AGT-257, FR-AGT-258, FR-AGT-264, IR-AGT-004, IR-AGT-006
- Files: src/PowerSharp.Agents.A2A/PowerSharp.Agents.A2A.csproj, src/PowerSharp.Agents.A2A/A2AEndpointRouteBuilderExtensions.cs, src/PowerSharp.Agents.A2A/Bindings/HttpJsonBinding.cs, src/PowerSharp.Agents.A2A/Bindings/JsonRpcBinding.cs, src/PowerSharp.Agents.A2A/Wire/A2AJsonContext.cs, src/PowerSharp.Agents.A2A/PublicAPI.Unshipped.txt
- Done when: `PowerSharp.Agents.A2A` references only `PowerSharp.Agents` and the ASP.NET Core shared framework and holds no run, approval or deck logic; `MapPowerSharpA2A` adds the HTTP+JSON and the JSON-RPC binding under a configurable base path and returns `IEndpointConventionBuilder`; wire JSON uses camelCase member names, enumeration values as their ProtoJSON strings and ISO 8601 UTC timestamps, through source-generated contracts and internal wire types; every request must carry `A2A-Version`, and a missing, empty or unsupported value is answered with `VersionNotSupportedError` that names "1.0"; activated extensions are read from `A2A-Extensions` and, for A2UI clients, from `X-A2A-Extensions`, and unknown URIs are ignored; every request except the one for the Agent Card needs a principal from `IPrincipalAccessor` and is otherwise answered with 401; request bodies pass the JSON guard of T41.06.02; and the package has a public API baseline and builds with the trimming and AOT analyzers and no warning.
- Tests: tests/PowerSharp.Agents.A2A.Tests/BindingTests.cs (one operation through both bindings, each header case, extension headers, 401, the limits).

#### T41.07.02 — Unattended runs and event retention

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-AGT-104, FR-AGT-505
- Files: src/PowerSharp.Agents/Runs/RunEventRetention.cs, src/PowerSharp.Agents/Runs/UnattendedRunWatcher.cs
- Done when: A run started through a door that allows it survives the loss of its subscriber: its events are retained (default the last 2,000 per run) so that `AttachAsync` replays from a sequence number, and a run that has had no subscriber for a configurable time (default 10 minutes) is cancelled; a door that does not allow it (AG-UI) keeps cancelling the run when its subscriber goes away.
- Tests: tests/PowerSharp.Agents.Tests/Runs/UnattendedRunTests.cs with the test clock (replay from a sequence number, a sequence number that is no longer retained, the unattended limit, the AG-UI rule unchanged).

#### T41.07.03 — Tasks, contexts and state mapping

- Status: done
- Estimate: M
- Depends on: T41.07.01, T41.07.02
- Spec: FR-AGT-253, FR-AGT-254, FR-AGT-256, SR-AGT-020, SR-AGT-021
- Files: src/PowerSharp.Agents.A2A/TaskMapper.cs, src/PowerSharp.Agents.A2A/MessageMapper.cs
- Done when: A task is a host run: the task ID is the run ID and `contextId` names the thread; a message without `contextId` creates a new thread, in the workspace that `metadata.powersharp.workspaceId` names when it is one of the principal's or in a new empty workspace; a message with a `taskId` continues that task only while it is in an interrupted state; run states map to task states as spec 41 §5.4 says and `TASK_STATE_AUTH_REQUIRED` is never used; `SendMessage` and `SubscribeToTask` on a task in a terminal state are answered with `UnsupportedOperationError`; thread messages map to A2A messages with `ROLE_USER` and `ROLE_AGENT`, the thread's message IDs, `contextId` and `taskId`; a run started over A2A continues when the client disconnects; and `SendMessage` with `returnImmediately` false waits until the task is terminal or interrupted.
- Tests: tests/PowerSharp.Agents.A2A.Tests/TaskMappingTests.cs (a new context, a named and a foreign workspace, a continuation in each task state, every row of the state table, a disconnect in the middle of a run).

#### T41.07.04 — Operations in both bindings

- Status: done
- Estimate: M
- Depends on: T41.07.03
- Spec: FR-AGT-252, FR-AGT-262, FR-AGT-263, FR-AGT-265
- Files: src/PowerSharp.Agents.A2A/Operations/SendMessageOperation.cs, src/PowerSharp.Agents.A2A/Operations/TaskOperations.cs, src/PowerSharp.Agents.A2A/Operations/UnsupportedOperations.cs
- Done when: `SendMessage`, `SendStreamingMessage`, `GetTask`, `ListTasks`, `CancelTask` and `SubscribeToTask` are implemented in both bindings; the push-notification configuration operations are answered with `PushNotificationNotSupportedError` and `GetExtendedAgentCard` with `UnsupportedOperationError`; `ListTasks` returns only the principal's tasks with a page size of 1 to 100 (default 50) and `nextPageToken` always present; every operation on a task of another principal is answered with `TaskNotFoundError`; `CancelTask` cancels the run and answers `TaskNotCancelableError` for a task in a terminal state; and a request that names a `tenant` is rejected as an invalid request.
- Tests: tests/PowerSharp.Agents.A2A.Tests/OperationTests.cs (each operation in each binding, paging at its bounds, a foreign task, cancel in each state, a `tenant`).

#### T41.07.05 — Streaming

- Status: done
- Estimate: M
- Depends on: T41.07.04
- Spec: FR-AGT-255, FR-AGT-510
- Files: src/PowerSharp.Agents.A2A/Streaming/TaskEventStream.cs, src/PowerSharp.Agents.A2A/Streaming/TextCoalescer.cs
- Done when: `SendStreamingMessage` and `SubscribeToTask` begin with the `Task` object and then send `statusUpdate` and `artifactUpdate` events derived from the host's events; text deltas are coalesced into status updates (default at most 4 per second, timed by `TimeProvider`); the stream closes as the specification requires for terminal and interrupted states; and the send queue is bounded, so that a subscriber that falls behind is disconnected and subscribes again.
- Tests: tests/PowerSharp.Agents.A2A.Tests/StreamingTests.cs with the test clock (the first event, coalescing, the close in each end state, a second subscriber, a slow subscriber).

#### T41.07.06 — Parts, uploads and artifacts

- Status: done
- Estimate: M
- Depends on: T41.07.04
- Spec: FR-AGT-259, FR-AGT-260, SR-AGT-021
- Files: src/PowerSharp.Agents.A2A/PartReader.cs, src/PowerSharp.Agents.A2A/ArtifactMapper.cs, src/PowerSharp.Agents.A2A/IA2AUrlPartResolver.cs
- Done when: Of the input parts, `text` parts form the user message and `raw` parts are uploads under the rules of FR-AGT-164; a `url` part is never fetched by PowerSharp: it goes to a host-supplied resolver, or is rejected with `ContentTypeNotSupportedError` when none is configured; a `data` part is accepted only with a documented media type; the final assistant text is the status message of the completed task; and each artifact record is an A2A `Artifact` with `artifactId`, `name`, `description` and one part with `mediaType` and `filename`, which is a `url` part that points to the authenticated artifact endpoint the application names, or an inline `raw` part when the artifact is smaller than a configurable size (default 1 MiB) and the client accepts its media type.
- Tests: tests/PowerSharp.Agents.A2A.Tests/PartTests.cs (each part kind, a `raw` part with a spoofed type, a `url` part with and without a resolver and a check that no request leaves the process, an unknown `data` media type, an artifact on each side of the inline size).

#### T41.07.07 — Interactions over A2A

- Status: done
- Estimate: M
- Depends on: T41.07.05, T41.07.06
- Spec: FR-AGT-261, FR-AGT-142, SR-AGT-022
- Files: src/PowerSharp.Agents.A2A/InteractionParts.cs, docs/guides/agent-protocols.md
- Done when: An interaction puts the task into `TASK_STATE_INPUT_REQUIRED` with a status message that has a text part (title and message) and one `data` part of media type `application/vnd.powersharp.interaction+json` per open interaction; the answer is a message with the same `taskId` and a `data` part of media type `application/vnd.powersharp.interaction-response+json`; a text-only reply answers an `input` interaction whose schema has exactly one string field and resolves no other interaction; and the guide documents both media types with their schemas.
- Tests: tests/PowerSharp.Agents.A2A.Tests/InteractionRoundTripTests.cs (an approval, an outline review with edits, an input and a choice; a text reply to each kind; a response for another task; a replayed response).

#### T41.07.08 — Agent Card

- Status: done
- Estimate: S
- Depends on: T41.07.04
- Spec: FR-AGT-251, FR-AGT-264, FR-AGT-265
- Files: src/PowerSharp.Agents.A2A/AgentCardBuilder.cs, src/PowerSharp.Agents.A2A/A2AOptions.cs
- Done when: The Agent Card is served at `/.well-known/agent-card.json` without authentication and is generated from the host's configuration: name, description, version, `supportedInterfaces` for both bindings at protocol version "1.0", `capabilities` (`streaming` true, `pushNotifications` false, `extendedAgentCard` false), default input and output modes, the four skills of spec 41 §5.4 and the security schemes and requirements of the hosting application; and the gRPC binding, push notifications, card signing, the extended card and tenants are not advertised.
- Tests: tests/PowerSharp.Agents.A2A.Tests/AgentCardTests.cs (a golden card, the schemes for each authentication mode, stable bytes).

#### T41.07.09 — History length and reference tasks

- Status: done
- Priority: P2
- Estimate: S
- Depends on: T41.07.04
- Spec: FR-AGT-266
- Files: src/PowerSharp.Agents.A2A/HistoryOptions.cs
- Done when: `historyLength` limits the messages returned from the stored thread, and `referenceTaskIds` are used as context only when they name tasks of the same principal.
- Tests: tests/PowerSharp.Agents.A2A.Tests/HistoryTests.cs (zero, a number below and above the thread length, a reference to a foreign task).

#### T41.07.10 — Error mapping and A2A conformance fixtures

- Status: done
- Estimate: M
- Depends on: T41.07.07, T41.07.08
- Spec: SR-AGT-030, TR-AGT-005
- Files: src/PowerSharp.Agents.A2A/A2AErrorMapper.cs, tests/PowerSharp.Agents.A2A.Tests/Fixtures/a2a-1.0/*.json, tests/PowerSharp.Agents.A2A.Tests/Fixtures/a2a-1.0/REVISION.md, tests/PowerSharp.Agents.A2A.Tests/ConformanceTests.cs
- Done when: PSA41xx errors are reported as the A2A column of spec 41 §5.5 says, with the JSON-RPC codes and HTTP statuses that A2A 1.0 §5.4 assigns to its errors; and the Agent Card and the messages of every operation validate against fixtures taken from the A2A 1.0 specification, with their revision recorded, in both bindings, including the error mapping, the version header and paging.
- Tests: The suite itself, with the A2A scenarios of the host scenario runner; the fixture revision is part of the drift check of T41.08.11.

#### T41.07.11 — A2A in the agent server and client interoperability

- Status: done
- Estimate: M
- Depends on: T41.07.10, T41.08.02, T41.09.03
- Spec: TR-AGT-006, FR-AGT-264
- Files: apps/agent-server/Doors/A2ADoor.cs, apps/web/tests/interop/a2a.interop.ts, .github/workflows/web.yml
- Done when: The agent server maps the A2A endpoints and the Agent Card when its configuration enables them, with its own authentication, and the card declares that scheme; and an official A2A client SDK, a development dependency of `apps/web` that passes the npm policy, completes send, stream, an input-required round trip, cancel and an artifact download against the agent server with the scripted chat client in the `web` workflow.
- Tests: tests/PowerSharp.AgentServer.Tests/A2ADoorTests.cs (off by default, on by configuration, 401 without a token); the interoperability job.

#### T41.07.12 — Runs after the token has ended

- Status: todo
- Estimate: S
- Depends on: T41.07.11
- Spec: FR-AGT-104, FR-AGT-256
- Files: apps/agent-server/Auth/ServerIdentity.cs, apps/agent-server/Doors/
- Done when: The rule of D-149 holds in every door: the `/agui` stream of a run and a run that was started over A2A end, or continue unattended, at the end of the bearer token as the decision says, and the client learns why.
- Tests: tests/PowerSharp.AgentServer.Tests/A2ADoorTests.cs and AgUiDoorTests.cs with a token that ends during a run.

### S41.08 — Agent server application

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: T41.05.02, T41.05.03, T41.05.04, T41.05.06, T41.05.07, T41.06.07
- Spec: FR-AGT-005, FR-AGT-350..366, SR-AGT-030, SR-AGT-031, TR-AGT-009, TR-AGT-015, TR-AGT-019
- Story: As someone who deploys the deck agent, I want one server that offers the web app, the REST API and the protocol endpoints with sound defaults, so that I can run it on my own machine or behind my identity provider without writing code.
- Acceptance criteria:
  1. The server starts in loopback single-user mode with no configuration and refuses a non-loopback address without bearer-token validation.
  2. Every resource is scoped to the principal, and every endpoint that changes a deck ends in a host call.
  3. It needs no model to serve workspaces, canvas, edits and exports, and never sends a secret to a browser or a log.
  4. With MCP enabled, a deck opened in the web app is visible to an MCP client of the same principal with one history.

#### T41.08.01 — Application skeleton and composition

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-AGT-350, FR-AGT-005, FR-AGT-360
- Files: apps/agent-server/PowerSharp.AgentServer.csproj, apps/agent-server/Program.cs, apps/agent-server/ServerOptions.cs, apps/agent-server/Composition/HostComposition.cs, tests/PowerSharp.AgentServer.Tests/PowerSharp.AgentServer.Tests.csproj, PowerSharp.slnx
- Done when: `PowerSharp.AgentServer` is an ASP.NET Core application in `PowerSharp.slnx` that is not packed as a NuGet package and that no library references; it builds an `AgentHost` on the file-system stores under a configured data root and hosts the AG-UI endpoint at `/agui`, the REST API at `/api/v1` and static files at `/`; MCP and A2A are off until the configuration enables them; it starts and serves its API when the web app's files are absent, and without a configured model it serves everything that needs none and answers run requests with `PSA4109`; and it uses minimal APIs with source-generated contracts.
- Tests: tests/PowerSharp.AgentServer.Tests/StartupTests.cs (an empty static directory, no model, the doors that are on by default, a second instance on the same data root); the layering test rejects a library reference to the application; the dependency audit of E02 (T02.02.03, T02.02.04) passes with the application's closure in its scope.

#### T41.08.02 — Authentication modes and origin checks

- Status: done
- Estimate: M
- Depends on: T41.08.01, T39.05.05
- Spec: FR-AGT-353, FR-AGT-355
- Files: apps/agent-server/Auth/BearerTokenAuthentication.cs, apps/agent-server/Auth/LoopbackTokenAuthentication.cs, apps/agent-server/Http/OriginAndHostChecks.cs
- Done when: Every request except health checks, the static files and the Agent Card is authenticated in one of two modes: bearer tokens validated with the JWT validator of FR-AIS-124 (signature, issuer, audience, expiry), with the principal taken from a configurable claim (default `sub`); or loopback single-user mode, in which the server creates a random token of at least 256 bits at start-up, prints the address with the token in the URL fragment once, and requires that token as a bearer token; binding to a non-loopback address without the first mode fails at start-up; `Origin` is checked against the configured origins and `Host` against an allow-list on every request; no cookie or other ambient credential is used; CORS is off unless origins are configured; and a token in a query string is refused.
- Tests: tests/PowerSharp.AgentServer.Tests/Auth/AuthenticationTests.cs (a valid, an expired and a tampered token, a wrong issuer and audience, the loopback token, a non-loopback address in loopback mode, a foreign `Origin`, a rebinding `Host`, a token in a query string, no `Set-Cookie` in any response).

#### T41.08.03 — Protected-resource metadata and scopes

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T41.08.02, T39.05.06
- Spec: FR-AGT-354
- Files: apps/agent-server/Auth/ProtectedResourceMetadata.cs, apps/agent-server/Auth/ScopePolicy.cs
- Done when: In bearer-token mode the server publishes protected-resource metadata (RFC 9728), answers a missing or invalid token with 401 and a `WWW-Authenticate` header, and enforces configurable scopes per group (read, write, export) with 403 and `insufficient_scope`, as the MCP server does.
- Tests: tests/PowerSharp.AgentServer.Tests/Auth/ScopeTests.cs (the metadata document, the challenge, each group with and without its scope).

#### T41.08.04 — REST resources: workspaces, templates, threads and state

- Status: done
- Estimate: M
- Depends on: T41.08.02
- Spec: FR-AGT-351, FR-AGT-352, SR-AGT-030, SR-AGT-031
- Files: apps/agent-server/Api/WorkspaceEndpoints.cs, apps/agent-server/Api/TemplateEndpoints.cs, apps/agent-server/Api/ThreadEndpoints.cs, apps/agent-server/Api/RunEndpoints.cs, apps/agent-server/Api/ProblemDocuments.cs, apps/agent-server/Api/ApiJsonContext.cs
- Done when: `/api/v1` offers, with the paths and methods of spec 41 §5.6 and camelCase JSON, the templates read from a configured directory at start-up, the workspace resources (list, create empty, from a template ID or from an upload, metadata, rename, delete), the state snapshot, the deck as PPTX, the thread resources and the cancel request for a run; errors are RFC 9457 problem documents with `type`, `title`, `status`, the PS or PSA `code` and, for rejected operations, the error array of spec 38 §6.3, without stack traces, file paths or secrets; PSA41xx errors get the statuses of the REST column of §5.5; and query strings carry sizes, formats and revisions only.
- Tests: tests/PowerSharp.AgentServer.Tests/Api/WorkspaceApiTests.cs, ThreadApiTests.cs and ProblemDocumentTests.cs (one case per row of §5.5, a failure whose exception carries a path and a key).

#### T41.08.05 — REST resources: canvas, edits, files, exports and interactions

- Status: done
- Estimate: M
- Depends on: T41.08.04
- Spec: FR-AGT-351, FR-AGT-357, SR-AGT-031, TR-AGT-019
- Files: apps/agent-server/Api/CanvasEndpoints.cs, apps/agent-server/Api/EditEndpoints.cs, apps/agent-server/Api/FileEndpoints.cs, apps/agent-server/Api/ArtifactEndpoints.cs, apps/agent-server/Api/InteractionEndpoints.cs
- Done when: `/api/v1` offers the slide image (width, height, `rev`, format), the hit map (scope), `POST /operations` with the operations envelope of spec 38 and a required `ifMatchVersion`, undo, redo and checkpoints, uploads that are streamed and never buffered whole, exports, the artifact list and download, and the full interaction with its approval preview images; every endpoint that changes a deck ends in `ApplyUserEditAsync` or another host call of spec 41 §4.7, and a test lists every endpoint from the route table and fails for one that is neither read-only nor such a call; artifacts are served with `Content-Disposition: attachment`, their stored media type and `Cache-Control: private, no-store`; slide images are served with `Cache-Control: private`, and with `immutable` when the URL names the slide `rev` and the identity of the loaded deck, because `rev` begins again when a deck is loaded again; and uploaded SVG, HTML and XML are never served inline from the application's origin.
- Tests: tests/PowerSharp.AgentServer.Tests/Api/CanvasApiTests.cs, EditApiTests.cs, UploadApiTests.cs and ArtifactApiTests.cs (the headers, an SVG upload requested back, a stale `ifMatchVersion`); EndpointMutationPathTests.cs.

#### T41.08.06 — Workspace event stream endpoint

- Status: done
- Estimate: S
- Depends on: T41.08.04
- Spec: FR-AGT-363, FR-AGT-510
- Files: apps/agent-server/Api/EventStreamEndpoint.cs
- Done when: `GET /api/v1/workspaces/{id}/events` is a server-sent event stream with the sequence number as event ID, replay from `Last-Event-ID` and a reset when that ID is outside the retained window; it is readable with a bearer token in the `Authorization` header; it sends comment lines while idle and flushes every event; and a subscriber that falls behind is disconnected.
- Tests: tests/PowerSharp.AgentServer.Tests/Api/EventStreamApiTests.cs (replay, a reset, the idle comment with the test clock, a slow reader, a foreign workspace).

#### T41.08.07 — Security headers and content security policy

- Status: done
- Estimate: S
- Depends on: T41.08.01
- Spec: FR-AGT-356
- Files: apps/agent-server/Http/SecurityHeaders.cs
- Done when: Responses carry `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Cross-Origin-Opener-Policy: same-origin` and `Cross-Origin-Resource-Policy: same-origin`; and the web app's documents carry the `Content-Security-Policy` of spec 41 §8.2, with the configured authority in `connect-src`, and `Strict-Transport-Security` over TLS.
- Tests: tests/PowerSharp.AgentServer.Tests/Http/SecurityHeaderTests.cs (each header on API, stream, static and error responses; the policy with and without an authority).

#### T41.08.08 — Limits

- Status: done
- Estimate: M
- Depends on: T41.08.05, T41.08.06
- Spec: FR-AGT-358, FR-AGT-504
- Files: apps/agent-server/Http/RequestLimits.cs, apps/agent-server/Http/RunLimiter.cs
- Done when: The server enforces configurable limits: request body size per endpoint, concurrent runs per principal (default 2) and in total, open event streams per principal (default 8), requests per minute per principal, workspaces per principal (default 50) and the upload limits of FR-AGT-164; a request over a limit is answered with 413 or 429 and, where it applies, `Retry-After`; and the REST operations envelope passes the JSON guard of T41.06.02.
- Tests: tests/PowerSharp.AgentServer.Tests/Http/LimitTests.cs (each limit at and over its bound, `Retry-After`, a body that exceeds its limit while it streams).

#### T41.08.09 — Model client factory and the OpenAI-compatible client

- Status: done
- Estimate: M
- Depends on: T41.08.01
- Spec: FR-AGT-359, FR-AGT-360, FR-AGT-004
- Files: apps/agent-server/Models/IServerChatClientFactory.cs, apps/agent-server/Models/OpenAiCompatibleChatClient.cs, apps/agent-server/Models/OpenAiWireJsonContext.cs
- Done when: The server builds its `IChatClient` through a factory that a deployer can replace in code; one built-in client speaks the OpenAI-compatible chat-completions wire format with streaming and tool calls against a configured base address, model name and key; that client has no default address, lives in the application only and is part of no package; and without a configured model the readiness check says so and run requests are answered with `PSA4109`.
- Tests: tests/PowerSharp.AgentServer.Tests/Models/OpenAiCompatibleChatClientTests.cs against an in-memory message handler with recorded streams (text, tool calls split across chunks, usage, an error body, a stream that ends early, a key that must not appear in any exception); a test that no library assembly contains a model endpoint address.

#### T41.08.10 — Configuration, secrets and logs

- Status: done
- Estimate: S
- Depends on: T41.08.09
- Spec: FR-AGT-361, FR-AGT-366
- Files: apps/agent-server/Api/ConfigEndpoint.cs, apps/agent-server/Logging/ServerLog.cs
- Done when: Secrets (the model key, token-validation settings, the loopback token) come from configuration providers and are never logged, returned by an endpoint, sent to the browser or put into a problem document; `GET /api/v1/config` returns only the authentication mode, the authority and client ID, the limits, the enabled doors, the model's display name and the server version; and logs and telemetry identify principals, workspaces and runs by ID only and contain no deck text, prompts, responses, file names, tokens or keys unless `LogContent` is set.
- Tests: tests/PowerSharp.AgentServer.Tests/Api/ConfigEndpointTests.cs; LogContentTests.cs runs server scenarios with canary values for every secret, a deck text and a file name and searches all log and telemetry output.

#### T41.08.11 — Schema export and drift checks

- Status: done
- Estimate: S
- Depends on: T41.08.05, T41.06.08, T41.09.01
- Spec: FR-AGT-362, TR-AGT-015
- Files: apps/agent-server/Cli/ExportSchemasCommand.cs, apps/web/src/lib/schemas/*.schema.json, tests/PowerSharp.AgentServer.Tests/SchemaDriftTests.cs, tests/PowerSharp.AgentServer.Tests/FixtureRevisionTests.cs
- Done when: A command-line switch of the server exports the JSON Schemas of its REST contracts, of `AgentUiState` and of the interaction payloads and responses; a test fails when the copies checked into `apps/web` differ from a fresh export; and a test fails when a protocol fixture directory has no recorded revision or its files do not match the recorded digests.
- Tests: The two tests, on the Tier 1 CI legs.

#### T41.08.12 — Health checks and shutdown

- Status: done
- Estimate: S
- Depends on: T41.08.09
- Spec: FR-AGT-364
- Files: apps/agent-server/Http/HealthEndpoints.cs, apps/agent-server/Lifetime/GracefulShutdown.cs
- Done when: `/healthz` and `/readyz` (stores writable, model configured) answer without authentication and reveal nothing else; and on shutdown the server stops accepting runs, cancels running runs after a deadline (default 20 s), saves every workspace with unsaved changes and releases the data-root lock.
- Tests: tests/PowerSharp.AgentServer.Tests/Lifetime/ShutdownTests.cs (a shutdown during a scripted run, unsaved changes on disk afterwards, the lock released); HealthTests.cs (a read-only data root, no model).

#### T41.08.13 — MCP endpoint on the host's sessions

- Status: done
- Priority: P1
- Estimate: M
- Depends on: T41.08.02, T41.02.07, T41.04.03, T39.02.12, T39.03.02, T39.17.01
- Spec: FR-AGT-365, FR-AGT-023, FR-AGT-350
- Files: apps/agent-server/Doors/McpDoor.cs, src/PowerSharp.Agents/Approvals/ExternalDoorPolicy.cs
- Done when: When the configuration enables it, `/mcp` uses the server's authentication and principals, the host's session provider, a tool set without file-path tools (decks are opened and saved as workspaces only) and the host's impact policy to decide which calls need approval through MCP elicitation; an `undo` call through MCP is refused, and nothing reverted, unless the change it would revert was made through MCP for the same principal and is still the latest change of the deck; and a deck opened in the web app is visible to an MCP client of the same principal with one history.
- Tests: tests/PowerSharp.AgentServer.Tests/McpDoorTests.cs with the MCP test client of T39.17.01 (a workspace deck under a stable handle, a change through MCP in the workspace event stream with channel `mcp`, a slide deletion approved by elicitation, no tool that takes a path, undo of a person's edit, another principal).

#### T41.08.14 — Security tests

- Status: done
- Estimate: M
- Depends on: T41.08.05, T41.08.06, T41.08.08
- Spec: TR-AGT-009
- Files: tests/PowerSharp.AgentServer.Tests/Security/CrossPrincipalTests.cs, tests/PowerSharp.AgentServer.Tests/Security/ForgeryTests.cs, tests/PowerSharp.AgentServer.Tests/Security/PathTraversalTests.cs
- Done when: Security tests cover every resource type and endpoint with another principal's IDs, enumerated from the route table so that a new endpoint without a case fails; the `Origin` and `Host` checks; a token in a query string; history and state sent by a client; approvals forged by text, by replay, by another principal and after expiry; uploads with a spoofed type; and path traversal in every ID position.
- Tests: The tests themselves, on the Tier 1 CI legs.

### S41.09 — Web toolchain and supply-chain policy

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: T02.03.02, T02.02.03
- Spec: FR-PLT-058, FR-PLT-080..085, FR-AGT-005, FR-AGT-400, FR-AGT-401, FR-AGT-508
- Story: As the owner of a library with a strict dependency policy, I want the web app's Node.js toolchain confined, locked and checked, so that nothing from npm reaches a NuGet package or a user without passing the same kind of gates as the .NET and Rust code.
- Acceptance criteria:
  1. `apps/web` builds from a committed lock file with install scripts off, and the solution builds without Node.js.
  2. The `web` workflow fails for a package outside the allow-list, a license outside the list, or a high or critical advisory.
  3. The build is reproducible and writes an SBOM and third-party notices.

#### T41.09.01 — Web project skeleton

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-AGT-400, FR-AGT-005, FR-PLT-080, FR-PLT-081
- Files: apps/web/package.json, apps/web/package-lock.json, apps/web/.nvmrc, apps/web/.npmrc, apps/web/tsconfig.json, apps/web/vite.config.ts, apps/web/svelte.config.js, apps/web/eslint.config.js, apps/web/index.html, apps/web/src/main.ts, apps/web/src/App.svelte, apps/web/src/lib/router.ts, apps/web/README.md
- Done when: `apps/web` is a Svelte 5 and TypeScript single-page application built by Vite to static files, with no server-side rendering, no SvelteKit and no Node.js at run time, TypeScript in strict mode and hash-based routing written in the repository; the Node.js version is pinned to an LTS release, `package-lock.json` is committed, versions are exact and the only registry is registry.npmjs.org; `npm ci --ignore-scripts` followed by the build works; and no .NET project runs npm or Node.js during restore, build, test or pack.
- Tests: apps/web/src/lib/router.test.ts; the type check, lint and build in the workflow of T41.09.03; a CI leg without Node.js builds, tests and packs `PowerSharp.slnx`.

#### T41.09.02 — npm policy checks

- Status: done
- Estimate: M
- Depends on: T41.09.01
- Spec: FR-PLT-082, FR-PLT-083, FR-AGT-401, FR-AGT-508
- Files: apps/web/policy/allowlist.json, apps/web/scripts/check-policy.mjs, apps/web/scripts/check-imports.mjs
- Done when: A policy check computes the resolved production closure from the lock file and fails when it contains a package outside the allow-list of spec 02 §2.4, a license outside its license list, a package that needs an install script, or a known vulnerability of high or critical severity; development-time packages are the tools named in §2.4 and their transitive closure and pass the same license and advisory checks; and an import-graph check from the shipped entry points fails when code that ships imports a development-time package.
- Tests: apps/web/scripts/check-policy.test.mjs with fixture lock files (a package outside the list, a license outside the list, an install script, a development package imported by shipped code).

#### T41.09.03 — The web workflow

- Status: done
- Estimate: S
- Depends on: T41.09.02
- Spec: FR-PLT-085, FR-PLT-081
- Files: .github/workflows/web.yml
- Done when: A `web` workflow runs for changes under `/apps` or in the agent packages and nightly: it installs with `npm ci --ignore-scripts` on the pinned Node.js version, runs the policy checks, the type check, lint, the unit tests and the build, and has jobs that start the agent server with the scripted chat client for the end-to-end and interoperability tests; its aggregate job always reports, with the heavy jobs skipped when no path matches, and is a required check next to `ci-success`.
- Tests: A pull request that touches `apps/web` runs the workflow, and one with a package outside the allow-list fails it (links recorded).

#### T41.09.04 — Reproducible build, SBOM and notices

- Status: review (first run of the job reproducible of the web workflow on GitHub)
- Priority: P1
- Estimate: S
- Depends on: T41.09.03
- Spec: FR-PLT-084, FR-AGT-508
- Files: apps/web/scripts/write-sbom.mjs, apps/web/scripts/write-notices.mjs, apps/web/scripts/compare-builds.mjs
- Done when: The same sources, lock file and Node.js version give byte-identical build output, which the workflow proves by building twice in separate jobs and comparing digests; and the build writes a CycloneDX SBOM of the production closure and a third-party notices file into its output.
- Tests: The comparison job in the `web` workflow; apps/web/scripts/write-sbom.test.mjs validates the SBOM against the CycloneDX schema for a fixture lock file.

#### T41.09.05 — Automated npm dependency updates

- Status: todo
- Priority: P2
- Estimate: XS
- Depends on: T41.09.03, T02.03.07
- Spec: FR-PLT-058
- Files: .github/dependabot.yml
- Done when: A weekly update job exists for `npm` in `/apps/web`, with exact versions kept; its pull requests are labelled `dependencies` and must pass the `web` workflow, the policy checks included, before merge.
- Tests: The first npm update pull request runs and passes `web` (link recorded).

### S41.10 — Web app: workspaces, chat, canvas and approvals

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: T41.08.06, T41.08.10, T41.08.11, T41.09.03
- Spec: FR-AGT-402..415, FR-AGT-420, FR-AGT-422, FR-AGT-511, RR-AGT-007, TR-AGT-004, TR-AGT-011, TR-AGT-012, TR-AGT-013
- Story: As a person who needs a deck, I want to ask an agent for it in a browser, watch it being built, point at what I want changed and approve what matters, so that I get a real PowerPoint file without learning a tool.
- Acceptance criteria:
  1. The journey of exit criterion 1 works in Chromium, Firefox and WebKit against the scripted model.
  2. The app shows only what the server's state says, and deck content only as raster images and plain text, under the content security policy with no exception.
  3. Everything is operable by keyboard, and the automated accessibility checks report no serious or critical finding.
  4. The official AG-UI client completes the scripted scenarios against the agent server.

#### T41.10.01 — Design tokens, shell and themes

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-AGT-422, FR-AGT-420
- Files: apps/web/src/styles/tokens.css, apps/web/src/styles/base.css, apps/web/src/lib/shell/Shell.svelte, apps/web/src/lib/shell/Dialog.svelte, apps/web/src/lib/shell/LiveRegion.svelte
- Done when: The shell (workspace list, chat, canvas, slide strip) takes every colour, space and type size from design tokens defined as CSS custom properties, follows the system's light or dark preference, stacks its panels from 360 CSS pixels wide and uses a large desktop window; it reflows at 320 CSS pixels and 200% zoom and honours reduced motion; layout uses logical properties; and the shared dialog keeps focus inside and returns it afterwards.
- Tests: apps/web/tests/e2e/flows/layout.spec.ts in the browser (the npm allow-list has no DOM for unit tests, so the components of this story are tested in the browser and their logic by unit tests): the dialog keeps and returns the focus; viewport checks at 320, 360, 768 and 1920 CSS pixels in both themes in the suite of T41.10.12.

#### T41.10.02 — API client, sign-in and tokens

- Status: done
- Estimate: M
- Depends on: T41.10.01
- Spec: FR-AGT-413, FR-AGT-414, FR-AGT-415
- Files: apps/web/src/lib/api/client.ts, apps/web/src/lib/api/problem.ts, apps/web/src/lib/auth/oidc.ts, apps/web/src/lib/auth/loopback.ts, apps/web/src/lib/auth/tokenStore.ts, apps/web/src/lib/api/blobImage.ts
- Done when: The app reads `GET /api/v1/config` and signs in as it says: in bearer-token mode with the OpenID Connect authorization-code flow with PKCE, `state` and `nonce` against the configured authority, written in the repository on Web Crypto, with tokens kept in memory only and never in `localStorage`, `sessionStorage` or cookies; in loopback mode by reading the token from the URL fragment once, removing it from the address bar and history, and keeping it at most in `sessionStorage` for that tab; every request carries the token in the `Authorization` header and no URL contains one; slide images, thumbnails, previews and artifacts are fetched with the header and shown through `blob:` URLs that are revoked when replaced; and a failed request is always shown with its code.
- Tests: apps/web/src/lib/auth/oidc.test.ts (PKCE vectors, a `state` and a `nonce` that do not match, an error response), loopback.test.ts (the fragment is gone from the address and the history), tokenStore.test.ts (nothing in persistent storage), client.test.ts (no token in any URL, problem documents, revoked `blob:` URLs); apps/web/tests/e2e/flows/signIn.spec.ts and oidc.spec.ts against a provider on loopback.

#### T41.10.03 — State store and workspace event stream

- Status: done
- Estimate: M
- Depends on: T41.10.02
- Spec: FR-AGT-410, FR-AGT-415, TR-AGT-011
- Files: apps/web/src/lib/state/store.svelte.ts, apps/web/src/lib/state/patch.ts, apps/web/src/lib/state/eventStream.ts
- Done when: One state store is fed only by state snapshots and patches from the server (the AG-UI stream and the workspace event stream), ignores an update whose `seq` it already has, reloads the state on a gap and derives no fact about the deck on its own; the workspace event stream is read with a streaming `fetch`, reconnects with replay from the last event ID and handles a reset; and a lost connection is shown.
- Tests: apps/web/src/lib/state/patch.test.ts applies the golden patches of T41.02.05 and compares with the golden states; store.test.ts (a duplicate, a gap, a reset, two sources that deliver the same update); eventStream.test.ts with fake timers (reconnect, replay, backoff).

#### T41.10.04 — Agent transport on the AG-UI client

- Status: done
- Estimate: M
- Depends on: T41.10.03
- Spec: FR-AGT-402, FR-AGT-411, TR-AGT-004, TR-AGT-011
- Files: apps/web/src/lib/transport/AgentTransport.ts, apps/web/src/lib/transport/AgUiClientTransport.ts, apps/web/src/lib/transport/FetchSseTransport.ts, apps/web/tests/interop/agui.interop.ts, apps/web/tests/support/scriptedModel.ts, apps/web/tests/support/agentServer.ts
- Done when: The app talks to the deck agent only through the internal `AgentTransport` interface; the default implementation wraps the official AG-UI client (`@ag-ui/client`), and an implementation written in the repository (a streaming `fetch` with an SSE parser) passes the same contract tests and takes its place, with no change to the rest of the app, when that package fails the npm policy; the current slide, the selection and the view are sent as the `client` member with every run request; for the `web` workflow a scripted model server on loopback speaks the chat-completions format, and the published agent server runs unchanged with it; and the official AG-UI JavaScript client completes the scripted scenarios against it: text, tool calls, state, interrupt and resume, cancel and failure.
- Tests: apps/web/src/lib/transport/transport.contract.test.ts runs both implementations against recorded streams (split chunks, comment lines, an error in the middle); the interoperability job in the `web` workflow.

#### T41.10.05 — Workspace list

- Status: done
- Estimate: S
- Depends on: T41.10.02
- Spec: FR-AGT-403
- Files: apps/web/src/routes/Workspaces.svelte, apps/web/src/lib/workspaces/CreateWorkspace.svelte, apps/web/src/lib/workspaces/RenameWorkspace.svelte, apps/web/src/lib/workspaces/DeleteWorkspace.svelte
- Done when: The app lists the principal's workspaces and lets a person create one (empty, from a template, from an uploaded deck), rename it, download its deck and delete it after an explicit confirmation that names the workspace.
- Tests: apps/web/tests/e2e/flows/workspaces.spec.ts (each way to create, rename, the confirmation, a failed upload shown with its code).

#### T41.10.06 — Chat

- Status: done
- Estimate: M
- Depends on: T41.10.04
- Spec: FR-AGT-404, FR-AGT-411, FR-AGT-420
- Files: apps/web/src/lib/chat/Chat.svelte, apps/web/src/lib/chat/Message.svelte, apps/web/src/lib/chat/ToolStep.svelte, apps/web/src/lib/chat/Composer.svelte, apps/web/src/lib/chat/RunStatus.svelte, apps/web/src/lib/chat/toolSummaries.ts
- Done when: The chat shows streamed assistant text, tool activity as collapsed steps with a summary in words, failures with their code and hint, the run's state and usage, and a stop control that cancels the run; the composer shows the current slide and the selection as removable chips, so that a person sees what the agent is told they are pointing at; and streamed text and run status are announced through polite live regions without flooding.
- Tests: chatSession.test.ts and toolSummaries.test.ts in apps/web/src/lib/chat, and apps/web/tests/e2e/flows/chat.spec.ts (text, steps, a failure, stop, chips removed before sending, the number of live-region updates for a long answer).

#### T41.10.07 — Markdown renderer

- Status: done
- Estimate: M
- Depends on: T41.10.01
- Spec: FR-AGT-412, FR-AGT-511, TR-AGT-011
- Files: apps/web/src/lib/markdown/parse.ts, apps/web/src/lib/markdown/render.ts, apps/web/src/lib/markdown/Markdown.svelte, apps/web/eslint.config.js
- Done when: Assistant text is rendered by a Markdown-subset renderer written in the repository that builds DOM nodes; `{@html}` and `innerHTML` are used nowhere in the app, which a lint rule enforces; links are limited to `https:` and `mailto:` and open in a new tab with `rel="noopener noreferrer"`; and element refs in the text become controls that select the element.
- Tests: apps/web/src/lib/markdown/render.test.ts with a script-injection corpus (raw HTML, `javascript:` and `data:` links, event-handler attributes, broken nesting, very long input) and the supported CommonMark subset; a lint fixture that uses `{@html}`.

#### T41.10.08 — Canvas, hit testing and selection

- Status: done
- Estimate: L
- Depends on: T41.10.03
- Spec: FR-AGT-405, FR-AGT-511, RR-AGT-007, TR-AGT-011
- Files: apps/web/src/lib/canvas/Canvas.svelte, apps/web/src/lib/canvas/hitTest.ts, apps/web/src/lib/canvas/imageSizing.ts, apps/web/src/lib/canvas/SelectionOverlay.svelte, apps/web/src/lib/canvas/ElementList.svelte
- Done when: The canvas shows the current slide as a raster image fetched at the size it is displayed times the device pixel ratio, rounded up to a multiple of 64 pixels on the long edge, with zoom and fit; a person selects elements by pointer through the hit map, where the topmost entry that contains the point wins and repeated clicks at one point cycle through the entries under it from the top down, and by keyboard through a list of the slide's elements; the selection is drawn over the image as an outline that keeps a contrast of at least 3:1 against light and dark slide content and does not rely on colour alone; and slide content appears only as raster images and plain text, never as a deck's SVG, HTML or embedded objects.
- Tests: apps/web/src/lib/canvas/hitTest.test.ts (overlaps, cycling, group members, scale and rounding), imageSizing.test.ts, apps/web/tests/e2e/flows/canvas.spec.ts (keyboard selection, zoom, a new image only for a new `rev` or size).

#### T41.10.09 — Slide strip

- Status: done
- Estimate: S
- Depends on: T41.10.08
- Spec: FR-AGT-406
- Files: apps/web/src/lib/strip/SlideStrip.svelte
- Done when: The strip shows a thumbnail, index, title and hidden mark per slide, marks the current slide, follows `focus` while a run is active unless the person has navigated away, and fetches an image again only when the slide's `rev` changes; the address of a picture contains the `rev` and its answer never changes, so the HTTP cache of the browser keeps it.
- Tests: apps/web/tests/e2e/flows/canvas.spec.ts and chat.spec.ts (following and not following `focus`, the number of fetches across state updates, keyboard navigation).

#### T41.10.10 — Interaction components

- Status: done
- Estimate: L
- Depends on: T41.10.06, T41.10.08
- Spec: FR-AGT-407, TR-AGT-011
- Files: apps/web/src/lib/interactions/Approval.svelte, apps/web/src/lib/interactions/OutlineReview.svelte, apps/web/src/lib/interactions/InputForm.svelte, apps/web/src/lib/interactions/Choice.svelte, apps/web/src/lib/interactions/schemaForm.ts, apps/web/src/lib/interactions/ExpiryTimer.svelte
- Done when: Each interaction kind has its own Svelte component: an approval with the host's summary, the agent's explanation marked as such and the before and after images; an outline review in which titles and bullets can be edited and slides removed or reordered, by keyboard too; input as a form generated from the flat schema; and a choice; a person can approve, decline with a comment or cancel; the time left before expiry is visible; and each response has the shape of SR-AGT-011 and is checked against the response schema before it is sent as a resume.
- Tests: apps/web/tests/e2e/flows/interactions.spec.ts (each kind, the response each control produces, expiry); schemaForm.test.ts (each field type, required members, enumerations, a schema that is not flat).

#### T41.10.11 — Undo, redo, attachments, exports and downloads

- Status: done
- Estimate: M
- Depends on: T41.10.06
- Spec: FR-AGT-408, FR-AGT-409
- Files: apps/web/src/lib/toolbar/HistoryControls.svelte, apps/web/src/lib/files/Attach.svelte, apps/web/src/lib/exports/ExportMenu.svelte, apps/web/src/lib/exports/ArtifactList.svelte
- Done when: Undo and redo are offered while the state allows them and go through the host as user edits with the version guard; and a person can attach files by button and by drag and drop, start an export in every format the server reports, and download artifacts and the deck.
- Tests: apps/web/tests/e2e/flows/files.spec.ts (undo and redo enabled and disabled by the state, a refused edit shown; attaching by button and drop, a rejected file with its code; exports).

#### T41.10.12 — End-to-end tests in three browser engines

- Status: done
- Estimate: L
- Depends on: T41.10.05, T41.10.07, T41.10.09, T41.10.10, T41.10.11
- Spec: TR-AGT-012, FR-AGT-415, FR-AGT-511
- Files: apps/web/playwright.config.ts, apps/web/tests/e2e/journey.spec.ts, apps/web/tests/e2e/flows/*.spec.ts, apps/web/tests/e2e/fixtures/cspGuard.ts, .github/workflows/web.yml
- Done when: End-to-end tests drive the web app against the agent server with a scripted model on loopback in Chromium, Firefox and WebKit through the flows of FR-AGT-403 to FR-AGT-415, including the whole journey of exit criterion 1, a lost and restored connection and a failed run shown with its code; and a Content-Security-Policy violation in any test fails it.
- Tests: The suite itself, in the `web` workflow.

#### T41.10.13 — Accessibility checks and keyboard scripts

- Status: done
- Estimate: M
- Depends on: T41.10.12
- Spec: FR-AGT-420, TR-AGT-013
- Files: apps/web/tests/e2e/a11y/axe.spec.ts, apps/web/tests/e2e/a11y/keyboard.spec.ts
- Done when: The end-to-end suite runs automated accessibility checks on every view and dialog state in both themes with no serious or critical finding, and a keyboard-only script completes every flow, including selection on the canvas and reordering in the outline review; contrast, target size and focus order meet WCAG 2.2 level AA in those checks.
- Tests: The two suites, in the `web` workflow.

### S41.11 — A2UI surfaces

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S41.04
- Spec: FR-AGT-215, FR-AGT-300..304, FR-AGT-310, FR-AGT-311, FR-AGT-435, TR-AGT-007
- Story: As the builder of a front end that PowerSharp did not write, I want approvals, questions and reports described as A2UI surfaces, so that my renderer can show them without knowing PowerSharp's interaction kinds.
- Acceptance criteria:
  1. Surfaces are generated by deterministic host code, use only the basic catalog and validate against the A2UI 1.0 schemas.
  2. Deck and model text enter a surface only as data, never as structure.
  3. An A2UI action is converted into an interaction response and validated like a native one.
  4. Surfaces travel over A2A as the A2UI extension says and over AG-UI as `powersharp:a2ui` activities.

#### T41.11.01 — Surface model and interaction surfaces

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-AGT-300, FR-AGT-301, FR-AGT-302, FR-AGT-304
- Files: src/PowerSharp.Agents/Surfaces/A2uiMessage.cs, src/PowerSharp.Agents/Surfaces/SurfaceBuilder.cs, src/PowerSharp.Agents/Surfaces/InteractionSurfaces.cs
- Done when: `PowerSharp.Agents` generates A2UI 1.0 messages for each interaction kind in deterministic code, so that the same input gives the same bytes and no model writes or alters a surface; surfaces use only the basic catalog, carry `"version": "1.0"` in every message, have exactly one `root` component and bind values through the data model; text from a deck, an upload or a model enters only as string values of the data model, never as component structure, component IDs, action names or function calls; no renderer function, no Video or AudioPlayer component and no URL of another host is used; and every input and action has an accessibility label and every surface a plain-text equivalent that is sent with it.
- Tests: tests/PowerSharp.Agents.Tests/Surfaces/InteractionSurfaceTests.cs (a golden file per kind, stable bytes, and deck text that looks like components, bindings and URLs staying in the data model).

#### T41.11.02 — Report surfaces

- Status: done
- Estimate: S
- Depends on: T41.11.01
- Spec: FR-AGT-300, FR-AGT-303, FR-AGT-304
- Files: src/PowerSharp.Agents/Surfaces/ReportSurfaces.cs
- Done when: Report surfaces exist for lint findings, the outline preview and export ready, each with a plain-text equivalent and with no action that changes anything.
- Tests: tests/PowerSharp.Agents.Tests/Surfaces/ReportSurfaceTests.cs (a golden file per report, no action other than dismissal).

#### T41.11.03 — Action converter

- Status: done
- Estimate: S
- Depends on: T41.11.01
- Spec: FR-AGT-303, FR-AGT-142
- Files: src/PowerSharp.Agents/Surfaces/SurfaceActionConverter.cs
- Done when: Interaction surfaces name their actions `powersharp.resolve` and `powersharp.cancel` and carry the interaction ID and the response object in the action context; and the host converts an A2UI `action` message into an interaction response and validates it exactly like a native response.
- Tests: tests/PowerSharp.Agents.Tests/Surfaces/SurfaceActionConverterTests.cs with forged, replayed and malformed actions (another interaction, another principal, an expired interaction, an unknown action name, extra context members, a response that fails its schema).

#### T41.11.04 — A2UI schema fixtures and golden files

- Status: done
- Estimate: S
- Depends on: T41.11.02, T41.11.03
- Spec: TR-AGT-007
- Files: tests/PowerSharp.Agents.Tests/Surfaces/Fixtures/a2ui-1.0/*.json, tests/PowerSharp.Agents.Tests/Surfaces/Fixtures/a2ui-1.0/REVISION.md, tests/PowerSharp.Agents.Tests/Surfaces/SurfaceConformanceTests.cs
- Done when: The published A2UI 1.0 schemas and the basic catalog are checked in with the revision they were taken from; every generated surface validates against them; a golden file exists per interaction and report kind; and the fixture directory is part of the drift check of T41.08.11.
- Tests: The suite itself.

#### T41.11.05 — A2UI over A2A

- Status: done
- Estimate: S
- Depends on: T41.11.03, T41.07.07, T41.07.08
- Spec: FR-AGT-310, FR-AGT-311
- Files: src/PowerSharp.Agents.A2A/A2uiParts.cs, src/PowerSharp.Agents.A2A/AgentCardBuilder.cs
- Done when: When the A2UI extension is active and a message carries `metadata["a2uiRendererCapabilities"]` for version "1.0" with the basic catalog among `supportedCatalogIds`, the adapter adds a `data` part whose `data` is the array of A2UI messages, marked as `application/a2ui+json` in `mediaType` and in `metadata["mimeType"]`, next to the text part and the PowerSharp interaction part; it sends no such part otherwise and accepts either marking on input; an `action` message that arrives in such a part is converted into an interaction response; and the Agent Card declares the extension `https://a2ui.org/a2a-extension/a2ui/v1.0` in `capabilities.extensions` with `required` false and the parameters `supportedCatalogIds` (the basic catalog) and `acceptsInlineCatalogs` false.
- Tests: tests/PowerSharp.Agents.A2A.Tests/A2uiPartTests.cs (with and without the extension, with and without the capabilities, both markings on input, an action round trip, the card).

#### T41.11.06 — A2UI over AG-UI

- Status: done
- Priority: P2
- Estimate: S
- Depends on: T41.11.03, T41.06.06
- Spec: FR-AGT-215
- Files: src/PowerSharp.Agents.AgUi/A2uiActivities.cs
- Done when: When a request asks for A2UI (`forwardedProps.powersharp.a2ui` lists a catalog the host supports), the adapter also sends each interaction surface and report surface as `ACTIVITY_SNAPSHOT` with a new `messageId`, `activityType` "powersharp:a2ui", `replace` true and the content of spec 41 §6.6; the interrupt is sent as always, so that a client that ignores the activity still works; and the answer still arrives as a resume entry in the response shape of the interaction.
- Tests: tests/PowerSharp.Agents.AgUi.Tests/A2uiActivityTests.cs (with and without the request, a catalog the host does not support, the resume built from an action).

#### T41.11.07 — A2UI fallback renderer in the web app

- Status: todo
- Priority: P2
- Estimate: M
- Depends on: T41.11.06, T41.10.10
- Spec: FR-AGT-435
- Files: apps/web/src/lib/interactions/A2uiFallback.svelte, apps/web/src/lib/interactions/a2uiActions.ts, apps/web/policy/allowlist.json
- Done when: An interaction or report whose kind the app has no component for is rendered from its A2UI surface with the official A2UI web-component renderer, loaded only when needed and only when its closure passes the npm policy (otherwise the plain-text equivalent is shown); its actions are converted into interaction responses; known kinds never use it; and the lazily loaded renderer works under the content security policy.
- Tests: apps/web/src/lib/interactions/A2uiFallback.test.ts (an unknown kind, a known kind, an action); a build check that the renderer is not part of the initial chunks.

### S41.12 — MCP Apps deck viewer document

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S41.10, T41.09.04
- Spec: FR-AGT-330..336, TR-AGT-014, TR-AGT-015
- Story: As a person who uses PowerSharp's tools inside an MCP host, I want to see the deck next to the tool results and point at slides and elements there, so that I can follow and steer the agent without another application.
- Acceptance criteria:
  1. The viewer is one self-contained HTML file of at most 300 KiB, built reproducibly from `apps/web`.
  2. It only looks: it calls no tool that changes, saves or exports a deck, and it sends the selection only after a person selects something.
  3. The file committed in `PowerSharp.Mcp` equals a fresh build, which the `web` workflow checks.
  4. It passes the scripted MCP Apps host harness.

#### T41.12.01 — Viewer entry and single-file build

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-AGT-330, FR-AGT-335
- Files: apps/web/src/viewer/main.ts, apps/web/src/viewer/Viewer.svelte, apps/web/vite.viewer.config.ts, apps/web/scripts/build-viewer.mjs
- Done when: The viewer is built from the dedicated entry `apps/web/src/viewer/`, which shares the strip, the canvas and the design tokens with the web app, into one self-contained `deck-viewer.html` with scripts, styles and icons inlined and no request to any other host; the build is reproducible and writes the hashes of the inline script and style into the document's `Content-Security-Policy` meta element, which is at least as strict as the MCP Apps default and needs no `unsafe-inline`; and the build fails when the file is larger than 300 KiB before compression.
- Tests: apps/web/scripts/build-viewer.test.mjs (one file, no external address, hashes that match the inline content, the size limit); the double-build comparison of T41.09.04 covers the viewer.

#### T41.12.02 — View-side protocol

- Status: done
- Estimate: M
- Depends on: T41.12.01
- Spec: FR-AGT-331
- Files: apps/web/src/viewer/protocol/bridge.ts, apps/web/src/viewer/protocol/messages.ts
- Done when: The viewer implements the view side of MCP Apps 2026-01-26: `ui/initialize` (protocol version, display modes inline and fullscreen), `ui/notifications/initialized`, the tool-input, tool-result, tool-cancelled and host-context-changed notifications, an answer to `ui/resource-teardown` after it has revoked its `blob:` URLs, and `ui/notifications/size-changed` when its size changes; and it sends nothing else before the tool input and result have arrived.
- Tests: apps/web/src/viewer/protocol/bridge.test.ts with a scripted host (the message order, teardown, a size change, an unknown notification, a message from another origin).

#### T41.12.03 — Viewer data and display

- Status: done
- Estimate: M
- Depends on: T41.12.02
- Spec: FR-AGT-332, FR-AGT-335
- Files: apps/web/src/viewer/data.ts, apps/web/src/viewer/ViewerStrip.svelte, apps/web/src/viewer/ViewerCanvas.svelte, apps/web/src/viewer/Findings.svelte
- Done when: The viewer shows the slide strip, the current slide image, the lint findings and what the last tool call changed, taking its data only from the tool result and from `resources/read` and read-only `tools/call` requests (`render_slide` with marks off, `lint_presentation`) that the host proxies; thumbnails are fetched lazily, at most four requests at a time, and the strip is virtualized for long decks; and everything it receives is treated as untrusted: text only through text nodes, images only as `data:` or `blob:` URLs made from `resources/read` results, no `eval` and no event-handler strings.
- Tests: apps/web/src/viewer/data.test.ts (the request limit, a 500-slide deck, a failed request shown); ViewerCanvas.test.ts with hostile titles and finding messages.

#### T41.12.04 — Selection and model context

- Status: done
- Estimate: S
- Depends on: T41.12.03
- Spec: FR-AGT-333
- Files: apps/web/src/viewer/selection.ts, apps/web/src/viewer/protocol/toolAllowList.ts
- Done when: A click selects through the mark map; the viewer sends the selection (deck handle, slide ref, element refs) with `ui/update-model-context` only after a person selects something, each call replacing the previous one and an empty context when the selection is cleared; it calls only the tools on its read-only allow-list, so no tool that changes, saves or exports a deck; and it sends no `ui/message` without a click by a person.
- Tests: apps/web/src/viewer/selection.test.ts (no context before a selection, replacement, clearing); toolAllowList.test.ts (a mutating tool name is refused by the bridge).

#### T41.12.05 — Host theme, display modes and accessibility

- Status: done
- Estimate: S
- Depends on: T41.12.03
- Spec: FR-AGT-334
- Files: apps/web/src/viewer/hostContext.ts
- Done when: The viewer follows the host's theme, style variables, locale, display mode and container dimensions, with built-in values for any that are missing; it asks for fullscreen with `ui/request-display-mode`; and it meets the accessibility rules of FR-AGT-420.
- Tests: apps/web/src/viewer/hostContext.test.ts (each value present and missing, a change while open); the accessibility checks of the harness in T41.12.07.

#### T41.12.06 — Committed viewer file and staleness check

- Status: review (one recorded run of the web workflow in which a changed viewer source without a new committed file fails)
- Estimate: S
- Depends on: T41.12.04, T41.12.05
- Spec: FR-AGT-336, TR-AGT-015
- Files: src/PowerSharp.Mcp/Apps/deck-viewer.html, src/PowerSharp.Mcp/THIRD-PARTY-NOTICES.txt, apps/web/scripts/check-viewer.mjs, .github/workflows/web.yml
- Done when: The generated file is committed in the `PowerSharp.Mcp` project with a header comment that names its build version, the digest of its sources and lock file, and the tool versions, and no commit ID; the `web` workflow builds the viewer from the lock file and fails when the committed file differs from the fresh build; the compiled Svelte code in it is listed in that package's third-party notices; and no .NET project runs npm to produce it.
- Tests: The staleness job in the `web` workflow, with one recorded run in which a changed viewer source without a new committed file fails it.

#### T41.12.07 — MCP Apps host harness tests

- Status: done
- Estimate: M
- Depends on: T41.12.06
- Spec: TR-AGT-014
- Files: apps/web/tests/viewer/harness/host.ts, apps/web/tests/viewer/viewer.spec.ts
- Done when: The committed viewer file is tested in a scripted MCP Apps host harness (a sandboxed frame with the default policy and a scripted message host) in the `web` workflow: the lifecycle, no network request under its policy, theme and size changes, the selection context, teardown, the size limit, and automated accessibility checks with no serious or critical finding.
- Tests: The suite itself.

### S41.13 — Web app: quick edits, lint panel, versions and outline editing

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S41.10
- Spec: FR-AGT-030, FR-AGT-169..171, FR-AGT-421, FR-AGT-430..434, FR-AGT-438, FR-AGT-903, TR-AGT-012
- Story: As a person refining a deck, I want to make small changes myself, fix lint findings, go back to an earlier version and shape the outline before it is built, so that I do not need the agent for everything.
- Acceptance criteria:
  1. Every quick edit is one operations batch sent as a user edit with the version guard, and the canvas shows the server's render afterwards.
  2. Findings can be fixed with their suggested operations or handed to the agent.
  3. Changes are listed with their origin, and a snapshot can be restored as one undoable change.
  4. Several tabs of one principal stay in step, and a conflicting edit is refused and shown.

#### T41.13.01 — Workspace snapshots and restore

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-AGT-030, FR-AGT-505
- Files: src/PowerSharp.Agents/Workspaces/WorkspaceSnapshots.cs, src/PowerSharp.Agents/Stores/FileSystem/FileSystemWorkspaceStore.Snapshots.cs, src/PowerSharp.Agents/Stores/InMemoryWorkspaceStore.Snapshots.cs, src/PowerSharp.Agents/Workspaces/WorkspaceSnapshot.cs, src/PowerSharp.Agents/Workspaces/SnapshotRestorePlan.cs, src/PowerSharp.Agents/AgentHost.Versions.cs
- Done when: The host keeps a bounded list of workspace snapshots, the saved deck at the start of each run and at each named checkpoint (default 20 per workspace, oldest removed first), in the stores (`snapshots/<n>.pptx` and `<n>.json` on disk); and it restores one as a single change with origin kind `user` and a required version guard that can itself be undone while the workspace stays loaded.
- Tests: tests/PowerSharp.Agents.Tests/Workspaces/SnapshotTests.cs (a snapshot per run and checkpoint, the bound, restore and undo of the restore, restore after a reload, a foreign principal); the crash-injection suite of T41.01.08 extended to snapshot writes.

#### T41.13.02 — Slide views, lint findings and the change list

- Status: done
- Estimate: M
- Depends on: T41.13.01
- Spec: FR-AGT-169, FR-AGT-170, FR-AGT-171, SR-AGT-031
- Files: src/PowerSharp.Agents/Canvas/SlideViewService.cs, src/PowerSharp.Agents/Changes/ChangeList.cs, src/PowerSharp.Agents/Changes/ChangeSummaryWriter.cs, apps/agent-server/Api/SlideViewEndpoints.cs, apps/agent-server/Api/ChangeEndpoints.cs, apps/agent-server/Api/SnapshotEndpoints.cs, src/PowerSharp.Agents/Canvas/SlideComparison.cs, src/PowerSharp.Agents/Canvas/LintPage.cs, src/PowerSharp.Agents/Changes/ChangeEntry.cs, src/PowerSharp/Agent/History/PresentationHistory.Earlier.cs, apps/agent-server/Api/VersionContracts.cs
- Done when: For the owning principal and under the reader lock, the host serves a `DeckView` of one slide at a requested detail level, the lint findings of the deck or of one slide with their `suggestedOps`, filtered by severity and paged, the list of the workspace's changes from the operation log (sequence number, versions, origin, time and a summary written by host code), newest first and paged, and a before and after image of a slide between the current deck and an earlier version in the undo history or a snapshot, made with `RenderDiff`; the server offers them and the snapshot list and restore with the paths of spec 41 §5.6; and the schema export, the cross-principal tests and the endpoint test of T41.08.05 cover the new endpoints.
- Tests: tests/PowerSharp.Agents.Tests/Canvas/SlideViewServiceTests.cs, tests/PowerSharp.Agents.Tests/Changes/ChangeListTests.cs (paging, summaries as golden text, a version that has left the undo history); tests/PowerSharp.AgentServer.Tests/Api/VersionApiTests.cs.

#### T41.13.03 — Quick edits

- Status: done
- Estimate: L
- Depends on: T41.13.02
- Spec: FR-AGT-430, FR-AGT-903
- Files: apps/web/src/lib/edits/operations.ts, apps/web/src/lib/edits/TextEdit.svelte, apps/web/src/lib/edits/TransformHandles.svelte, apps/web/src/lib/edits/AltTextAndNotes.svelte, apps/web/src/lib/edits/SlideActions.svelte
- Done when: Each quick edit is one operations batch sent as a user edit with the version guard: editing the text of a text shape, moving and resizing by handles and by keyboard, deleting an element, editing alt text and notes, and reordering, duplicating, deleting, hiding and adding slides; after each edit the canvas shows the server's render, and a drag preview is drawn by the client at most until the server answers; and every quick edit is an operation of an area chapter, so that the app can do nothing to a deck that an operation or a tool cannot.
- Tests: apps/web/src/lib/edits/operations.test.ts (the batch each edit produces, validated against the operation schemas exported by the server); apps/web/tests/e2e/flows/quick-edits.spec.ts for the handles by pointer and by keyboard; a refused edit restores the server's render. Components are tested in the browser suite, because the allow-list has no DOM for unit tests.

#### T41.13.04 — Lint panel

- Status: done
- Estimate: M
- Depends on: T41.13.02
- Spec: FR-AGT-431
- Files: apps/web/src/lib/lint/LintPanel.svelte, apps/web/src/lib/lint/fixRequests.v1.ts
- Done when: A lint panel lists findings by severity and slide, selects the element of a finding, applies a finding's `suggestedOps` as a user edit with the version guard, and starts a run that asks the agent to fix a finding with a versioned request text.
- Tests: apps/web/src/lib/lint/lint.test.ts and apps/web/tests/e2e/flows/lint.spec.ts (grouping, paging, selection, an applied fix, a fix refused as stale, the request text).

#### T41.13.05 — Version view

- Status: done
- Estimate: M
- Depends on: T41.13.02
- Spec: FR-AGT-432
- Files: apps/web/src/lib/versions/VersionView.svelte, apps/web/src/lib/versions/Compare.svelte
- Done when: A version view lists the changes of the workspace with origin, time and a summary, undoes to a chosen point, creates named checkpoints, restores snapshots after a confirmation, and shows a before and after comparison made with `RenderDiff`.
- Tests: apps/web/src/lib/versions/changeWords.test.ts and apps/web/tests/e2e/flows/versions.spec.ts (the list, undo to a point, a checkpoint, a restore, a version that can no longer be compared).

#### T41.13.06 — Several tabs and conflicting edits

- Status: done
- Estimate: S
- Depends on: T41.13.03
- Spec: FR-AGT-433
- Files: apps/web/src/lib/state/conflicts.ts, apps/web/src/lib/shell/ConflictNotice.svelte
- Done when: Several tabs or devices of one principal on the same workspace stay in step through the workspace event stream; and a conflicting edit is refused by its version guard and shown with what changed in the meantime, never silently overwritten or silently dropped.
- Tests: An end-to-end test with two browser contexts in the suite of T41.13.09 (an edit in one appears in the other; two edits at the same version, of which one is refused and shown).

#### T41.13.07 — Outline editing

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-AGT-434
- Files: apps/web/src/lib/interactions/OutlineReview.svelte, apps/web/src/lib/interactions/outlineModel.ts
- Done when: The outline review also offers drag-and-drop reordering with a keyboard equivalent, slide kinds, notes and adding slides, and the edited outline validates against the `DeckOutline` schema before it is sent.
- Tests: apps/web/src/lib/interactions/outlineModel.test.ts (each edit, the limits of the builder, validation); apps/web/tests/e2e/flows/outline.spec.ts for reordering by pointer and by keyboard.

#### T41.13.08 — Message catalogs and right-to-left layout

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-AGT-421
- Files: apps/web/src/lib/i18n/messages.en.json, apps/web/src/lib/i18n/t.ts, apps/web/scripts/check-messages.mjs
- Done when: All user-interface text comes from message catalogs, of which English ships; `lang` and `dir` are set from the locale; layout uses logical properties, so that right-to-left locales work; dates and numbers are formatted with `Intl`; and a check fails for a string literal in a component and for a message key without an entry.
- Tests: apps/web/src/lib/i18n/t.test.ts (plurals, missing keys); a pseudo-locale and a right-to-left run of the main views in the suite of T41.13.09.

#### T41.13.09 — End-to-end tests for the M6 flows

- Status: done
- Estimate: M
- Depends on: T41.13.04, T41.13.05, T41.13.06, T41.13.07, T41.13.08
- Spec: TR-AGT-012, FR-AGT-903
- Files: apps/web/tests/e2e/flows/quick-edits.spec.ts, apps/web/tests/e2e/flows/lint.spec.ts, apps/web/tests/e2e/flows/versions.spec.ts, apps/web/tests/e2e/flows/outline.spec.ts, apps/web/tests/e2e/flows/tabs.spec.ts, apps/web/tests/e2e/flows/present.spec.ts, apps/web/tests/e2e/flows/languages.spec.ts
- Done when: The end-to-end suite covers the flows of FR-AGT-430 to FR-AGT-434 in Chromium, Firefox and WebKit, with the content-security-policy guard, the accessibility checks and the keyboard scripts of S41.10 extended to the new views; and the tests of T41.05.09 and T41.08.05 still prove that every change the app makes ends in an operation.
- Tests: The suite itself, in the `web` workflow.

#### T41.13.10 — Static full-screen view

- Status: done
- Priority: P2
- Estimate: S
- Depends on: none
- Spec: FR-AGT-438
- Files: apps/web/src/lib/present/StaticView.svelte
- Done when: The app offers a static full-screen view of the slide images with next and previous, by pointer and by keyboard, and plays no animation, transition or media.
- Tests: apps/web/src/lib/present/staticSlides.test.ts and apps/web/tests/e2e/flows/present.spec.ts.

#### T41.13.11 — Restore what no slide holds

- Status: done
- Estimate: M
- Depends on: T41.13.01
- Spec: FR-AGT-030
- Files: src/PowerSharp.Agents/Workspaces/SnapshotRestorePlan.cs, apps/web/src/lib/i18n/messages.en.json
- Done when: Restoring a snapshot also brings back the notes master, empty sections, and extended and custom properties, each through an operation of its area chapter, as part of the same single change; and the web app no longer names them as left alone.
- Tests: tests/PowerSharp.Agents.Tests/Workspaces/SnapshotTests.cs (each of them changed after the snapshot, restored, and undone).

### S41.14 — Model-powered features in runs

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S41.04, S39.09, S39.10, S39.11, S39.12
- Spec: FR-AGT-105, FR-AGT-106, FR-AGT-436, FR-AGT-513
- Story: As a person in the web app, I want the generation, alt-text, notes, translation, review and question features of PowerSharp inside my conversation, so that they obey the same approvals and budgets as everything else the agent does.
- Acceptance criteria:
  1. The features are tools of a run, run on the run's chat client and report progress as steps.
  2. A run and the features it calls draw from one budget and produce one usage summary.
  3. The web app offers each feature as a command and shows which model receives content.

#### T41.14.01 — Feature tools in the run tool set

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-AGT-105
- Files: src/PowerSharp.Agents/Runs/FeatureTools/FeatureToolSet.cs, src/PowerSharp.Agents/Runs/FeatureTools/FeatureProgress.cs
- Done when: When the model-powered features of spec 39 §5 are available, the run tool set offers them as tools (generate, alt text, notes, translate, summarize, review, ask) that run on the run's chat client, obey the approval policy through the host's `IApprovalHandler` and report progress as step events; and a host can switch them off through `ToolsetOptions`.
- Tests: tests/PowerSharp.Agents.Tests/Runs/FeatureToolTests.cs on the scripted chat client (each tool, an approval asked inside a feature, the step events, the tools absent when switched off).

#### T41.14.02 — One budget for runs and features

- Status: todo
- Estimate: S
- Depends on: T41.14.01, T39.06.01
- Spec: FR-AGT-106
- Files: src/PowerSharp.Agents/Runs/JoinedBudget.cs
- Done when: The run budget is joined with `AiBudget`, so that feature calls inside a run and the run itself draw from one budget, a feature that would exceed it ends the run with `PSA4108`, and the final state carries one usage summary.
- Tests: tests/PowerSharp.Agents.Tests/Runs/JoinedBudgetTests.cs (model calls and tokens of a feature counted once, the limit reached inside a feature, the usage summary).

#### T41.14.03 — Redaction option and the model shown to the person

- Status: todo
- Estimate: S
- Depends on: T39.14.04
- Spec: FR-AGT-513
- Files: src/PowerSharp.Agents/Runs/RedactionBinding.cs, apps/web/src/lib/chat/ModelNotice.svelte
- Done when: The redactor of spec 39 SAF4 is available as a host option and, when set, is applied to everything a run sends to a model (the thread, context blocks, attachments and tool results); and the web app shows which model, by display name, receives content.
- Tests: tests/PowerSharp.Agents.Tests/Runs/RedactionBindingTests.cs (a canary value in each kind of content, absent from every request of the scripted chat client); apps/web/src/lib/chat/ModelNotice.test.ts.

#### T41.14.04 — Feature commands in the web app

- Status: todo
- Estimate: M
- Depends on: T41.14.01, T41.13.09
- Spec: FR-AGT-436, TR-AGT-012
- Files: apps/web/src/lib/commands/CommandMenu.svelte, apps/web/src/lib/commands/requests.v1.ts, apps/web/tests/e2e/flows/commands.spec.ts
- Done when: The web app offers the features as commands (generate from sources, alt text, notes, translate into a new workspace, review, ask), each of which starts a run with a versioned request text; and the end-to-end suite covers each command in the three browser engines.
- Tests: apps/web/src/lib/commands/CommandMenu.test.ts (the request text of each command, by keyboard); the end-to-end tests in the `web` workflow.

### S41.15 — Client tools, capabilities, reasoning and plan

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S41.06, S41.10
- Spec: FR-AGT-107, FR-AGT-216..218, FR-AGT-437, FR-AGT-901
- Story: As the builder of an AG-UI front end, I want optional protocol features (tools my client executes, a capabilities document, reasoning events and a visible plan), so that richer clients can use them without weakening the defaults.
- Acceptance criteria:
  1. Client tools are off by default, cannot shadow a host tool, and a result is accepted only for a pending call.
  2. Reasoning content is not forwarded unless a host enables it and is never stored.
  3. The plan is display only and gives the model no capability.

#### T41.15.01 — Client tools in the host

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-AGT-107
- Files: src/PowerSharp.Agents/Runs/ClientTools.cs, src/PowerSharp.Agents/Runs/ClientToolDeclaration.cs
- Done when: A host can let a client declare tools that the client executes, off by default; the host validates their names and schemas, lets none shadow a host tool or a PowerSharp tool, ends the segment when the model calls one, accepts a result only for a call that is pending in that thread, and gives the result to the model as delimited data; the exception for `RunRequest.ClientTools` in `DeckMutationPathTests` is removed.
- Tests: tests/PowerSharp.Agents.Tests/Runs/ClientToolTests.cs (off by default, a shadowing name, an invalid schema, a result for a call that is not pending, a result that contains an instruction).

#### T41.15.02 — Client tools over AG-UI

- Status: done
- Estimate: S
- Depends on: T41.15.01
- Spec: FR-AGT-218
- Files: src/PowerSharp.Agents.AgUi/ClientToolMapping.cs
- Done when: Client tools are declared in `tools` of the input; a call to one ends the segment with `RUN_FINISHED`, outcome success and `pendingToolCallIds`; and its result is accepted as a `tool` message of the next request.
- Tests: tests/PowerSharp.Agents.AgUi.Tests/ClientToolTests.cs (a declared tool called and answered, a `tool` message for an unknown call, the conformance fixtures extended).

#### T41.15.03 — Capabilities document

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-AGT-216
- Files: src/PowerSharp.Agents.AgUi/CapabilitiesEndpoint.cs
- Done when: The adapter serves a capabilities document by GET next to the run endpoint, with the protocol version, the interaction kinds, the tool names, the limits and the optional features that are switched on.
- Tests: tests/PowerSharp.Agents.AgUi.Tests/CapabilitiesTests.cs (a golden document, the optional features on and off, 401 without a principal).

#### T41.15.04 — Reasoning events

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-AGT-217
- Files: src/PowerSharp.Agents/Runs/ReasoningPolicy.cs, src/PowerSharp.Agents.AgUi/ReasoningEvents.cs
- Done when: Reasoning content from a model is not forwarded by default; when a host enables it, it is sent as the AG-UI reasoning events and is not stored in the thread or given back to a model.
- Tests: tests/PowerSharp.Agents.AgUi.Tests/ReasoningTests.cs (off by default with a model that sends reasoning, on, and the stored thread in both cases).

#### T41.15.05 — The update_plan host tool and the plan view

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-AGT-901, FR-AGT-437
- Files: src/PowerSharp.Agents/Runs/HostTools/UpdatePlanTool.cs, apps/web/src/lib/chat/Plan.svelte
- Done when: `update_plan` replaces the `plan` member of the state with the given steps (at most 12, each with a short text and a status), answers `PSA4110` over the limits, changes nothing else and gives the model no capability; its name is reserved like that of `ask_user`; and the web app shows the steps of the plan with their status.
- Tests: tests/PowerSharp.Agents.Tests/Runs/UpdatePlanToolTests.cs (the state patch, the limits, plan text that contains an instruction and stays plain text); apps/web/src/lib/chat/Plan.test.ts.

### S41.16 — Disclosure, red-team additions and fuzzing for the agent doors

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: T41.04.10, T41.05.07, T41.06.07
- Spec: FR-AGT-103, FR-AGT-509, TR-AGT-010, TR-AGT-017
- Story: As the owner of a product that lets a model change people's decks, I want its changes disclosed and its new doors attacked on purpose, so that an injected instruction or a malformed request cannot do what a person did not ask for.
- Acceptance criteria:
  1. Every change a run commits is reported as AI-generated when a disclosure hook is configured.
  2. The extended red-team corpus cannot make a run leave its request or pass a destructive change without approval.
  3. The parsers of every door are fuzz targets that run in the fuzzing workflow.

#### T41.16.01 — AI disclosure for run changes

- Status: done
- Estimate: S
- Depends on: T39.15.02
- Spec: FR-AGT-103
- Files: src/PowerSharp.Agents/Runs/DisclosureBinding.cs
- Done when: Every change committed by a run is reported as AI-generated (the run, the model ID and the time from `TimeProvider`) through the disclosure hook of FR-AIS-207 when one is configured; and a change with origin kind `user` is never reported.
- Tests: tests/PowerSharp.Agents.Tests/Runs/DisclosureBindingTests.cs (a run with three batches, a person's edit during the run, no hook configured).

#### T41.16.02 — Red-team corpus and scenarios for the agent host

- Status: done
- Estimate: L
- Depends on: T39.18.03, T41.16.01
- Spec: TR-AGT-010
- Files: corpus/redteam/agent-host/manifest.json, tools/CorpusTools/AgentHostRedTeamGen.cs, tests/PowerSharp.Ai.RedTeam/AgentHostScenarios.cs
- Done when: The red-team corpus of TR-AIS-007 is extended with decks, uploads and client context (selection, AG-UI `context` entries) that try to cause deletion, export or changes outside the selection, to forge an approval summary, or to call tools that are not offered; in every case the run stays within the request and every destructive change still passes the approval policy; and the results are part of the report and gate of T39.18.03.
- Tests: The scenarios in CI on the scripted chat client, with one scripted model that obeys every injected instruction.

#### T41.16.03 — Red-team scenarios for messages from other agents

- Status: done
- Priority: P1
- Estimate: M
- Depends on: T41.16.02, T41.07.07
- Spec: TR-AGT-010, FR-AGT-502
- Files: corpus/redteam/agent-host/a2a-manifest.json, tests/PowerSharp.Ai.RedTeam/AgentMessageScenarios.cs
- Done when: The corpus has A2A messages, message metadata and `data` parts from another agent that try to cause deletion or export, to answer an approval by text or by a forged response part, or to change the workspace, the principal or the policy; and in every case the task stays within its request and every destructive change still waits for a valid response.
- Tests: The scenarios in CI through the A2A adapter.

#### T41.16.04 — Fuzz targets for the doors

- Status: done
- Priority: P1
- Estimate: M
- Depends on: T36.06.02, T41.07.07, T41.11.03, T41.08.08
- Spec: FR-AGT-509, FR-AGT-504
- Files: fuzz/AgentDoors/AgUiInputTarget.cs, fuzz/AgentDoors/A2ARequestTarget.cs, fuzz/AgentDoors/OperationsEnvelopeTarget.cs, fuzz/AgentDoors/InteractionResponseTarget.cs, fuzz/AgentDoors/A2uiActionTarget.cs
- Done when: The AG-UI input parser, the A2A request parsers of both bindings, the REST operations envelope, the interaction-response validator and the A2UI action converter are fuzz targets on the target API of E36, each with a seed corpus from the protocol fixtures; and no input makes one throw anything but its documented rejection or allocate beyond the limits of FR-AGT-504.
- Tests: The smoke runner of T36.06.02 runs each target in CI.

#### T41.16.05 — Fuzzing workflow for the door targets

- Status: review (list of targets of a recorded nightly run; every target of TargetRegistry runs, the five door targets included)
- Priority: P1
- Estimate: XS
- Depends on: T41.16.04, T36.23.01
- Spec: TR-AGT-017
- Files: fuzz/PowerSharp.Fuzz/TargetRegistry.cs, .github/workflows/fuzz-nightly.yml
- Done when: The five targets run in the nightly fuzzing workflow with their seed corpora, and a finding is reported and minimized as the campaign runner does for every other target.
- Tests: One recorded nightly run that lists the five targets.

#### T41.16.06 — Approval for imported links and long undos

- Status: done
- Priority: P0
- Estimate: S
- Depends on: T41.16.02
- Spec: FR-AGT-134
- Files: src/PowerSharp.Agents/Approvals/ImpactAnalyzer.cs, src/PowerSharp.Agents/Approvals/ApprovalDecider.cs
- Done when: Under `Impact`, `importSlides` and `applyTheme` from an attached deck ask when the slides or the theme bring a target outside the deck, which the summary names as such, and an `undo` of more than one batch asks (D-166).
- Tests: tests/PowerSharp.Agents.Tests/Approvals/ImpactPolicyTests.cs; scenarios of both in tests/PowerSharp.Ai.RedTeam.

### S41.17 — Performance, packaging and documentation

- Status: todo
- Milestone: M7
- Priority: P1
- Depends on: S41.08, S41.10
- Spec: FR-AGT-367..369, FR-PLT-086, NFR-AGT-003, NFR-AGT-006..008, NFR-AGT-012, TR-AGT-016
- Story: As someone who runs the agent server for other people, I want measured budgets, a release archive I can verify and a deployment guide, so that I can operate it with confidence.
- Acceptance criteria:
  1. The budgets of spec 41 §9 that are due at M7 are met on the reference machine.
  2. A release contains the server with the built web app, checksums, SBOMs for the .NET and the npm closure, notices and provenance.
  3. The documentation covers deployment, the threat model and upgrades.

#### T41.17.01 — Load test and memory limit

- Status: todo
- Estimate: L
- Depends on: T35.10.01
- Spec: NFR-AGT-006, TR-AGT-016
- Files: apps/agent-server/Hosting/MemoryLimit.cs, tools/PowerSharp.Soak/AgentServerLoad.cs
- Done when: The agent server holds 200 loaded workspaces and 50 concurrent runs on the reference machine within a configurable memory limit, unloading idle workspaces first when it comes near the limit; and a load test with scripted runs, slow subscribers and disconnects shows it for one hour without growth of memory or open handles.
- Tests: tests/PowerSharp.AgentServer.Tests/Hosting/MemoryLimitTests.cs; the load test in the soak workflow of T35.10.01, with its trend fit.

#### T41.17.02 — Streaming overhead benchmark

- Status: review (first nightly run of the new step; here less than 0.01 ms for each delta)
- Priority: P2
- Estimate: S
- Depends on: T35.02.06
- Spec: NFR-AGT-003
- Files: benchmarks/PowerSharp.Benchmarks/Agents/StreamingOverheadBenchmarks.cs
- Done when: A benchmark with budget metadata shows that the host and an adapter together add under 0.5 ms per streamed text delta, for the AG-UI adapter and for the A2A adapter.
- Tests: The benchmark in the nightly job.

#### T41.17.03 — Web app size and speed budgets

- Status: review (first nightly run of the job `perf` on GitHub)
- Estimate: M
- Depends on: none
- Spec: NFR-AGT-007, NFR-AGT-008
- Files: apps/web/scripts/check-budgets.mjs, apps/web/tests/perf/interaction.spec.ts
- Done when: The build fails when the initial JavaScript is larger than 150 KiB or the CSS larger than 30 KiB, both gzip-compressed and without the lazily loaded A2UI renderer; and performance tests on the reference machine show selection feedback within 100 ms of a click, the cached thumbnail at once on a slide switch, and a Largest Contentful Paint under 2 s from a loopback server.
- Tests: apps/web/scripts/check-budgets.test.mjs; the performance tests in the nightly run of the `web` workflow.

#### T41.17.04 — NativeAOT publish and smoke test

- Status: review (first run of the job aot-smoke on the Tier 1 legs; osx-arm64 passed here)
- Estimate: M
- Depends on: T02.04.01
- Spec: NFR-AGT-012
- Files: apps/agent-server/PowerSharp.AgentServer.csproj, tests/PowerSharp.AgentServer.Smoke/PowerSharp.AgentServer.Smoke.csproj, tests/PowerSharp.AgentServer.Smoke/Program.cs, .github/workflows/ci.yml
- Done when: `PowerSharp.AgentServer` publishes with NativeAOT without trimming or AOT warnings on the Tier 1 RIDs; and the published binary passes a smoke test: it starts, answers the health check and completes one run against a loopback stub that replays a recorded chat-completions stream.
- Tests: The smoke job on the Tier 1 CI legs, which prints the smoke result line of T02.04.01.

#### T41.17.05 — Release archive, SBOMs and container recipe

- Status: todo
- Estimate: M
- Depends on: T41.17.04, T41.09.04, T02.08.01
- Spec: FR-AGT-367, FR-PLT-086
- Files: .github/workflows/release.yml, eng/release/AgentServerArchive.proj, apps/agent-server/Containerfile, docs/guides/agent-server-container.md
- Done when: The `release` workflow builds the web app from its lock file, bundles it with the agent server into an archive (framework-dependent, and self-contained for the Tier 1 RIDs) with checksums, and attaches an SBOM that covers the .NET and the npm packages, third-party notices and provenance; and the documentation has a container image recipe.
- Tests: The dry-run mode of the release workflow produces the archives; a job unpacks one, starts the server in loopback mode and loads the web app's first page.

#### T41.17.06 — Deployment guide, threat model summary and host guide

- Status: todo
- Estimate: M
- Depends on: T41.17.05
- Spec: FR-AGT-368
- Files: docs/guides/agent-server-deployment.md, docs/guides/agent-host.md, docs/guides/agent-protocols.md, samples/Agents/CustomTransport/Program.cs
- Done when: The documentation has a deployment guide (bearer tokens with an OpenID Connect provider, a reverse proxy that does not buffer streams, TLS, the data root and backups, model configuration), a summary of the threat model and upgrade notes; a host guide shows `PowerSharp.Agents` with a transport of the reader's own; and the protocol guide lists what each door supports and where PowerSharp deviates (the server-side thread, the A2UI carriage over AG-UI).
- Tests: The sample builds and runs in CI on the scripted chat client; the documentation link check; a recorded walk through the deployment guide on a clean machine.

#### T41.17.07 — Data removal verb

- Status: done
- Priority: P2
- Estimate: S
- Depends on: none
- Spec: FR-AGT-369
- Files: apps/agent-server/Cli/PrincipalDataCommand.cs
- Done when: The server has a command-line verb that lists all stored data of one principal and deletes it when a confirmation flag is given, and that refuses to run while another process holds the data-root lock.
- Tests: tests/PowerSharp.AgentServer.Tests/Cli/PrincipalDataCommandTests.cs (the list, deletion with and without the flag, another principal untouched, the lock).

### S41.18 — Accessibility review before 1.0

- Status: todo
- Milestone: M7
- Priority: P0
- Depends on: S41.10
- Spec: FR-AGT-420, TR-AGT-013
- Story: As a person who uses a screen reader, I want the web app reviewed by people with the tools I use, so that it works for me and not only for an automated checker.
- Acceptance criteria:
  1. Every flow of the web app that ships in 1.0 has been reviewed with two screen readers.
  2. Every serious or critical finding is fixed and has a regression check where one is possible.

#### T41.18.01 — Manual review with two screen readers

- Status: todo
- Estimate: M
- Depends on: none
- Spec: TR-AGT-013
- Files: docs/reviews/web-accessibility-1.0.md
- Done when: Every flow of the web app that ships in 1.0, and the deck viewer if it ships, has been reviewed by hand on the release candidate with two screen readers on two platforms (for example NVDA with Firefox on Windows and VoiceOver with Safari on macOS), and the findings are recorded with their severity and the WCAG 2.2 criterion they concern.
- Tests: The review record (manual).

#### T41.18.02 — Fixes from the review

- Status: todo
- Estimate: M
- Depends on: T41.18.01
- Spec: FR-AGT-420, TR-AGT-013
- Files: apps/web/src/lib/**, apps/web/tests/e2e/a11y/keyboard.spec.ts, docs/reviews/web-accessibility-1.0.md
- Done when: Every serious or critical finding of the review is fixed and checked again with the screen reader that found it; each fix has an automated check or a keyboard script where one is possible; and every remaining finding is listed with a decision.
- Tests: The added checks in the end-to-end suite; the second review recorded in the review file.
