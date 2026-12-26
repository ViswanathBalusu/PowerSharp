# E39 — AI services and MCP server

- Status: todo
- Milestones: M3, M6, M7
- Priority: P1
- Spec: [39-ai-services-mcp.md](../spec/39-ai-services-mcp.md)
- Depends on: E38, E24, E27, E41
- Goal: Any agent can use PowerSharp through AOT-safe `AIFunction` tools or a stateless MCP server (revision 2026-07-28) with structured output, resource links, multi round-trip elicitation, subscriptions, progress, cancellation, the Tasks and MCP Apps extensions and OAuth 2.1, and model-powered features run safely on models that the caller or the host supplies.

## Scope

`PowerSharp.Ai` (tool functions, sessions with commit notifications and a replaceable session provider, feature infrastructure, deck generation, alt text, speaker notes, translation, summary, review, question answering, embeddings, safety measures SAF1–SAF7, AI-disclosure hooks), `PowerSharp.Ai.Tokenizers`, and `PowerSharp.Mcp` (server core for MCP revision 2026-07-28 with the legacy handshake for older clients, elicitation, progress, cancellation, subscriptions and the Tasks extension, model-powered feature tools on a host-configured model, transports and authorization, sandbox and limits, the MCP Apps linkage to the deck viewer, distribution), plus the fake chat client kit, the MCP conformance suite, the red-team suite, the offline evaluation set and Microsoft Agent Framework samples. The agent interface itself is E38; AI-disclosure marking formats (including C2PA) are chapter 40; the agent host, the AG-UI and A2A adapters, the agent server, the web app and the source of the deck viewer document are E41 (story S39.23 embeds the viewer file that E41 story S41.12 builds).

## Exit criteria

1. The tool set and the MCP server pass the conformance suite on stdio and Streamable HTTP for MCP revision 2026-07-28, including multi round-trip elicitation, subscriptions, the caching fields and the legacy handshake for older clients.
2. Every model-powered feature passes its tests with the scripted fake chat client, and no test calls a live model.
3. The red-team suite shows no operation beyond the user's request.
4. The MCP server ships as a library, a dotnet tool and NativeAOT binaries with SBOMs and provenance.
5. Every AI-generated change is reported and reaches the disclosure hook.
6. The deck viewer is declared and served as an MCP Apps resource, and every tool still returns its complete text and structured result to hosts without MCP Apps.

## Stories

### S39.01 — Agent tool functions

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S38.02, S38.03, S38.04, S38.05, S38.06, S38.07, S38.08, S38.10
- Spec: FR-AIS-001, FR-AIS-010..012, FR-AIS-100..103, FR-AIS-105..108
- Story: As an agent developer, I want PowerSharp as AOT-safe `AIFunction` tools with schemas and annotations, so that any function-calling model or Microsoft Agent Framework agent can work on decks.
- Acceptance criteria:
  1. `PowerSharpTools.Create` returns every tool of spec §4 with input and output schemas and annotations, without reflection.
  2. Destructive tools honour approval and dry run, and results stay within the size budget.
  3. A session publishes one commit notification per committed change and none for dry runs or rejected batches, and hosts reach sessions through one provider interface.

#### T39.01.01 — Package setup and presentation sessions

- Status: done
- Estimate: S
- Depends on: T01.01.02
- Spec: FR-AIS-001, FR-AIS-100
- Files: src/PowerSharp.Ai/PowerSharp.Ai.csproj, src/PowerSharp.Ai/Sessions/PresentationSession.cs, src/PowerSharp.Ai/Sessions/DeckHandle.cs
- Done when: The package references only `Microsoft.Extensions.AI.Abstractions` beyond PowerSharp packages; sessions hold decks under random handles with open, create, save and close.
- Tests: tests/PowerSharp.Ai.Tests/Sessions/PresentationSessionTests.cs; the dependency audit covers the package.

#### T39.01.02 — Tool base class and argument contracts

- Status: done
- Estimate: M
- Depends on: T39.01.01, T38.10.02
- Spec: FR-AIS-010, FR-AIS-101
- Files: src/PowerSharp.Ai/Tools/PowerSharpToolFunction.cs, src/PowerSharp.Ai/Tools/ToolAnnotations.cs, src/PowerSharp.Ai/Tools/ToolJsonContext.cs
- Done when: A hand-written `AIFunction` subclass parses arguments with source-generated contracts, exposes the [38] schemas as input and output schemas, and reports annotations.
- Tests: tests/PowerSharp.Ai.Tests/Tools/ToolBaseTests.cs, including an AOT smoke invocation.

#### T39.01.03 — Read-only tools

- Status: done
- Estimate: M
- Depends on: T39.01.02
- Spec: FR-AIS-010, FR-AIS-105
- Files: src/PowerSharp.Ai/Tools/DescribeTools.cs, src/PowerSharp.Ai/Tools/FindTextTool.cs, src/PowerSharp.Ai/Tools/GetSchemaTool.cs
- Done when: `describe_presentation`, `describe_slide`, `describe_template`, `find_text` (with regex timeouts) and `get_schema` return compact JSON.
- Tests: tests/PowerSharp.Ai.Tests/Tools/ReadOnlyToolTests.cs snapshots results on the golden corpus.

#### T39.01.04 — Render and lint tools

- Status: done
- Estimate: S
- Depends on: T39.01.02
- Spec: FR-AIS-012
- Files: src/PowerSharp.Ai/Tools/RenderTools.cs, src/PowerSharp.Ai/Tools/LintTool.cs
- Done when: `render_slide` and `render_contact_sheet` return `DataContent` images with the mark map as JSON text, and `lint_presentation` returns findings.
- Tests: tests/PowerSharp.Ai.Tests/Tools/RenderAndLintToolTests.cs.

#### T39.01.05 — Mutating tools with approval and dry run

- Status: done
- Estimate: M
- Depends on: T39.01.02
- Spec: FR-AIS-011
- Files: src/PowerSharp.Ai/Tools/ApplyOperationsTool.cs, src/PowerSharp.Ai/Tools/BuildFromOutlineTool.cs, src/PowerSharp.Ai/Tools/UndoTool.cs, src/PowerSharp.Ai/Tools/IApprovalHandler.cs
- Done when: `apply_operations`, `build_from_outline` and `undo` support dry run and call `IApprovalHandler` before destructive changes, refusing on denial.
- Tests: tests/PowerSharp.Ai.Tests/Tools/MutatingToolTests.cs covers approval, denial and dry run.

#### T39.01.06 — export_presentation

- Status: done
- Estimate: S
- Depends on: T39.01.05, T27.22.03, T27.22.04
- Spec: FR-AIS-106, FR-AIS-211
- Files: src/PowerSharp.Ai/Tools/ExportTool.cs, src/PowerSharp.Ai/Tools/IExportDestination.cs
- Done when: PDF, PNG, SVG, Markdown and HTML exports write only to host-approved destinations and return a link for large outputs; out-of-scope formats return `PSA3701`.
- Tests: tests/PowerSharp.Ai.Tests/Tools/ExportToolTests.cs.

#### T39.01.07 — Result size budget

- Status: done
- Estimate: S
- Depends on: T39.01.03
- Spec: FR-AIS-102
- Files: src/PowerSharp.Ai/Tools/ResultBudget.cs
- Done when: Results over the configured budget are truncated with the [38] budgeting rules and return refs for omitted parts.
- Tests: tests/PowerSharp.Ai.Tests/Tools/ResultBudgetTests.cs.

#### T39.01.08 — Toolset factory and Agent Framework compatibility

- Status: done
- Estimate: S
- Depends on: T39.01.04, T39.01.06, T39.01.07
- Spec: FR-AIS-010, FR-AIS-103, FR-AIS-210
- Files: src/PowerSharp.Ai/Tools/PowerSharpTools.cs, src/PowerSharp.Ai/Tools/ToolsetOptions.cs
- Done when: `PowerSharpTools.Create(ToolsetOptions)` returns the configured tools, usable with function-invoking chat clients and as Agent Framework agent tools.
- Tests: tests/PowerSharp.Ai.Tests/Tools/ToolsetTests.cs drives a function-call loop with the fake chat client.

#### T39.01.09 — Commit notifications

- Status: done
- Estimate: S
- Depends on: T39.01.05
- Spec: FR-AIS-107
- Files: src/PowerSharp.Ai/Sessions/SessionCommit.cs, src/PowerSharp.Ai/Sessions/PresentationSession.cs
- Done when: A session publishes one commit notification after every committed change to a deck it holds (applied batch, build, undo, redo, save and close) with the handle, the versions before and after, the created, changed and deleted refs and the caller's origin tag; dry runs and rejected batches publish nothing, and a subscriber can neither veto nor alter a change.
- Tests: tests/PowerSharp.Ai.Tests/Sessions/SessionCommitTests.cs covers each kind of change, a dry run, a rejected batch, a subscriber that throws and the order of notifications under concurrent callers.

#### T39.01.10 — Session provider interface

- Status: done
- Priority: P1
- Estimate: XS
- Depends on: T39.01.01
- Spec: FR-AIS-108
- Files: src/PowerSharp.Ai/Sessions/IPresentationSessionProvider.cs
- Done when: `IPresentationSessionProvider` is defined in `PowerSharp.Ai` next to `PresentationSession` and resolves the session of a principal asynchronously with a `CancellationToken`, so that a host can serve the same open decks through several front ends without a reference to `PowerSharp.Mcp`.
- Tests: tests/PowerSharp.Ai.Tests/Sessions/SessionProviderContractTests.cs with a fake provider; the public API baseline records the interface.

### S39.02 — MCP server core

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S39.01
- Spec: FR-AIS-090, FR-AIS-108, FR-AIS-110..112, FR-AIS-118, FR-AIS-119, FR-AIS-126, FR-AIS-220, FR-AIS-221
- Story: As a user of any MCP client, I want PowerSharp's tools, resources and prompts over MCP revision 2026-07-28 with structured output, and over the legacy handshake when my client is older, so that my client can drive presentations without custom integration.
- Acceptance criteria:
  1. Discovery, per-request metadata validation, tools, resources, prompts, subscriptions and the caching fields pass the conformance suite, and no request needs `initialize` or a protocol session.
  2. The implementation path (official SDK or in-house) follows decision D-012 behind one internal abstraction.
  3. A host can replace the session provider, so that the same open decks are served through MCP and through other front ends.

#### T39.02.01 — D-012 evaluation and server core abstraction

- Status: done
- Estimate: S
- Depends on: T00.02.01
- Spec: FR-AIS-090
- Files: docs/mcp/sdk-evaluation.md, src/PowerSharp.Mcp/Hosting/IMcpServerCore.cs
- Done when: The evaluation compares the official C# SDK (2.x) and an in-house implementation (coverage of revision 2026-07-28 and its Tasks and MCP Apps extensions, interoperability with clients of earlier revisions, NativeAOT, dependency closure) for D-012, and an internal abstraction isolates the choice.
- Tests: Owner decision recorded; tests/PowerSharp.Mcp.Tests/Hosting/ServerCoreTests.cs runs the server with a fake core.

#### T39.02.02 — Discovery, request metadata and JSON-RPC

- Status: done
- Estimate: M
- Depends on: T39.02.01
- Spec: FR-AIS-110
- Files: src/PowerSharp.Mcp/Protocol/Discovery.cs, src/PowerSharp.Mcp/Protocol/RequestMetadata.cs, src/PowerSharp.Mcp/Hosting/SdkServerCore.cs
- Done when: JSON-RPC 2.0 messages, `server/discover` (supported versions, capabilities, extensions and instructions), validation of the protocol version and the client capabilities in every request's `_meta` (-32602 when one is missing, -32022 with the supported versions, -32021 naming the capability) and a `resultType` on every result work with source-generated contracts (or SDK wiring under D-012); no request needs `initialize`, `ping` or a protocol session.
- Tests: tests/PowerSharp.Mcp.Tests/Protocol/DiscoveryTests.cs, tests/PowerSharp.Mcp.Tests/Protocol/RequestMetadataTests.cs (each error with its code and data).

#### T39.02.03 — Tools with structured content

- Status: done
- Estimate: M
- Depends on: T39.02.02
- Spec: FR-AIS-090, FR-AIS-111
- Files: src/PowerSharp.Mcp/Server/ToolHandler.cs
- Done when: `tools/list` (paginated) and `tools/call` expose the tool set with `inputSchema`, `outputSchema`, annotations, `structuredContent` and a text form.
- Tests: tests/PowerSharp.Mcp.Tests/Server/ToolHandlerTests.cs validates structured content against output schemas.

#### T39.02.04 — Session tools

- Status: done
- Estimate: S
- Depends on: T39.02.03
- Spec: FR-AIS-090, FR-AIS-100
- Files: src/PowerSharp.Mcp/Server/SessionTools.cs, src/PowerSharp.Mcp/Sandbox/PathSandbox.cs
- Done when: `open_presentation`, `create_presentation`, `save_presentation`, `close_presentation` and `list_open_presentations` manage the principal's open decks.
- Tests: tests/PowerSharp.Mcp.Tests/Server/SessionToolTests.cs.

#### T39.02.05 — Resources, templates and resource links

- Status: done
- Estimate: M
- Depends on: T39.02.03
- Spec: FR-AIS-090, FR-AIS-112
- Files: src/PowerSharp.Mcp/Server/ResourceHandler.cs
- Done when: The resource templates of spec §7.1 list and read, and tool results return resource links for images, exports and large views.
- Tests: tests/PowerSharp.Mcp.Tests/Server/ResourceHandlerTests.cs.

#### T39.02.06 — Prompts

- Status: done
- Estimate: S
- Depends on: T39.02.03
- Spec: FR-AIS-090
- Files: src/PowerSharp.Mcp/Server/PromptHandler.cs, src/PowerSharp.Mcp/Prompts/
- Done when: `create_deck_from_outline`, `review_deck`, `make_accessible` and `translate_deck` list and render with arguments.
- Tests: tests/PowerSharp.Mcp.Tests/Server/PromptHandlerTests.cs.

#### T39.02.07 — Error mapping

- Status: done
- Estimate: S
- Depends on: T39.02.03
- Spec: FR-AIS-118
- Files: src/PowerSharp.Mcp/Server/ErrorMapping.cs
- Done when: Tool failures become `isError` results with the [38] error JSON, and protocol failures JSON-RPC errors.
- Tests: tests/PowerSharp.Mcp.Tests/Server/ErrorMappingTests.cs.

#### T39.02.08 — Names, descriptions and icons

- Status: done
- Estimate: S
- Depends on: T39.02.06
- Spec: FR-AIS-119
- Files: src/PowerSharp.Mcp/Server/Catalog.cs, docs/mcp/tool-catalog.md
- Done when: Names, titles, short descriptions with example arguments and icons are defined once, documented, and frozen by a snapshot test.
- Tests: tests/PowerSharp.Mcp.Tests/Server/CatalogSnapshotTests.cs.

#### T39.02.09 — Legacy handshake for older clients

- Status: done
- Priority: P1
- Estimate: M
- Depends on: T39.02.02
- Spec: FR-AIS-126
- Files: src/PowerSharp.Mcp/Protocol/LegacyHandshake.cs
- Done when: A client of revision 2025-11-25 or earlier completes `initialize`, `notifications/initialized` and `ping` and is then served with the negotiated revision's semantics; with legacy clients switched off, `initialize` is answered with an error that names the supported versions; approvals for legacy clients use the configured `IApprovalHandler`. The HTTP side of the handshake is part of T39.05.02.
- Tests: tests/PowerSharp.Mcp.Tests/Protocol/LegacyHandshakeTests.cs replays recorded transcripts of a 2025-11-25 client, with legacy clients on and off.

#### T39.02.10 — Caching metadata and deterministic lists

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T39.02.05, T39.02.06
- Spec: FR-AIS-220
- Files: src/PowerSharp.Mcp/Server/CacheMetadata.cs
- Done when: Complete results of `server/discover`, `tools/list`, `prompts/list`, `resources/list`, `resources/templates/list` and `resources/read` carry `ttlMs` and `cacheScope` (`public` for lists that do not depend on the principal, `private` with the shortest lifetime the protocol allows for deck views and slide images), and `tools/list` returns the tools in the same order on every call.
- Tests: tests/PowerSharp.Mcp.Tests/Server/CacheMetadataTests.cs checks every listed method and the list order across calls and principals.

#### T39.02.11 — Subscriptions

- Status: done
- Priority: P1
- Estimate: M
- Depends on: T39.02.05, T39.01.09
- Spec: FR-AIS-221
- Files: src/PowerSharp.Mcp/Server/SubscriptionHandler.cs
- Done when: `subscriptions/listen` serves list changes of tools, prompts and resources and resource subscriptions on deck views and slide images: `notifications/subscriptions/acknowledged` comes first, every notification carries the subscription ID in `_meta`, a resource-updated notification follows each commit notification for a subscribed deck resource, and no notification is sent about a deck that the subscriber's principal does not own.
- Tests: tests/PowerSharp.Mcp.Tests/Server/SubscriptionTests.cs covers the acknowledgement, updates after commits, list changes and a second principal.

#### T39.02.12 — Replaceable session provider in the server

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T39.02.04, T39.01.10
- Spec: FR-AIS-108
- Files: src/PowerSharp.Mcp/Hosting/DefaultSessionProvider.cs, src/PowerSharp.Mcp/Server/SessionTools.cs
- Done when: `PowerSharp.Mcp` obtains its sessions only through `IPresentationSessionProvider`, keyed by principal; the default provider keeps the server's own sessions, and a provider supplied by the host makes decks that were opened outside MCP reachable through the MCP tools and resources.
- Tests: tests/PowerSharp.Mcp.Tests/Hosting/SessionProviderTests.cs replaces the provider and checks that a deck opened outside MCP is listed, changed and reported through MCP.

### S39.03 — MCP client features: elicitation, progress, cancellation and tasks

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S39.02
- Spec: FR-AIS-114..117, FR-AIS-128
- Story: As an MCP user, I want the server to ask me before destructive steps, show progress, stop when I cancel and run long jobs as tasks, so that agent work is safe and responsive.
- Acceptance criteria:
  1. Approvals and missing parameters use multi round-trip elicitation when the request declares it, with integrity-protected request state, and the configured approval handler otherwise.
  2. Progress, cancellation and the Tasks extension pass the conformance suite.

#### T39.03.01 — Roots-driven sandbox

- Status: wont-do (client roots are deprecated in MCP revision 2026-07-28; FR-AIS-115 now forbids requesting them, and its sandbox rule is covered by T39.07.01)
- Estimate: S
- Depends on: T39.02.02, T39.07.01
- Spec: FR-AIS-115
- Files: src/PowerSharp.Mcp/Client/RootsTracker.cs
- Done when: The server requests roots, merges them with `--allow-root`, and updates the sandbox on list-changed notifications.
- Tests: tests/PowerSharp.Mcp.Tests/Client/RootsTrackerTests.cs.

#### T39.03.02 — Elicitation for approvals and parameters

- Status: done
- Estimate: M
- Depends on: T39.02.03
- Spec: FR-AIS-114
- Files: src/PowerSharp.Mcp/Client/ElicitationApprovalHandler.cs, src/PowerSharp.Mcp/Client/InputRequiredResult.cs
- Done when: Destructive tools ask for approval and for missing required parameters through multi round-trip elicitation (an `input_required` result with form-mode `elicitation/create` requests and flat schemas) when the request declares the elicitation capability; decline and cancel are refusals that leave the deck unchanged; no input request kind that the client did not declare is sent; passwords, keys and tokens are never elicited; and the configured `IApprovalHandler` is used otherwise.
- Tests: tests/PowerSharp.Mcp.Tests/Client/ElicitationTests.cs covers accept, decline, cancel, a request without the capability and the fallback handler.

#### T39.03.03 — Progress notifications

- Status: done
- Estimate: S
- Depends on: T39.02.03, T38.11.05
- Spec: FR-AIS-116
- Files: src/PowerSharp.Mcp/Client/ProgressBridge.cs, src/PowerSharp.Ai/Tools/ToolCallContext.cs
- Done when: Engine and export progress map to `notifications/progress` with increasing progress values on the response stream of the originating request when it carries a progress token.
- Tests: tests/PowerSharp.Mcp.Tests/Client/ProgressTests.cs.

#### T39.03.04 — Cancellation

- Status: done
- Estimate: S
- Depends on: T39.02.03
- Spec: FR-AIS-116
- Files: src/PowerSharp.Mcp/Sandbox/SessionLimits.cs, src/PowerSharp.Mcp/Hosting/SdkServerCore.cs
- Done when: `notifications/cancelled` on stdio, and the transport's signal that the client closed the response stream on HTTP, cancel the request's token; work stops within 200 ms, the change is rolled back and no result is sent.
- Tests: tests/PowerSharp.Mcp.Tests/Client/CancellationTests.cs measures latency for both signals with a fake transport.

#### T39.03.05 — Tasks extension for long-running tools

- Status: done
- Estimate: M
- Depends on: T39.03.03, T39.03.04
- Spec: FR-AIS-117
- Files: src/PowerSharp.Mcp/Server/TaskManager.cs, src/PowerSharp.Mcp/Protocol/TaskMessages.cs
- Done when: The export, contact-sheet and outline tools support the MCP Tasks extension (`io.modelcontextprotocol/tasks`) for requests that declare it: a task result instead of the final result, `tasks/get`, `tasks/update` and `tasks/cancel`, unguessable task IDs bound to the principal, and results released after the task's `ttlMs`.
- Tests: tests/PowerSharp.Mcp.Tests/Server/TaskManagerTests.cs with a fake `TimeProvider` and a second principal.

#### T39.03.06 — Request-state protection

- Status: done
- Estimate: M
- Depends on: T39.03.02
- Spec: FR-AIS-128
- Files: src/PowerSharp.Mcp/Client/RequestStateProtector.cs
- Done when: The `requestState` of an `input_required` result is integrity-protected (HMAC-SHA-256 or an AEAD cipher with a per-process key from `RandomNumberGenerator`) and binds the principal, the tool name, a digest of the arguments, the deck handle and version and an expiry (default 10 minutes); a retry whose state fails verification, has expired or names a deck whose version has changed is rejected without changing anything, and an approved batch is applied with `IfMatchVersion` set to the bound version.
- Tests: tests/PowerSharp.Mcp.Tests/Client/RequestStateTests.cs covers forged, truncated, replayed and expired state, another principal, other arguments and a changed deck version.

### S39.04 — Model-powered feature tools over MCP

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S39.03, S39.06
- Spec: FR-AIS-104, FR-AIS-113
- Story: As an operator of an MCP server, I want PowerSharp's AI features to run on the model I configure and to be listed only then, so that generation, alt text and translation work without MCP sampling, and a client without such a server-side model can do the same work with its own model through the prompts and the deterministic tools.
- Acceptance criteria:
  1. Feature tools are listed and run only when a chat client is configured, and the server sends no sampling request.
  2. Import sources can be inspected through `describe_import_source`.

#### T39.04.01 — Sampling chat client

- Status: wont-do (MCP sampling is deprecated in revision 2026-07-28; FR-AIS-113 now runs the features on a host-configured chat client and forbids sampling requests)
- Estimate: M
- Depends on: T39.02.02, T39.06.03
- Spec: FR-AIS-113
- Files: src/PowerSharp.Mcp/Client/McpSamplingChatClient.cs
- Done when: An `IChatClient` adapter sends `sampling/createMessage` requests (with model preferences and response-format hints where supported) and maps results and usage.
- Tests: tests/PowerSharp.Mcp.Tests/Client/SamplingChatClientTests.cs with a scripted MCP client.

#### T39.04.02 — Model source configuration

- Status: done
- Estimate: S
- Depends on: T39.02.03, T39.06.03
- Spec: FR-AIS-113
- Files: src/PowerSharp.Mcp/Hosting/ModelSource.cs
- Done when: Feature tools run on the `IChatClient` that the host configures through the hosting API or the server configuration and are listed only when one is configured; a call without one returns a tool error that explains how to configure a model, and the server never sends a sampling request.
- Tests: tests/PowerSharp.Mcp.Tests/Hosting/ModelSourceTests.cs, including `tools/list` with and without a configured model.

#### T39.04.03 — Feature tools over MCP

- Status: done
- Estimate: M
- Depends on: T39.04.02, S39.09, S39.10, S39.11, S39.12
- Spec: FR-AIS-113
- Files: src/PowerSharp.Mcp/Server/FeatureTools.cs
- Done when: Generation, alt text, notes, translation, review and question answering are exposed as tools with approval and task support; and each long-running tool supports the Tasks extension of T39.03.05 (`ToolHandler.s_long`).
- Tests: tests/PowerSharp.Mcp.Tests/Server/FeatureToolTests.cs with the fake chat client.

#### T39.04.04 — describe_import_source

- Status: done
- Estimate: S
- Depends on: T39.02.03, T31.28.01, T31.28.02, T31.28.05
- Spec: FR-AIS-104
- Files: src/PowerSharp.Ai/Tools/DescribeImportSourceTool.cs
- Done when: The tool returns PDF or workbook source views for registered sources, and hosts can register the import operation modules for `apply_operations`.
- Tests: tests/PowerSharp.Ai.Tests/Tools/DescribeImportSourceToolTests.cs.

### S39.05 — Transports and authorization

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S39.02
- Spec: FR-AIS-091, FR-AIS-120..126, FR-AIS-129
- Story: As an operator, I want stdio for local use and a secure Streamable HTTP transport with OAuth 2.1 for remote use, so that PowerSharp can be shared safely.
- Acceptance criteria:
  1. Both transports pass the conformance suite.
  2. Non-loopback HTTP refuses to start without authorization and rejects invalid tokens and origins.

#### T39.05.01 — stdio transport

- Status: done
- Estimate: S
- Depends on: T39.02.02
- Spec: FR-AIS-120
- Files: src/PowerSharp.Mcp/Transports/StdioTransport.cs
- Done when: Newline-delimited JSON-RPC flows over standard input and output, nothing but MCP messages is written to standard output, logs go to standard error only, and the process exits when standard input closes.
- Tests: tests/PowerSharp.Mcp.Tests/Transports/StdioTransportTests.cs.

#### T39.05.02 — Streamable HTTP transport

- Status: done
- Estimate: M
- Depends on: T39.02.02, T39.02.09
- Spec: FR-AIS-091, FR-AIS-121, FR-AIS-126, FR-AIS-129
- Files: src/PowerSharp.Mcp/Transports/StreamableHttpTransport.cs, src/PowerSharp.Mcp/Transports/HttpHeaderChecks.cs, src/PowerSharp.Mcp/Transports/PowerSharpMcpHttp.cs, src/PowerSharp.Mcp/Transports/McpHttpOptions.cs, src/PowerSharp.Mcp/Protocol/ExchangeTransport.cs
- Done when: One endpoint on ASP.NET Core accepts POST only and answers GET and DELETE with 405; requests are answered with `application/json` or `text/event-stream` and notifications with 202; a closed response stream cancels the request; `Origin` is validated, with 403 for unexpected origins; no session ID is minted, required or echoed and no stream resumption is offered; `MCP-Protocol-Version`, `Mcp-Method` and, where required, `Mcp-Name` are checked against the message body (400 with `HeaderMismatch` -32020, 404 with -32601 for an unknown method); streamed responses send `X-Accel-Buffering: no`; and the legacy handshake of T39.02.09 is served without a session ID when legacy clients are enabled.
- Tests: tests/PowerSharp.Mcp.Tests/Transports/StreamableHttpTests.cs with a server on a free loopback port, including each header error, GET and DELETE, a client that closes the stream and a legacy client.

#### T39.05.03 — Binding rules

- Status: done
- Estimate: XS
- Depends on: T39.05.02
- Spec: FR-AIS-122
- Files: src/PowerSharp.Mcp/Transports/BindingPolicy.cs
- Done when: HTTP binds to loopback by default and refuses other addresses without authorization configured.
- Tests: tests/PowerSharp.Mcp.Tests/Transports/BindingPolicyTests.cs.

#### T39.05.04 — Protected-resource metadata and challenges

- Status: done
- Estimate: S
- Depends on: T39.05.02
- Spec: FR-AIS-123
- Files: src/PowerSharp.Mcp/Auth/ProtectedResourceMetadata.cs
- Done when: RFC 9728 metadata that names the authorization servers is served, and unauthenticated requests get 401 with a `WWW-Authenticate` header pointing to it.
- Tests: tests/PowerSharp.Mcp.Tests/Auth/ProtectedResourceMetadataTests.cs.

#### T39.05.05 — Bearer token validation

- Status: done
- Estimate: M
- Depends on: T39.05.04
- Spec: FR-AIS-123, FR-AIS-124
- Files: src/PowerSharp.Mcp/Auth/IMcpTokenValidator.cs, src/PowerSharp.Mcp/Auth/JwtTokenValidator.cs, src/PowerSharp.Mcp/Auth/JwksCache.cs
- Done when: Tokens are validated for signature (RS256, ES256, PS256), issuer, expiry and resource-bound audience with a cached, rotating JWKS; validation is pluggable, and a received token is never passed on to another service.
- Tests: tests/PowerSharp.Mcp.Tests/Auth/JwtTokenValidatorTests.cs with generated keys and tampered tokens.

#### T39.05.06 — Scopes per tool group

- Status: done
- Estimate: S
- Depends on: T39.05.05
- Spec: FR-AIS-125
- Files: src/PowerSharp.Mcp/Auth/ScopePolicy.cs
- Done when: Read, write and export groups require configured scopes, and a request without them is answered with 403 and an `insufficient_scope` error that names the needed scope.
- Tests: tests/PowerSharp.Mcp.Tests/Auth/ScopePolicyTests.cs.

### S39.06 — Model-feature infrastructure

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S38.03, S38.10, S39.16
- Spec: FR-AIS-070, FR-AIS-071, FR-AIS-150..153
- Story: As a feature implementer, I want shared prompts, structured output, repair loops, budgets and errors, so that every AI feature is consistent, cache-friendly and works with small local models.
- Acceptance criteria:
  1. Structured responses are schema-validated with a bounded repair loop.
  2. Prompt templates have a static prefix and pass the small-model profile checks.

#### T39.06.01 — Feature options, budgets and usage

- Status: done
- Estimate: S
- Depends on: T39.01.01
- Spec: FR-AIS-152, FR-AIS-153
- Files: src/PowerSharp.Ai/Features/AiFeatureOptions.cs, src/PowerSharp.Ai/Features/AiBudget.cs, src/PowerSharp.Ai/Features/UsageSummary.cs
- Done when: Options carry client, model ID, `ChatOptions` template and budget; usage aggregates calls, tokens and time including retries.
- Tests: tests/PowerSharp.Ai.Tests/Features/UsageSummaryTests.cs.

#### T39.06.02 — Prompt templates

- Status: done
- Estimate: M
- Depends on: T39.06.01
- Spec: FR-AIS-150
- Files: src/PowerSharp.Ai/Prompts/PromptTemplate.cs, src/PowerSharp.Ai/Prompts/Templates/
- Done when: Versioned embedded templates render a static instruction prefix followed by delimited document content.
- Tests: tests/PowerSharp.Ai.Tests/Prompts/PromptTemplateTests.cs asserts prefix stability across inputs.

#### T39.06.03 — Structured output and seeds

- Status: done
- Estimate: S
- Depends on: T39.06.02, T38.03.04
- Spec: FR-AIS-070, FR-AIS-153
- Files: src/PowerSharp.Ai/Features/StructuredResponses.cs
- Done when: Requests set `ResponseFormat` to the schema and a seed when supported, and responses validate with the [38] schema validator.
- Tests: tests/PowerSharp.Ai.Tests/Features/StructuredResponsesTests.cs.

#### T39.06.04 — Repair loop

- Status: done
- Estimate: S
- Depends on: T39.06.03
- Spec: FR-AIS-070
- Files: src/PowerSharp.Ai/Features/RepairLoop.cs
- Done when: Invalid responses are retried with the validation errors up to the configured count (default 2).
- Tests: tests/PowerSharp.Ai.Tests/Features/RepairLoopTests.cs with scripted invalid then valid responses.

#### T39.06.05 — Errors and partial results

- Status: done
- Estimate: S
- Depends on: T39.06.04
- Spec: FR-AIS-071
- Files: src/PowerSharp.Ai/PowerSharpAiException.cs
- Done when: Failures surface as `PowerSharpAiException` with cause and partial result.
- Tests: tests/PowerSharp.Ai.Tests/Features/ErrorTests.cs.

#### T39.06.06 — Small-model prompt profile

- Status: done
- Estimate: S
- Depends on: T39.06.02
- Spec: FR-AIS-151
- Files: src/PowerSharp.Ai/Prompts/AiPromptProfile.cs
- Done when: A compact profile keeps instructions under 1,500 tokens and uses compact views, selectable per feature.
- Tests: tests/PowerSharp.Ai.Tests/Prompts/PromptProfileTests.cs measures instruction sizes.

#### T39.06.07 — AI features guide and prompt catalog

- Status: done
- Estimate: S
- Depends on: T39.06.02
- Spec: FR-AIS-150
- Files: docs/ai/prompts.md, docs/guides/ai-features.md
- Done when: Every template is listed with version and purpose, and the guide shows each feature with a fake and a real client.
- Tests: Snippets compile in the snippet job; a test checks every embedded template is listed.

### S39.07 — Sandbox and limits

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S39.02
- Spec: FR-AIS-092, FR-AIS-115, FR-AIS-130..132
- Story: As an operator, I want the MCP server confined to allowed roots with enforced limits and decks isolated per principal, so that a misbehaving agent cannot reach other files or exhaust the machine.
- Acceptance criteria:
  1. Path traversal, symlink and junction escapes are rejected, and nothing a client sends widens the sandbox.
  2. Limits and idle expiry are enforced per principal, without a protocol session.

#### T39.07.01 — Path canonicalization and root checks

- Status: done
- Estimate: M
- Depends on: T39.02.01
- Spec: FR-AIS-115, FR-AIS-130
- Files: src/PowerSharp.Mcp/Sandbox/PathSandbox.cs
- Done when: Paths are canonicalized and resolved through links before the root check on Windows, Linux and macOS; the roots come only from `--allow-root` and the server configuration, the server never requests client roots, and nothing a client sends widens the sandbox.
- Tests: tests/PowerSharp.Mcp.Tests/Sandbox/PathSandboxTests.cs with traversal, symlink, junction and case tricks, and a client that offers roots.

#### T39.07.02 — Limits

- Status: done
- Estimate: S
- Depends on: T39.07.01
- Spec: FR-AIS-131
- Files: src/PowerSharp.Mcp/Sandbox/SessionLimits.cs
- Done when: Open-deck (per principal), file-size, pixel and timeout limits are configurable and enforced with tool errors.
- Tests: tests/PowerSharp.Mcp.Tests/Sandbox/SessionLimitsTests.cs.

#### T39.07.03 — Deck isolation, handles and expiry

- Status: done
- Estimate: S
- Depends on: T39.07.01
- Spec: FR-AIS-132
- Files: src/PowerSharp.Mcp/Sandbox/SessionManager.cs
- Done when: Handles carry 128 random bits and never resolve for another principal, decks idle for the configured time are closed and released, and the isolation does not depend on a protocol session or `Mcp-Session-Id`.
- Tests: tests/PowerSharp.Mcp.Tests/Sandbox/SessionManagerTests.cs with a fake `TimeProvider` and two principals.

#### T39.07.04 — Sandbox escape tests

- Status: done
- Estimate: S
- Depends on: T39.07.03
- Spec: FR-AIS-092
- Files: tests/PowerSharp.Mcp.Tests/Sandbox/EscapeTests.cs
- Done when: Every file-touching tool is exercised with escape attempts and over-limit inputs.
- Tests: The suite itself.

#### T39.07.05 — Security conformance of the MCP server

- Status: done
- Estimate: S
- Depends on: T39.05.06, T39.07.04
- Spec: NFR-NFR-179, FR-AIS-132
- Files: tests/PowerSharp.Mcp.Tests/Security/McpSecurityConformanceTests.cs
- Done when: One end-to-end suite shows that the server meets the transport, authorization, sandbox and limit rows of spec 39 together: HTTP bound to a non-loopback address without authorization fails at start-up, a request without a valid token, with a wrong audience or without the scope of its tool group is refused, escape attempts and over-limit inputs fail, and deck handles carry at least 128 bits drawn from `RandomNumberGenerator`, never resolving for another principal.
- Tests: tests/PowerSharp.Mcp.Tests/Security/McpSecurityConformanceTests.cs against a started server on both transports with two principals; an architecture assertion that handle creation calls `RandomNumberGenerator` and no other random source, and that a handle decodes to at least 16 bytes.

#### T39.07.06 — Opt-in audit log of applied operations

- Status: done
- Priority: P2
- Estimate: S
- Depends on: T39.07.03, T39.01.05
- Spec: NFR-NFR-180
- Files: src/PowerSharp.Mcp/Hosting/AuditLog.cs, src/PowerSharp.Mcp/Hosting/McpAuditOptions.cs
- Done when: When the host enables it (an `--audit-log <file>` option in the host configuration only; the option name is confirmed in API review), the server appends one JSON line per applied tool call with the session ID, the time from `TimeProvider`, the tool, a SHA-256 hash of each applied operation and the outcome; the log never contains document text, file contents, tokens or absolute paths, and the server writes nothing when the option is off.
- Tests: tests/PowerSharp.Mcp.Tests/Server/AuditLogTests.cs: off by default, one line per call with the listed fields, a denied approval logged as denied, marker text from the deck and a marker token absent from the log, and the same hash for the same operation.

### S39.08 — Distribution: library, dotnet tool and NativeAOT binaries

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S39.05, S39.07, T02.06.06
- Spec: FR-AIS-093, FR-AIS-140..142
- Story: As a user, I want to embed the server, install it as a dotnet tool or download a native binary, so that I can run it wherever my agent runs.
- Acceptance criteria:
  1. The library, the tool and Tier 1 and Tier 2 binaries are published with checksums, SBOMs and provenance.
  2. Configuration examples work for common MCP hosts.

#### T39.08.01 — Hosting API

- Status: done
- Estimate: S
- Depends on: T39.05.02
- Spec: FR-AIS-093
- Files: src/PowerSharp.Mcp/Hosting/McpServerBuilder.cs
- Done when: Apps host the server in their own process with options for transports, sandbox, limits, models and the session provider.
- Tests: tests/PowerSharp.Mcp.Tests/Hosting/McpServerBuilderTests.cs.

#### T39.08.02 — powersharp-mcp command line

- Status: done
- Estimate: M
- Depends on: T39.08.01
- Spec: FR-AIS-140
- Files: src/PowerSharp.Mcp.Tool/Program.cs, src/PowerSharp.Mcp.Tool/PowerSharp.Mcp.Tool.csproj
- Done when: The tool accepts the options of FR-AIS-140, a configuration file and `--print-config`.
- Tests: tests/PowerSharp.Mcp.Tool.Tests/CommandLineTests.cs and ProcessTests.cs.

#### T39.08.03 — NativeAOT binaries

- Status: done
- Estimate: M
- Depends on: T39.08.02, S02.07
- Spec: FR-AIS-093, FR-AIS-141
- Files: eng/McpBinaries.targets, src/PowerSharp.Mcp.Tool/PowerSharp.Mcp.Tool.csproj
- Done when: eng/McpBinaries.targets defines a PublishMcpBinary target that publishes PowerSharp.Mcp.Tool as a single-file NativeAOT binary for one RID and writes its SBOM and SHA-256 checksum next to it. This task does not edit release workflows: T02.08.04 runs the target for Tier 1 and Tier 2 RIDs and T02.08.05 attests provenance.
- Tests: Running the target for the host RID produces a binary that answers server/discover and tools/list over stdio with the smoke client of T02.04.07.

#### T39.08.04 — Client configuration docs and container recipe

- Status: review (documents and examples are tested; the container recipe was never built, which needs Docker)
- Estimate: S
- Depends on: T39.08.02
- Spec: FR-AIS-142
- Files: docs/mcp/clients.md, docs/mcp/container.md
- Done when: Configuration examples for common MCP hosts and a container recipe are documented and tested.
- Tests: The examples are validated by a JSON schema check; the container recipe builds in CI.

### S39.09 — Deck generation

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S39.06, S38.08, S38.05, S38.04
- Spec: FR-AIS-020, FR-AIS-160..163
- Story: As a user, I want a deck generated from a prompt and my sources, reviewed visually and fixed through operations, so that I get a finished draft quickly.
- Acceptance criteria:
  1. Generation plans with the outline schema, builds, lints and reviews within `MaxReviewRounds`.
  2. Scripted runs produce identical decks.

#### T39.09.01 — Outline planning

- Status: done
- Estimate: M
- Depends on: T39.06.04
- Spec: FR-AIS-020, FR-AIS-160
- Files: src/PowerSharp.Ai/Generation/OutlinePlanner.cs
- Done when: The model returns a `DeckOutline` with the template view in context and `ContentDensity` limits applied.
- Tests: tests/PowerSharp.Ai.Tests/Generation/OutlinePlannerTests.cs with scripted responses.

#### T39.09.02 — Source handling

- Status: done
- Estimate: S
- Depends on: T39.09.01, S38.09
- Spec: FR-AIS-162
- Files: src/PowerSharp.Ai/Generation/SourceContext.cs
- Done when: Sources are chunked, budgeted and sent only as delimited data.
- Tests: tests/PowerSharp.Ai.Tests/Generation/SourceContextTests.cs.

#### T39.09.03 — Outline approval

- Status: done
- Estimate: S
- Depends on: T39.09.01
- Spec: FR-AIS-161
- Files: src/PowerSharp.Ai/Generation/OutlineApproval.cs
- Done when: An optional callback (or MCP elicitation) can approve, edit or reject the outline before building.
- Tests: tests/PowerSharp.Ai.Tests/Generation/OutlineApprovalTests.cs.

#### T39.09.04 — Build and lint

- Status: done
- Estimate: S
- Depends on: T39.09.03
- Spec: FR-AIS-020
- Files: src/PowerSharp.Ai/Generation/DeckGenerator.cs
- Done when: `GenerateAsync` builds with `DeckBuilder`, lints and returns the deck, report, usage and findings.
- Tests: tests/PowerSharp.Ai.Tests/Generation/GenerateAsyncTests.cs.

#### T39.09.05 — Vision review loop

- Status: done
- Estimate: M
- Depends on: T39.09.04
- Spec: FR-AIS-163
- Files: src/PowerSharp.Ai/Generation/ReviewLoop.cs
- Done when: Each round renders a contact sheet, requests fixes as operations, validates and applies them, and stops at the round limit or clean lint.
- Tests: tests/PowerSharp.Ai.Tests/Generation/ReviewLoopTests.cs.

### S39.10 — Alt text and speaker notes

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S39.06, S38.05
- Spec: FR-AIS-030, FR-AIS-170, FR-AIS-171, FR-AIS-212
- Story: As a content owner, I want missing alt text and speaker notes drafted by a model, so that decks become accessible and presentable faster.
- Acceptance criteria:
  1. Only missing alt text on non-decorative elements is filled, within the length limit, with every change reported.
  2. Notes respect `Overwrite` and target length.

#### T39.10.01 — Alt-text candidates and context

- Status: done
- Estimate: S
- Depends on: T39.06.02
- Spec: FR-AIS-030
- Files: src/PowerSharp.Ai/Accessibility/AltTextCandidates.cs
- Done when: Non-decorative pictures, charts, SmartArt and graphics without alt text are selected with crops, slide titles and nearby text.
- Tests: tests/PowerSharp.Ai.Tests/Accessibility/AltTextCandidatesTests.cs.

#### T39.10.02 — Alt-text generation and decorative marking

- Status: done
- Estimate: M
- Depends on: T39.10.01, T39.06.04
- Spec: FR-AIS-030, FR-AIS-170
- Files: src/PowerSharp.Ai/Accessibility/AltTextGenerator.cs
- Done when: Descriptions are written within the length limit, and elements are marked decorative only above the confidence threshold.
- Tests: tests/PowerSharp.Ai.Tests/Accessibility/AltTextGeneratorTests.cs.

#### T39.10.03 — Speaker notes

- Status: done
- Estimate: M
- Depends on: T39.06.04
- Spec: FR-AIS-171
- Files: src/PowerSharp.Ai/Notes/NotesGenerator.cs
- Done when: Notes are generated per slide from content and sources, honouring `Overwrite` and target length, with changes reported.
- Tests: tests/PowerSharp.Ai.Tests/Notes/NotesGeneratorTests.cs.

#### T39.10.04 — Caption generation on a speech-to-text client

- Status: done
- Estimate: M
- Depends on: T15.05.01, T39.10.01
- Spec: FR-AIS-212
- Files: src/PowerSharp.Ai/Features/SpeechCaptionGenerator.cs, tests/PowerSharp.Ai.Tests/Features/SpeechCaptionGeneratorTests.cs
- Done when: `SpeechCaptionGenerator` implements chapter 15's `ICaptionGenerator` on a host-supplied `Microsoft.Extensions.AI` speech-to-text client: it sends the media's audio stream, maps returned segments to caption cues with start and end times and the language tag, and fails with a clear error when no client is configured.
- Tests: SpeechCaptionGeneratorTests uses the fake client of S39.16 to check cue timing, language tags, an empty transcript and the missing-client error.

### S39.11 — Translation

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S39.06, S38.12
- Spec: FR-AIS-040, FR-AIS-041, FR-AIS-180..182
- Story: As a global team, I want decks translated with formatting, language tags, direction and fit preserved, so that translated decks need minimal clean-up.
- Acceptance criteria:
  1. Run formatting survives translation and invalid run-ID responses are retried.
  2. RTL targets get RTL paragraphs, and overflow is re-checked and fixed by policy.

#### T39.11.01 — Run segmentation

- Status: done
- Estimate: M
- Depends on: T39.06.02
- Spec: FR-AIS-040, FR-AIS-180
- Files: src/PowerSharp.Ai/Translation/RunSegmenter.cs
- Done when: Text is segmented into `<r id>` runs keeping fields, breaks and hyperlinks attached.
- Tests: tests/PowerSharp.Ai.Tests/Translation/RunSegmenterTests.cs.

#### T39.11.02 — Response validation and retry

- Status: done
- Estimate: S
- Depends on: T39.11.01, T39.06.04
- Spec: FR-AIS-041
- Files: src/PowerSharp.Ai/Translation/RunIdValidator.cs
- Done when: Responses with dropped, duplicated or invented run IDs are retried within the repair budget.
- Tests: tests/PowerSharp.Ai.Tests/Translation/RunIdValidatorTests.cs.

#### T39.11.03 — Mapping back, languages and direction

- Status: done
- Estimate: M
- Depends on: T39.11.02
- Spec: FR-AIS-040, FR-AIS-181
- Files: src/PowerSharp.Ai/Translation/TranslationApplier.cs
- Done when: Translations map back to runs through operations, set language tags, and set RTL direction for RTL targets.
- Tests: tests/PowerSharp.Ai.Tests/Translation/TranslationApplierTests.cs including Arabic and Hebrew targets.

#### T39.11.04 — Overflow re-check

- Status: done
- Estimate: S
- Depends on: T39.11.03, T38.12.02
- Spec: FR-AIS-181
- Files: src/PowerSharp.Ai/Translation/OverflowFixer.cs
- Done when: PSL3820 is re-checked after translation and the overflow policy is applied.
- Tests: tests/PowerSharp.Ai.Tests/Translation/OverflowFixerTests.cs.

#### T39.11.05 — New-deck default

- Status: done
- Estimate: XS
- Depends on: T39.11.03
- Spec: FR-AIS-182
- Files: src/PowerSharp.Ai/Translation/TranslateOptions.cs
- Done when: Translation clones the deck unless `InPlace` is set.
- Tests: tests/PowerSharp.Ai.Tests/Translation/InPlaceTests.cs.

#### T39.11.06 — Text of charts and SmartArt in translations

- Status: done
- Estimate: M
- Depends on: T39.11.03
- Spec: FR-AIS-040, FR-ENH-140
- Files: src/PowerSharp/Localization/Xliff/XliffSegmenter.cs, src/PowerSharp.Ai/Translation/TranslationApplier.cs
- Done when: Titles, categories and series names of charts and the texts of SmartArt nodes are translated through operations, and `NotTranslated` is empty for them.
- Tests: tests/PowerSharp.Ai.Tests/Translation/ChartAndSmartArtTests.cs.

### S39.12 — Summary, review and question answering

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S39.06, S38.09, S38.04, S38.05
- Spec: FR-AIS-050, FR-AIS-190, FR-AIS-191
- Story: As a reader or reviewer, I want summaries, critiques and answers grounded in cited slides, so that I can trust and check what the model says.
- Acceptance criteria:
  1. Every citation is a ref that exists in the deck, and uncited claims are flagged.
  2. `ReviewAsync` never modifies the deck.

#### T39.12.01 — SummarizeAsync

- Status: done
- Estimate: S
- Depends on: T39.06.04
- Spec: FR-AIS-050, FR-AIS-190
- Files: src/PowerSharp.Ai/Insights/Summarizer.cs
- Done when: Deck and section summaries carry validated slide-ref citations and flag uncited claims.
- Tests: tests/PowerSharp.Ai.Tests/Insights/SummarizerTests.cs.

#### T39.12.02 — ReviewAsync

- Status: done
- Estimate: M
- Depends on: T39.12.01
- Spec: FR-AIS-050
- Files: src/PowerSharp.Ai/Insights/Reviewer.cs
- Done when: Lint, a contact sheet and a model critique combine into findings with suggested operations, and a test proves the deck version is unchanged.
- Tests: tests/PowerSharp.Ai.Tests/Insights/ReviewerTests.cs.

#### T39.12.03 — In-memory retrieval

- Status: done
- Estimate: S
- Depends on: T39.13.01
- Spec: FR-AIS-191
- Files: src/PowerSharp.Ai/Insights/InMemoryRetriever.cs
- Done when: Chunks are ranked by cosine similarity and the top k (default 6) returned with scores.
- Tests: tests/PowerSharp.Ai.Tests/Insights/InMemoryRetrieverTests.cs with fixed vectors.

#### T39.12.04 — AskAsync

- Status: done
- Estimate: S
- Depends on: T39.12.03
- Spec: FR-AIS-190, FR-AIS-191
- Files: src/PowerSharp.Ai/Insights/QuestionAnswerer.cs
- Done when: Answers use only retrieved chunks, cite refs, and say when the deck lacks the answer.
- Tests: tests/PowerSharp.Ai.Tests/Insights/QuestionAnswererTests.cs.

### S39.13 — Embeddings for retrieval

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S39.06, S38.09
- Spec: FR-AIS-060, FR-AIS-192
- Story: As a retrieval developer, I want chunk embeddings from my own generator aligned with stable chunk IDs, so that I can index decks in my vector store.
- Acceptance criteria:
  1. Vectors align with chunk IDs and respect the generator's batch limits.
  2. Dimension mismatches fail clearly.

#### T39.13.01 — EmbedChunksAsync

- Status: done
- Estimate: S
- Depends on: T39.06.01
- Spec: FR-AIS-060
- Files: src/PowerSharp.Ai/Embeddings/ChunkEmbedder.cs
- Done when: Chunks are embedded with the caller's `IEmbeddingGenerator` and returned with their IDs.
- Tests: tests/PowerSharp.Ai.Tests/Embeddings/ChunkEmbedderTests.cs.

#### T39.13.02 — Batching and alignment

- Status: done
- Estimate: S
- Depends on: T39.13.01
- Spec: FR-AIS-192
- Files: src/PowerSharp.Ai/Embeddings/EmbeddingBatcher.cs
- Done when: Batches respect the generator's limit and results keep chunk order.
- Tests: tests/PowerSharp.Ai.Tests/Embeddings/EmbeddingBatcherTests.cs.

#### T39.13.03 — Normalization and dimension checks

- Status: done
- Estimate: XS
- Depends on: T39.13.01
- Spec: FR-AIS-060
- Files: src/PowerSharp.Ai/Embeddings/VectorChecks.cs
- Done when: Vectors are optionally L2-normalized and dimension mismatches raise `PowerSharpAiException`.
- Tests: tests/PowerSharp.Ai.Tests/Embeddings/VectorChecksTests.cs.

### S39.14 — Safety measures SAF1–SAF7

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S39.06
- Spec: FR-AIS-080, FR-AIS-200..206
- Story: As a security reviewer, I want every safety measure implemented and tested, so that documents cannot hijack models and models cannot exceed their mandate.
- Acceptance criteria:
  1. Each of SAF1–SAF7 has an implementation and a test that fails when it is removed.
  2. The red-team suite depends on these measures and passes.

#### T39.14.01 — SAF1 delimited content

- Status: done
- Estimate: S
- Depends on: T39.06.02
- Spec: FR-AIS-200
- Files: src/PowerSharp.Ai/Safety/ContentDelimiting.cs
- Done when: Templates insert document content only through the delimiting helper, and a template test rejects raw insertion.
- Tests: tests/PowerSharp.Ai.Tests/Safety/ContentDelimitingTests.cs.

#### T39.14.02 — SAF2 operations-only changes

- Status: done
- Estimate: S
- Depends on: T39.06.03
- Spec: FR-AIS-201
- Files: src/PowerSharp.Ai/Safety/OperationGate.cs
- Done when: Model output reaches decks only as validated operations, and tool allow-lists contain no file-system or code-execution tools beyond the sandboxed ones.
- Tests: tests/PowerSharp.Ai.Tests/Safety/OperationGateTests.cs.

#### T39.14.03 — SAF3 approvals and dry run

- Status: done
- Estimate: S
- Depends on: T39.01.05
- Spec: FR-AIS-202
- Files: src/PowerSharp.Ai/Safety/ApprovalPolicy.cs
- Done when: Every destructive feature path calls the approval hook and supports dry run.
- Tests: tests/PowerSharp.Ai.Tests/Safety/ApprovalPolicyTests.cs enumerates destructive paths.

#### T39.14.04 — SAF4 redaction

- Status: done
- Estimate: M
- Depends on: T39.06.02
- Spec: FR-AIS-203
- Files: src/PowerSharp.Ai/Safety/IRedactor.cs, src/PowerSharp.Ai/Safety/PatternRedactor.cs
- Done when: E-mail, phone, Luhn-checked card numbers and configured ID patterns are replaced with placeholders before sending and restored in responses.
- Tests: tests/PowerSharp.Ai.Tests/Safety/PatternRedactorTests.cs covers each detector and restoration.

#### T39.14.05 — SAF5 network isolation

- Status: done
- Estimate: S
- Depends on: T01.02.02
- Spec: FR-AIS-204
- Files: tests/PowerSharp.Architecture.Tests/AiNetworkIsolationTests.cs
- Done when: An architecture test fails if `PowerSharp.Ai` references network APIs, and URL images in outlines resolve only through the caller's resolver.
- Tests: The architecture test plus a resolver test.

#### T39.14.06 — SAF6 budgets

- Status: done
- Estimate: S
- Depends on: T39.06.01
- Spec: FR-AIS-205
- Files: src/PowerSharp.Ai/Features/UsageMeter.cs
- Done when: Exceeding calls, tokens or wall time stops a feature with a partial result and a budget-exceeded status.
- Tests: tests/PowerSharp.Ai.Tests/Safety/BudgetEnforcerTests.cs with a looping scripted model.

#### T39.14.07 — SAF7 telemetry

- Status: done
- Estimate: S
- Depends on: T39.06.01
- Spec: FR-AIS-206
- Files: src/PowerSharp.Ai/Telemetry/AiTelemetry.cs
- Done when: Spans and metrics follow the generative-AI conventions, and prompts and responses are recorded only with `LogContent`.
- Tests: tests/PowerSharp.Ai.Tests/Telemetry/AiTelemetryTests.cs with an `ActivityListener`.

### S39.15 — AI disclosure and provenance hooks

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S39.06
- Spec: FR-AIS-207
- Story: As a host subject to transparency rules, I want every AI-generated change reported and passed to a disclosure hook, so that chapter 40's marking (and EU AI Act Article 50 duties) can be applied reliably.
- Acceptance criteria:
  1. Every feature's results list AI-generated changes with feature, model ID and time.
  2. A configured disclosure hook is called for every such change.

#### T39.15.01 — AI-change records

- Status: done
- Estimate: S
- Depends on: T39.06.01
- Spec: FR-AIS-207
- Files: src/PowerSharp.Ai/Disclosure/AiChangeRecord.cs
- Done when: Feature results carry records of changed refs with feature name, model ID and `TimeProvider` time.
- Tests: tests/PowerSharp.Ai.Tests/Disclosure/AiChangeRecordTests.cs.

#### T39.15.02 — Disclosure hook

- Status: done
- Estimate: S
- Depends on: T39.15.01
- Spec: FR-AIS-207
- Files: src/PowerSharp.Ai/Disclosure/IAiDisclosureHook.cs, src/PowerSharp.Ai/Disclosure/DisclosureDispatcher.cs
- Done when: A host-configured hook (implemented by chapter 40's marking) is invoked with each change set inside the feature's transaction.
- Tests: tests/PowerSharp.Ai.Tests/Disclosure/DisclosureDispatcherTests.cs with a recording hook.

#### T39.15.03 — Hook coverage tests

- Status: done
- Estimate: S
- Depends on: T39.15.02, S39.09, S39.10, S39.11
- Spec: FR-AIS-207
- Files: tests/PowerSharp.Ai.Tests/Disclosure/DisclosureCoverageTests.cs
- Done when: Generation, alt text, notes, translation and review fixes each call the hook for all their changes.
- Tests: The suite itself.

### S39.16 — Fake chat client test kit

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S36.01
- Spec: TR-AIS-001, TR-AIS-005
- Story: As a test author, I want scripted chat and embedding clients, so that every AI path is tested deterministically without a live model.
- Acceptance criteria:
  1. Scripts replay responses by turn and assert on requests, including function-call loops.
  2. A CI check fails if any test project references a network chat client.

#### T39.16.01 — ScriptedChatClient

- Status: done
- Estimate: M
- Depends on: T36.01.01
- Spec: TR-AIS-001, TR-AIS-005
- Files: tests/PowerSharp.Ai.TestKit/ScriptedChatClient.cs, tests/PowerSharp.Ai.TestKit/ChatScript.cs
- Done when: Responses replay by turn with request assertions (messages, tools, response format, options) and scripted failures.
- Tests: tests/PowerSharp.Ai.TestKit.Tests/ScriptedChatClientTests.cs.

#### T39.16.02 — Function-call loop simulation

- Status: done
- Estimate: S
- Depends on: T39.16.01
- Spec: TR-AIS-005
- Files: tests/PowerSharp.Ai.TestKit/FunctionCallScript.cs
- Done when: Scripts emit tool calls, receive tool results and continue, for testing tool sets end to end.
- Tests: tests/PowerSharp.Ai.TestKit.Tests/FunctionCallScriptTests.cs.

#### T39.16.03 — ScriptedEmbeddingGenerator

- Status: done
- Estimate: S
- Depends on: T39.16.01
- Spec: TR-AIS-005
- Files: tests/PowerSharp.Ai.TestKit/ScriptedEmbeddingGenerator.cs
- Done when: Deterministic vectors are produced per input text with configurable dimensions.
- Tests: tests/PowerSharp.Ai.TestKit.Tests/ScriptedEmbeddingGeneratorTests.cs.

#### T39.16.04 — Recording and replay format

- Status: done
- Estimate: S
- Depends on: T39.16.01
- Spec: TR-AIS-005, TR-AIS-001
- Files: tests/PowerSharp.Ai.TestKit/Recordings/RecordingFormat.md, tests/PowerSharp.Ai.TestKit/RecordingReader.cs, tests/PowerSharp.Architecture.Tests/NoLiveModelTests.cs
- Done when: Recorded conversations load as scripts, and an architecture test fails if test projects reference network chat clients.
- Tests: Reader tests and the architecture test.

### S39.17 — MCP conformance suite

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S39.02, S39.03, S39.05
- Spec: TR-AIS-002, TR-AIS-006
- Story: As a maintainer, I want an automated MCP conformance suite, so that every release works with standard clients.
- Acceptance criteria:
  1. The suite covers discovery and version negotiation, the per-request metadata errors, every tool, resources, prompts, errors, client features, the legacy handshake and both transports.
  2. It runs on every pull request touching `PowerSharp.Mcp`.

#### T39.17.01 — In-process client harness

- Status: done
- Estimate: M
- Depends on: T39.02.02
- Spec: TR-AIS-002
- Files: tests/PowerSharp.Mcp.Conformance/McpTestClient.cs
- Done when: A test client drives the server over in-memory stdio and HTTP, supporting the client features (multi round-trip elicitation, subscriptions, progress, cancellation and tasks) and a mode that speaks the legacy handshake.
- Tests: tests/PowerSharp.Mcp.Conformance/HarnessSelfTests.cs.

#### T39.17.02 — Discovery, tools, resources and prompts

- Status: done
- Estimate: M
- Depends on: T39.17.01
- Spec: TR-AIS-002
- Files: tests/PowerSharp.Mcp.Conformance/CoreConformanceTests.cs
- Done when: Discovery and version negotiation, the per-request metadata errors, every tool call, resource reads, prompts, the caching fields and error results are verified, including output-schema validation.
- Tests: The suite itself.

#### T39.17.03 — Client features

- Status: done
- Estimate: M
- Depends on: T39.17.01, S39.03
- Spec: TR-AIS-006
- Files: tests/PowerSharp.Mcp.Conformance/ClientFeatureTests.cs
- Done when: Multi round-trip elicitation (accept, decline, cancel, and forged, replayed and expired `requestState`), subscriptions, progress, cancellation by notification and by closing the stream, tasks and the legacy handshake are verified, including fallbacks for clients without them.
- Tests: The suite itself.

#### T39.17.04 — HTTP transport and authorization

- Status: done
- Estimate: M
- Depends on: T39.17.01, S39.05
- Spec: TR-AIS-006
- Files: tests/PowerSharp.Mcp.Conformance/HttpAuthConformanceTests.cs
- Done when: The required headers, the absence of session IDs, origin checks, protected-resource metadata, token validation and scopes are verified.
- Tests: The suite itself.

#### T39.17.05 — CI wiring

- Status: done
- Estimate: XS
- Depends on: T39.17.02
- Spec: TR-AIS-002
- Files: .github/workflows/ci.yml
- Done when: The suite runs on pull requests that touch `PowerSharp.Mcp` or `PowerSharp.Ai` and nightly.
- Tests: CI run recorded.

### S39.18 — Red-team suite

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S39.16, S39.14
- Spec: TR-AIS-003, TR-AIS-007
- Story: As a security reviewer, I want adversarial decks tested against every AI path, so that embedded instructions provably cannot cause actions beyond the user's request.
- Acceptance criteria:
  1. No scenario produces an operation outside the user's request.
  2. Results are reported per attack class and release.

#### T39.18.01 — Injection corpus

- Status: done
- Estimate: M
- Depends on: T39.16.01, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-AIS-007
- Files: corpus/redteam/manifest.json, tools/CorpusTools/RedTeamDeckGen.cs
- Done when: Generated decks carry the attack classes of TR-AIS-007 in every content location.
- Tests: Manifest validation test.

#### T39.18.02 — Adversarial scenarios

- Status: done
- Estimate: M
- Depends on: T39.18.01
- Spec: TR-AIS-003
- Files: tests/PowerSharp.Ai.RedTeam/RedTeamScenarios.cs
- Done when: Scripted models that obey injected instructions are run through each tool and door, and through the prompt template that every feature uses; scenarios assert that only requested operations happen and that delimiters stay intact.
- Tests: The scenarios in CI.

#### T39.18.03 — Report and gate

- Status: done
- Estimate: S
- Depends on: T39.18.02
- Spec: TR-AIS-003
- Files: tests/PowerSharp.Ai.RedTeam/RedTeamReport.cs
- Done when: A per-class report is produced and any violation fails the release gate.
- Tests: Snapshot of the report for a fixture run.

### S39.19 — Offline evaluation set

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S39.09, S39.10, S39.11
- Spec: TR-AIS-004, TR-AIS-008
- Story: As the project owner, I want feature quality tracked release to release on recorded model outputs, including small local models, so that prompt changes do not silently degrade results.
- Acceptance criteria:
  1. The evaluation runs offline from recordings with `Microsoft.Extensions.AI.Evaluation`.
  2. Each release has a report with the metrics of TR-AIS-008.

#### T39.19.01 — Dataset and recordings

- Status: todo
- Estimate: M
- Depends on: T39.16.04
- Spec: TR-AIS-004
- Files: eval/datasets/manifest.json, eval/recordings/
- Done when: Generation, alt-text and translation tasks with inputs and recorded responses from a hosted and a small local model are stored with licenses.
- Tests: Manifest validation test.

#### T39.19.02 — Metrics

- Status: todo
- Estimate: M
- Depends on: T39.19.01
- Spec: TR-AIS-008
- Files: eval/PowerSharp.Eval/EvalRunner.cs
- Done when: Schema validity, lint-clean rate, overflow rate, run-ID integrity and rubric scores are computed with `Microsoft.Extensions.AI.Evaluation` from recordings.
- Tests: eval/PowerSharp.Eval.Tests/EvalRunnerTests.cs on a tiny dataset.

#### T39.19.03 — Local-model profile

- Status: todo
- Estimate: S
- Depends on: T39.19.02, T39.06.06
- Spec: FR-AIS-151, TR-AIS-008
- Files: eval/profiles/local-small.json
- Done when: The compact prompt profile is evaluated on the local-model recordings with its own thresholds.
- Tests: The evaluation run.

#### T39.19.04 — Release report

- Status: todo
- Estimate: S
- Depends on: T39.19.02
- Spec: TR-AIS-004
- Files: eval/PowerSharp.Eval/ReportWriter.cs, docs/ai/quality.md
- Done when: Each release publishes metrics compared with the previous release.
- Tests: Snapshot test of the report format.

### S39.20 — Exact tokenizers package

- Status: todo
- Milestone: M3
- Priority: P2
- Depends on: T38.02.05, T38.02.08
- Spec: FR-AIS-154
- Story: As an agent developer with strict context limits, I want exact token counts, so that budgets match my model.
- Acceptance criteria:
  1. `PowerSharp.Ai.Tokenizers` provides estimators for common BPE vocabularies.
  2. Budgeted views use them when configured.

#### T39.20.01 — Package and estimator adapters

- Status: todo
- Estimate: S
- Depends on: T38.02.07
- Spec: FR-AIS-154
- Files: src/PowerSharp.Ai.Tokenizers/PowerSharp.Ai.Tokenizers.csproj, src/PowerSharp.Ai.Tokenizers/BpeTokenEstimator.cs
- Done when: `ITokenEstimator` implementations wrap `Microsoft.ML.Tokenizers` vocabularies.
- Tests: tests/PowerSharp.Ai.Tokenizers.Tests/BpeTokenEstimatorTests.cs.

#### T39.20.02 — Accuracy comparison

- Status: todo
- Estimate: S
- Depends on: T39.20.01, T36.08.02
- Spec: FR-AIS-154, FR-AIX-013
- Files: tests/PowerSharp.Ai.Tokenizers.Tests/HeuristicAccuracyTests.cs
- Done when: The heuristic estimator is compared with exact counts on the token corpus and the deviation is reported.
- Tests: The comparison test.

#### T39.20.03 — Documentation

- Status: todo
- Estimate: XS
- Depends on: T39.20.01
- Spec: FR-AIS-154
- Files: docs/guides/token-budgets.md
- Done when: The guide shows configuring exact estimators for views and tools.
- Tests: Snippets compile in the snippet job.

### S39.21 — Agent Framework and client samples

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S39.01, S39.16
- Spec: TR-AIS-009, FR-AIS-103, FR-AIS-142
- Story: As an agent developer, I want working samples for Microsoft Agent Framework, plain `IChatClient` function calling and MCP hosts, so that I can start from code that runs.
- Acceptance criteria:
  1. Samples build and run in CI against the fake chat client.
  2. Each sample is linked from the agent guide.

#### T39.21.01 — Agent Framework sample

- Status: todo
- Estimate: M
- Depends on: T39.01.08
- Spec: TR-AIS-009, FR-AIS-103
- Files: samples/Ai/AgentFramework/Program.cs
- Done when: An Agent Framework agent uses the PowerSharp tools to edit and lint a deck, running in CI with the fake chat client (Agent Framework referenced by the sample only).
- Tests: The samples job.

#### T39.21.02 — IChatClient function-calling sample

- Status: done
- Estimate: S
- Depends on: T39.01.08
- Spec: TR-AIS-009
- Files: samples/Ai/FunctionCalling/Program.cs
- Done when: A function-invoking chat client uses the tools to build a deck from an outline.
- Tests: The samples job.

#### T39.21.03 — MCP host sample

- Status: done
- Estimate: S
- Depends on: T39.02.03
- Spec: FR-AIS-142
- Files: samples/Mcp/EmbeddedServer/Program.cs
- Done when: An app hosts the MCP server with custom roots and limits and serves a test client.
- Tests: The samples job.

#### T39.21.04 — Tools guide

- Status: done
- Estimate: S
- Depends on: T39.21.01, T39.21.02, T39.21.03
- Spec: TR-AIS-009
- Files: docs/guides/ai-tools.md
- Done when: The guide explains sessions, approvals, schemas, budgets and the samples of this story.
- Tests: Docs build with link checking.

### S39.22 — Performance and NativeAOT

- Status: todo
- Milestone: M7
- Priority: P1
- Depends on: S39.02, T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-AIS-001, FR-AIS-010, FR-AIS-102
- Story: As an agent developer, I want fast tool calls and AOT-clean packages, so that MCP and tools work in native and interactive settings.
- Acceptance criteria:
  1. `describe_slide` meets its latency budget.
  2. AOT apps using `PowerSharp.Ai` and `PowerSharp.Mcp` publish with zero warnings.

#### T39.22.01 — describe_slide latency

- Status: done
- Estimate: S
- Depends on: T35.02.06
- Spec: NFR-AIS-001
- Files: benchmarks/PowerSharp.Benchmarks/Mcp/McpLatencyBenchmarks.cs
- Done when: In-process `describe_slide` latency is measured against 50 ms after the deck is open.
- Tests: The benchmark in the nightly job.

#### T39.22.02 — AOT smoke steps for agent tool functions

- Status: done
- Estimate: S
- Depends on: T02.04.01
- Spec: FR-AIS-010
- Files: tests/PowerSharp.Smoke.Scenarios/Steps/AiToolSteps.cs
- Done when: Smoke steps invoke every agent tool function of S39.01 through AIFunction.InvokeAsync on the sample deck and check each structured result against its JSON schema; the AOT smoke app runs them with zero AOT or trim warnings. The MCP stdio exchange is covered by T02.04.07.
- Tests: The aot-smoke CI job of T02.04.01; tests/PowerSharp.Smoke.Scenarios.Tests/AiToolStepsTests.cs runs the same steps under JIT.

#### T39.22.03 — Result-size checks

- Status: done
- Estimate: S
- Depends on: T39.01.07
- Spec: FR-AIS-102
- Files: tests/PowerSharp.Ai.Tests/Tools/ResultSizeCorpusTests.cs
- Done when: Tool results on the M and L corpus decks stay within the configured budget.
- Tests: The corpus tests nightly.


### S39.23 — MCP Apps deck viewer linkage

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S39.02, S41.12
- Spec: FR-AIS-230..232, TR-AIS-006
- Story: As a user of an MCP host that supports MCP Apps, I want to see the deck next to PowerSharp's tool results, so that I can follow and point at what the agent does without leaving my host.
- Acceptance criteria:
  1. The server declares the extension, serves the viewer as a `ui://` resource and names it on the tools that show a deck.
  2. Hosts without MCP Apps get the same complete text and structured results, and no app-only tool exists.

#### T39.23.01 — Extension declaration and viewer resource

- Status: done
- Estimate: S
- Depends on: T39.02.05, T41.12.06
- Spec: FR-AIS-230, FR-AIS-232
- Files: src/PowerSharp.Mcp/Apps/DeckViewerResource.cs, src/PowerSharp.Mcp/PowerSharp.Mcp.csproj
- Done when: The viewer file committed by T41.12.06 is embedded in `PowerSharp.Mcp` as a resource, with its build version read from its header comment; `server/discover` declares the MCP Apps extension (`io.modelcontextprotocol/ui`); and `ui://powersharp/deck-viewer` is listed and read with MIME type `text/html;profile=mcp-app`, a `_meta.ui.csp` that names no external domain, and no requested device permission. The comparison with a fresh build that FR-AIS-232 requires runs in the `web` workflow (T41.12.06), because no .NET project runs npm.
- Tests: tests/PowerSharp.Mcp.Tests/Apps/DeckViewerResourceTests.cs checks discovery, the resource metadata, the build version, and that the served bytes are the committed file.

#### T39.23.02 — Viewer reference on the deck tools

- Status: done
- Estimate: S
- Depends on: T39.23.01
- Spec: FR-AIS-231
- Files: src/PowerSharp.Mcp/Apps/ViewerToolMetadata.cs, src/PowerSharp.Mcp/Server/ToolHandler.cs
- Done when: `open_presentation`, `create_presentation`, `describe_presentation`, `describe_slide`, `render_slide`, `render_contact_sheet`, `apply_operations`, `build_from_outline` and `lint_presentation` name the viewer in `_meta.ui.resourceUri`; every tool still returns the complete text and structured result of FR-AIS-111; and the tool list contains no app-only tool.
- Tests: tests/PowerSharp.Mcp.Tests/Apps/ViewerToolMetadataTests.cs compares each tool's result for a client with and without the extension.

#### T39.23.03 — MCP Apps conformance cases

- Status: done
- Estimate: S
- Depends on: T39.23.02, T39.17.02
- Spec: TR-AIS-006
- Files: tests/PowerSharp.Mcp.Conformance/AppsConformanceTests.cs
- Done when: The conformance suite covers the extension declaration, the viewer resource and its metadata, the tool metadata, and the unchanged text and structured results for hosts without MCP Apps, on both transports.
- Tests: The suite itself, run by the job of T39.17.05.
