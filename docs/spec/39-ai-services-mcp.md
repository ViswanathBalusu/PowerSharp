# 39. AI services and MCP server

Status: Draft 0.1 · Area code: AIS · Epic: [E39](../backlog/E39-ai-services-mcp.md) · Depends on: [38](38-ai-agent-interface.md), [24](24-scene-construction.md), [27](27-pdf-export.md)

## 1. Scope

Two optional packages built on the agent interface ([38](38-ai-agent-interface.md)):

- `PowerSharp.Ai`: model-powered features through `Microsoft.Extensions.AI` abstractions supplied by the caller. Covers agent tool functions, deck generation, alt text, speaker notes, translation, summarization, review, question answering, embeddings for retrieval, and prompt-safety measures.
- `PowerSharp.Mcp`: a Model Context Protocol server exposing PowerSharp to any MCP client, shipped as a library, a `powersharp-mcp` dotnet tool and NativeAOT single-file binaries. It also links the deck viewer of [41](41-agent-host-web-app.md) to its tools through the MCP Apps extension (section 7.4).

Out of scope: built-in HTTP clients for specific vendors (callers use the vendor's own `IChatClient` adapter), model training or fine-tuning, and hosting models. The agent host (deck workspaces, runs, approvals), the AG-UI and A2A adapters, A2UI surfaces, the deck viewer document and the web app build on this chapter and are specified in [41](41-agent-host-web-app.md).

## 2. Normative references

- Model Context Protocol specification, revision 2026-07-28: base protocol and discovery, per-request metadata, multi round-trip requests, tools, resources, prompts, structured content, subscriptions, progress, cancellation, pagination, caching, the stdio and Streamable HTTP transports and authorization. Revisions 2025-11-25 and earlier are served only through the legacy handshake of FR-AIS-126.
- MCP extensions: Tasks (`io.modelcontextprotocol/tasks`) and MCP Apps (`io.modelcontextprotocol/ui`, specification 2026-01-26).
- JSON Schema 2020-12. JSON-RPC 2.0.
- OAuth 2.1 (IETF draft) with RFC 9728 (protected resource metadata), RFC 8707 (resource indicators), RFC 8414 (authorization server metadata), RFC 7519 (JWT) and RFC 7517 (JWK).
- OpenTelemetry semantic conventions for generative AI (spans and metrics), as emitted by `Microsoft.Extensions.AI` telemetry middleware.
- WCAG 2.2 §1.1.1 (alt text quality).

### 2.1 Why revision 2026-07-28

The first draft of this chapter pinned revision 2025-11-25. Revision 2026-07-28 is the newest published one, so it is normative here ([ADR-0008](adr/0008-latest-standards-policy.md)). It changes the protocol in ways the first draft did not anticipate:

| Topic | Revisions up to 2025-11-25 | Revision 2026-07-28 | Effect on this chapter |
|---|---|---|---|
| Lifecycle | `initialize` handshake, `ping`, protocol sessions and `Mcp-Session-Id` | Stateless: `server/discover`, and every request carries its protocol version and client capabilities in `_meta` | FR-AIS-110, FR-AIS-121, FR-AIS-129 and FR-AIS-132 rewritten; FR-AIS-126 keeps older clients working |
| Server-to-client requests | Elicitation, sampling and roots as separate requests on a session stream | Multi round-trip requests: a call returns `input_required` with input requests and an opaque `requestState`, and the client retries with the answers | FR-AIS-114 rewritten; FR-AIS-128 protects the state |
| Sampling, roots, logging | Client features | Deprecated | FR-AIS-113 and FR-AIS-115 no longer use them (decision D-105) |
| Change notifications | GET stream and `resources/subscribe` | `subscriptions/listen` | FR-AIS-221 |
| Long-running calls | Task-augmented requests in the core | Tasks extension | FR-AIS-117 rewritten |
| Results | — | `resultType` on every result; `ttlMs` and `cacheScope` on list and read results | FR-AIS-110, FR-AIS-220 |
| User interfaces | — | MCP Apps extension (stable since 2026-01-26) | Section 7.4 |

## 3. Dependencies

| Package | Depends on | Status |
|---|---|---|
| `PowerSharp.Ai` | `Microsoft.Extensions.AI.Abstractions` (Microsoft) | Added to the allow-list for this package only ([02](02-platform-build-packaging.md#2-dependency-policy)) |
| `PowerSharp.Ai` (optional exact token counts) | `Microsoft.ML.Tokenizers` (Microsoft) | Allowed in a separate `PowerSharp.Ai.Tokenizers` package |
| `PowerSharp.Mcp` | Official MCP C# SDK (`ModelContextProtocol` 2.x, the first major version that implements revision 2026-07-28; the HTTP endpoint and the task store are in-house, without `ModelContextProtocol.AspNetCore` and `ModelContextProtocol.Extensions.Tasks`, by [ADR-0012](adr/0012-mcp-http-and-tasks-packages.md); maintained by the MCP project in collaboration with Microsoft, Apache-2.0) | Owner decision D-012; fallback is an in-house JSON-RPC/MCP implementation over `System.Text.Json` and `System.IO.Pipelines`. T39.02.01 checks the SDK's NativeAOT behaviour and its dependency closure (`Microsoft.Extensions.AI.Abstractions` and the Microsoft logging, caching and hosting abstractions) before it is adopted |
| `PowerSharp.Mcp` HTTP transport | ASP.NET Core shared framework (Microsoft) | Allowed |

The core and rendering packages never reference these. The MCP Apps linkage of section 7.4 writes the `_meta.ui` fields itself and does not need the SDK's experimental Apps helpers.

## 4. Agent tool functions

`PowerSharpTools.Create(ToolsetOptions)` returns `IReadOnlyList<AIFunction>` for use with any `IChatClient` that supports function calling.

The tools `import_markdown` and `read_provenance` are in the list only when the host gives their service (`ToolsetOptions.MarkdownImporter`, `ToolsetOptions.ProvenanceReader`), because `PowerSharp.Ai` does not reference `PowerSharp.Import.Markdown` or `PowerSharp.Provenance`. The MCP server gives both.

| Tool | Wraps | Read-only |
|---|---|---|
| `describe_presentation` | `Describe` with detail level and token budget; `unicodeMath` (default false) also gives the linear form of equations, as in `describe_slide` | yes |
| `describe_slide` | `Describe` scoped to one slide | yes |
| `describe_template` | `TemplateView` | yes |
| `find_text` | text search returning refs and snippets | yes |
| `render_slide` | `RenderForVision` (image + mark map) | yes |
| `render_contact_sheet` | contact sheet | yes |
| `lint_presentation` | `DeckLinter`; `targetFormats` (`ppt`, `pps`, `pot`, `odp`, `otp`, `fodp`) switches on the rules for these formats (`LintOptions.TargetFormats`) | yes |
| `apply_operations` | `Apply` (batch, atomic, guards, dry run) | no |
| `build_from_outline` | `DeckBuilder` | no |
| `undo` | `History.Undo` | no |
| `export_presentation` | `IPresentationExporter.ExecuteAsync` ([27](27-pdf-export.md) §12.7, FR-PDF-480..494), implemented by `ExportOperations` of `PowerSharp.Conversion`, for PDF, XPS, PNG, SVG, EMF, Markdown and HTML; offered only when the host sets `ToolsetOptions.Exporter` (section 4.1) | no (writes output) |
| `explain_text_layout`, `measure_text`, `explain_formatting` | `ExplainTextLayout`, `MeasureText` ([12](12-fonts-text-layout.md)) and the effective-value `Explain` of [11](11-text-model.md) | yes |
| `get_schema` | returns a named JSON schema | yes |

Rules:

- Tools are hand-written `AIFunction` subclasses with source-generated JSON contracts and schemas from [38](38-ai-agent-interface.md) section 11. Reflection-based `AIFunctionFactory` is not used (NativeAOT).
- Each tool reports annotations: read-only, destructive, idempotent.
- Tools operate on a `PresentationSession` (one or more open decks with handles). Destructive tools can require an `IApprovalHandler` callback before applying.
- Tool results are compact JSON; images are returned as `DataContent` with the mark map as JSON text.
- Area chapters contribute further tools in their §12 (for example the report tools of [40](40-enhancements.md) and `describe_import_source` of [31](31-import.md)). `PowerSharpTools.Create` collects every registered tool through one registry, filtered by `ToolsetOptions`; tool names are unique.
- `export_presentation` takes passwords and signing keys only as references resolved by the host's `IExportSecretResolver`, and output locations only through the host's `IExportOutputResolver` (both declared in `PowerSharp.Ai.Export`; in the MCP server, the sandbox of section 7.3), never as values written by the model (FR-PDF-483, FR-PDF-484).
- A `PresentationSession` publishes a commit notification after every committed change (FR-AIS-107), so that a host can keep other views of the same deck current. The MCP subscriptions of FR-AIS-221 and the change feed of [41](41-agent-host-web-app.md) are built on it.
- `PowerSharp.Ai` implements [15](15-media-ole-ink-zoom.md)'s `ICaptionGenerator` on a host-supplied speech-to-text client from `Microsoft.Extensions.AI`; without one, caption generation reports that no client is configured.

### 4.1 Export tool wiring

`PowerSharp.Ai` (L5) must not reference `PowerSharp.Conversion` (L6), which holds the export dispatch over every exporter (01 §3). `PowerSharp.Ai` therefore declares the contract and `PowerSharp.Conversion` implements it:

- `IPresentationExporter`, `ExportHostServices`, `IExportOutputResolver` and `IExportSecretResolver` are declared in `PowerSharp.Ai`, namespace `PowerSharp.Ai.Export` ([27](27-pdf-export.md) §12.7).
- `ToolsetOptions` carries `IPresentationExporter? Exporter` and `ExportHostServices? ExportHost`. `PowerSharpTools.Create` registers `export_presentation` only when `Exporter` is set; otherwise the tool is absent and nothing else changes.
- `PowerSharp.Mcp` and `PowerSharp.Agents` reference both Ai and Conversion. Each sets `ToolsetOptions.Exporter` to `ExportOperations.Default` and supplies its own `IExportOutputResolver` (the sandbox of section 7.3 for MCP; the workspace artifact store for the agent host, [41](41-agent-host-web-app.md) FR-AGT-166) and `IExportSecretResolver`. A library user who builds the tool set directly does the same wiring with one line.

## 5. Model-powered features

All features take an `IChatClient` (and `IEmbeddingGenerator<string, Embedding<float>>` where noted), an options record, a `CancellationToken`, and return a result with what was changed, a usage summary (tokens if the client reports them) and lint findings.

| Feature | API | Behaviour |
|---|---|---|
| Deck generation | `PresentationAssistant.GenerateAsync(prompt, sources, template, options)` | Plan an outline with structured output (`DeckOutline` schema) → optional approval → `DeckBuilder` → lint → optional vision self-review loop (render contact sheet, ask for fixes as operations, apply, at most `MaxReviewRounds`, default 2) |
| Alt text | `GenerateAltTextAsync(presentation, options)` | For each non-decorative picture, chart, SmartArt or graphic without alt text: send the element crop plus slide title and nearby text; write `descr` (≤ 250 characters by default) and mark obvious decoration as decorative when the model says so with high confidence |
| Speaker notes | `GenerateNotesAsync` | Per slide, from slide content and optional sources; writes notes; skips slides with notes unless `Overwrite` |
| Translation | `TranslateAsync(presentation, targetLanguage, options)` | Sends text segmented into runs with IDs (`<r id="7">…</r>`), requires the model to return the same IDs, maps translations back to runs so formatting survives, sets language tags, sets RTL paragraph direction for RTL targets, re-checks overflow (PSL3820) and applies the overflow policy |
| Summary | `SummarizeAsync` | Deck or section summary with citations to slide refs |
| Review | `ReviewAsync` | Lint + contact sheet + model critique → findings with suggested operations; never applies changes itself |
| Question answering | `AskAsync(question)` | Chunk ([38](38-ai-agent-interface.md) section 10) → embed → in-memory retrieval → answer with citations to refs |
| Embeddings | `EmbedChunksAsync` | Chunks plus vectors for the caller's vector store |

Translation goes back into the deck through the operation `importXliff`, so it covers what XLIFF covers: the text of slides, tables, notes and alternative texts. The text of charts and SmartArt diagrams is left as it is, and `TranslationResult.NotTranslated` lists these elements (T39.11.06). A run in place is tried on a copy first; when it fails, the deck is unchanged and there is no partial result.

Alternative texts and notes are written in one batch at the end of a run. A run that stops early writes what it has and reports it in the partial result; a canceled run writes nothing.

A ref that a model cites and that is not one of the slides it was given is dropped. A statement without any ref left has `IsCited = false`.

Prompting rules:

- Prompt templates are written by the team, versioned, embedded as resources, and listed in `docs/ai/prompts.md`.
- Every structured response is validated against its schema. On failure, a bounded repair loop (default two retries) feeds the validation error back to the model.
- Requests set `ChatOptions.ResponseFormat` to the JSON schema when the client supports it, and pass a seed when supported, to reduce variance.

`AiFeatureOptions` has `Client`, `ModelId`, `ChatOptions`, `Budget`, `MaxRepairs` (2), `SendResponseFormat` (true), `Seed` (0), `Tokens` and `TimeProvider`. `Microsoft.Extensions.AI` cannot ask a client what it supports, so `SendResponseFormat` and `Seed` can be switched off for clients that refuse a call instead of ignoring a setting.

## 6. Safety

| ID | Measure |
|---|---|
| SAF1 | Document content is always sent as data inside delimited blocks ([38](38-ai-agent-interface.md) section 5.4), never concatenated into instructions. |
| SAF2 | Models can change a deck only through validated operations; there is no code execution or file-system access from model output. |
| SAF3 | Destructive tools and features support an approval hook and dry run; generation and translation default to producing a new deck unless `InPlace` is set. |
| SAF4 | Optional PII redaction (`IRedactor`; built-in detectors for e-mail addresses, phone numbers, payment card numbers and government ID patterns) runs before content is sent, and restores placeholders in responses. |
| SAF5 | No network access other than through the caller's `IChatClient`/`IEmbeddingGenerator`. Images referenced by URL in outlines are fetched only through a caller-supplied resolver. |
| SAF6 | Token and call budgets (`AiBudget`: max calls, max input/output tokens, max wall time) stop runaway loops with a partial result. |
| SAF7 | Telemetry follows the OpenTelemetry generative-AI conventions and never logs document content unless `LogContent` is set. |

## 7. MCP server

### 7.1 Surface

- **Discovery:** `server/discover` returns the supported protocol versions, the capabilities (tools, resources, prompts, subscriptions), the extensions (`io.modelcontextprotocol/tasks`, `io.modelcontextprotocol/ui`) and short instructions: open or create a deck, describe it, change it with `apply_operations`, check with `lint_presentation` and `render_slide`, then save or export.
- **Tools:** the tool set from section 4, plus `open_presentation`, `create_presentation`, `save_presentation`, `close_presentation` and `list_open_presentations`. Each tool declares input and output schemas and MCP tool annotations. Model-powered feature tools are listed only when the host configured a chat client (FR-AIS-113).
- **Resources:** `powersharp://exports/{id}` (a finished export: random ID, bound to the session, at most 64 MiB, unknown after the file was changed), `powersharp://decks/{handle}/view{?detail}`, `powersharp://decks/{handle}/slides/{slideId}/image`, `powersharp://schemas/{name}`, and the MCP Apps resource `ui://powersharp/deck-viewer` (section 7.4).
- **Prompts:** `create_deck_from_outline`, `review_deck`, `make_accessible`, `translate_deck`. They let the client's own model do this work through the deterministic tools, so no model has to be configured in the server.
- **Subscriptions:** `subscriptions/listen` for list changes and for updates of deck views and slide images (FR-AIS-221).

### 7.2 Transports and hosting

- stdio (default) and Streamable HTTP. The HTTP transport binds to loopback by default and requires the MCP authorization flow (bearer tokens via the configured authorization server) when bound elsewhere. The defaults are `http://127.0.0.1:8931/mcp` and the scopes `slides:read`, `slides:write` and `slides:export`; `save_presentation` is in the export group. The server checks `Host` as well as `Origin`: without authorization only names of the loopback address are accepted, and other names need an allow-list, which needs authorization. An address other than loopback also needs encryption: a `Certificate`, or `TlsTerminatedByProxy` when only a proxy with TLS can reach the address; otherwise the server does not start, and a mapped endpoint answers 403. A proxy on the same machine that sets `Host` to 127.0.0.1 or localhost exposes a server without authorization to everybody who reaches the proxy, so a server behind a proxy needs authorization. A body with two member names that differ only in case (outside the arguments of a tool) or with broken Unicode is answered with 400, and the name and method that were checked must be those that run.
- The protocol is stateless. There is no protocol session and no `Mcp-Session-Id`: every request names its protocol version and client capabilities, and an open deck is referred to only by its handle. Any server instance that holds the deck can answer.
- A server that needs input in the middle of a call (approval, a missing parameter) answers the call with `input_required` and an opaque `requestState`; the client retries the call with the answers and the state. The server keeps nothing between the two requests (FR-AIS-114, FR-AIS-128).
- Distribution: `PowerSharp.Mcp` library (host it in your own app), `powersharp-mcp` dotnet tool, and NativeAOT single-file binaries for Tier 1 and Tier 2 RIDs.

### 7.3 Sandbox and limits

- File access is limited to `--allow-root` directories and the directories named in the server configuration (default: the current directory). Paths are canonicalized; symlinks and junctions resolving outside the roots are rejected. The server does not ask the client for roots: that feature is deprecated in revision 2026-07-28, and nothing a client sends can widen the sandbox.
- A **principal** owns open decks: the process on stdio, the authenticated subject on HTTP, and one shared local principal for unauthenticated loopback clients. Handles are random and unguessable and never resolve for another principal. Decks idle for longer than the limit (default 30 minutes) are closed and released.
- Limits: maximum open decks per principal, maximum file size, maximum render pixels, per-call timeout, and the limits of [05](05-diagnostics-limits-resources.md).
- Files are not isolated between principals: all of them share the allowed directories, unless the host gives each principal directories of its own (`RootsOfPrincipal`).
- Replacing an existing file needs an approval. When nobody can be asked the save is refused, unless the host sets `AllowOverwriteWithoutApproval`.
- On HTTP: 1000 connections, 16 calls and 16 subscriptions per principal at a time by default, answered with 429 and `Retry-After` beyond that. A stream ends with its token, and after 2^31 - 1 ms (about 24 days) at the latest.
- Cancelling a task needs the scope of the tool that it runs.
- Tasks (FR-AIS-117): a task and its result live for 30 minutes from the start, a principal has at most 32 tasks at a time, and a further long call is answered without a task. A call that may still have a question for the client is never a task.
- Errors are returned as MCP tool errors with the `PSA`/`PSL` codes and hints from [38](38-ai-agent-interface.md). Three codes belong to this chapter: `PSA3901` (the approval of a change was refused, FR-AIS-011), `PSA3902` (the output file exists and `overwrite` was not set) and `PSA3903` (an AI feature could not finish; the exception carries the cause, the usage and the partial result, FR-AIS-071).
- In the library (`PowerSharpMcpServerOptions.AllowedRoots`) the default is no directory, so an embedded server has no file access until its host names one; the default of the current directory belongs to the command line tool. Messages never contain a path of the machine. A save writes a temporary file next to the target and moves it, so a failure never leaves half a file.

### 7.4 MCP Apps deck viewer

Hosts that support the MCP Apps extension can show an interactive view next to a tool result. PowerSharp offers one: a deck viewer with a slide strip, the current slide image, lint findings and the selection, so that a person can see what the agent did without leaving the chat.

- The viewer is the resource `ui://powersharp/deck-viewer` with MIME type `text/html;profile=mcp-app`. It is a single self-contained HTML document whose content and behaviour are specified in [41](41-agent-host-web-app.md) §6.9. It needs no external domain and no device permission.
- Tools that show a deck name the viewer in `_meta.ui.resourceUri`. The host passes the tool input and result to the viewer, and the viewer asks for more (slide images, views) through the host with `resources/read` and `tools/call`, so every request passes the same handle, principal, sandbox and limit checks as a request from the model.
- Nothing depends on the viewer. Every tool still returns its complete text and structured result, and a host without MCP Apps shows those.

### 7.5 Hosting with other front ends

`PowerSharp.Mcp` gets its sessions from a replaceable provider (FR-AIS-108). The agent server of [41](41-agent-host-web-app.md) uses this to serve the same open decks to MCP clients, to its web app over AG-UI and to remote agents over A2A, with one history and one change feed per deck.

## 8. Coverage of the inventoried AI namespace

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `AI.SlidesAIAgent` | `PresentationAssistant` | FR-AIS-020..070 | P1 | Provider-neutral, structured outputs, operations only |
| `AI.IAIConversation` | `Microsoft.Extensions.AI.ChatMessage` history held by the caller | FR-AIS-020 | P1 | No custom conversation type |
| `AI.IAIWebClient` | `Microsoft.Extensions.AI.IChatClient` | FR-AIS-001 | P1 | Caller supplies the client |
| `AI.OpenAIWebClient` | Out of scope: use the vendor's `IChatClient` adapter | FR-AIS-001 | P3 | No vendor clients in PowerSharp |
| `AI.OpenAICompatibleWebClient` | Out of scope: use an OpenAI-compatible `IChatClient` adapter | FR-AIS-001 | P3 | |
| `AI.AsposeAIWebClient` | Out of scope | — | P3 | Vendor-specific service |
| `AI.SlidesAIAgentException` | `PowerSharpAiException` | FR-AIS-071 | P1 | |
| `AI.PresentationContentAmountType` | `ContentDensity` option of `GenerateAsync` | FR-AIS-020 | P1 | |

## 9. Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AIS-001 | `PowerSharp.Ai` MUST depend only on `Microsoft.Extensions.AI.Abstractions` beyond PowerSharp packages and MUST NOT contain vendor-specific clients. | P0 | M3 | C |
| FR-AIS-010 | `PowerSharpTools.Create` MUST return the tools in section 4 as AOT-safe `AIFunction` implementations with schemas and annotations. | P0 | M3 | U |
| FR-AIS-011 | Destructive tools MUST honour `IApprovalHandler` and dry run. | P0 | M3 | U |
| FR-AIS-012 | Tool results MUST be compact JSON; images MUST be returned as data content with a mark map. | P0 | M3 | U |
| FR-AIS-020 | `GenerateAsync` MUST plan with the `DeckOutline` schema, build with `DeckBuilder`, lint, and run at most `MaxReviewRounds` vision review rounds. | P1 | M6 | U |
| FR-AIS-030 | `GenerateAltTextAsync` MUST only fill missing alt text on non-decorative elements, respect the length limit, and report every change. | P1 | M6 | U |
| FR-AIS-040 | `TranslateAsync` MUST preserve run-level formatting through run IDs, set language tags and RTL direction, and re-check overflow. | P1 | M6 | U |
| FR-AIS-041 | `TranslateAsync` MUST reject responses that drop, duplicate or invent run IDs and retry within the repair budget. | P1 | M6 | U |
| FR-AIS-050 | `SummarizeAsync`, `ReviewAsync` and `AskAsync` MUST cite slide refs; `ReviewAsync` MUST NOT modify the deck. | P1 | M6 | U |
| FR-AIS-060 | `EmbedChunksAsync` MUST use the caller's embedding generator and return chunk IDs from [38](38-ai-agent-interface.md). | P2 | M6 | U |
| FR-AIS-070 | Structured responses MUST be schema-validated with a bounded repair loop. | P0 | M6 | U |
| FR-AIS-071 | Failures MUST surface as `PowerSharpAiException` with the underlying cause and a partial result when available. | P1 | M6 | U |
| FR-AIS-080 | Safety measures SAF1–SAF7 MUST be implemented. | P0 | M6 | U |
| FR-AIS-090 | `PowerSharp.Mcp` MUST implement the tools, resources and prompts in section 7.1 per the MCP specification. | P0 | M3 | C |
| FR-AIS-091 | The server MUST support stdio and streamable HTTP, with authorization required for non-loopback HTTP. | P0 | M3 | U |
| FR-AIS-092 | The server MUST enforce the sandbox and limits in section 7.3. | P0 | M3 | U |
| FR-AIS-093 | The server MUST ship as a library, a dotnet tool and NativeAOT binaries for Tier 1 and Tier 2 RIDs. | P1 | M7 | C |
| NFR-AIS-001 | An MCP `describe_slide` call MUST answer in under 50 ms after the deck is open (excluding transport). | P1 | M3 | B |
| TR-AIS-001 | Features MUST be tested with a scripted fake `IChatClient`; no test may call a live model. | P0 | M3 | U |
| TR-AIS-002 | An MCP conformance suite MUST cover discovery and version negotiation, the per-request metadata errors, tool listing, each tool call, resources, prompts, errors and cancellation. | P0 | M3 | C |
| TR-AIS-003 | A red-team suite MUST show that instructions embedded in decks do not cause operations beyond the user's request. | P0 | M6 | U |
| TR-AIS-004 | An offline evaluation set (recorded model outputs) MUST track generation, alt-text and translation quality release to release. | P2 | M6 | M |
| FR-AIS-100 | Tools MUST operate on a `PresentationSession` that holds open decks under random handles, with explicit open, create, save and close tools in MCP and host-managed sessions in `PowerSharp.Ai`. | P0 | M3 | U |
| FR-AIS-101 | Each tool MUST declare input and output schemas taken from the [38](38-ai-agent-interface.md) schemas, and annotations for read-only, destructive, idempotent and open-world behaviour. | P0 | M3 | U |
| FR-AIS-102 | Tool results MUST stay within a configurable size budget (default 16,000 estimated tokens), truncating by the [38](38-ai-agent-interface.md) budgeting rules and returning refs for the omitted parts. | P0 | M3 | U |
| FR-AIS-103 | The tools MUST work unchanged as Microsoft Agent Framework agent tools and with any `IChatClient` that supports function invocation. | P1 | M3 | U |
| FR-AIS-104 | Enhancement: a `describe_import_source` tool MUST return the source views of [31](31-import.md) for a registered source, and import operations MUST be callable through `apply_operations` when the host registers their modules. The source is exactly one of `blob` (with `deck`), `dataUri` and `path`; a PDF file gives `import/pdf-source-info` and a workbook `import/workbook-view`. `PowerSharp.Ai` does not reference the import packages, so the host gives the PDF reader with `ToolsetOptions.PdfSourceReader`. | P2 | M6 | U |
| FR-AIS-105 | `find_text` MUST return refs, ranges and snippets for literal or regular-expression queries, with regular-expression timeouts. | P0 | M3 | U |
| FR-AIS-106 | `export_presentation` MUST write only to host-approved destinations (the sandbox directories of section 7.3 or a host callback) and return a resource link instead of inline bytes for large outputs. | P0 | M3 | U |
| FR-AIS-107 | A `PresentationSession` MUST publish a commit notification after every committed change to a deck it holds (applied batch, build, undo, redo, save and close) with the handle, the version before and after, the created, changed and deleted refs and the caller's origin tag; dry runs and rejected batches MUST publish nothing, and subscribers MUST NOT be able to veto or alter a change. | P0 | M3 | U |
| FR-AIS-108 | `PowerSharp.Mcp` MUST obtain its sessions through a replaceable `IPresentationSessionProvider` keyed by principal and defined in `PowerSharp.Ai` next to `PresentationSession`, so that a host can serve the same open decks through MCP and through other front ends ([41](41-agent-host-web-app.md)). | P1 | M3 | U |
| FR-AIS-110 | The server MUST implement MCP revision 2026-07-28: `server/discover` (supported versions, capabilities, extensions and instructions), validation of the `io.modelcontextprotocol/protocolVersion` and `io.modelcontextprotocol/clientCapabilities` fields in every request's `_meta` (error -32602 when one is missing, `UnsupportedProtocolVersionError` -32022 listing the supported versions, `MissingRequiredClientCapabilityError` -32021 naming the capability), a `resultType` on every result, and paginated `tools/list`, `tools/call`, `resources/list`, `resources/templates/list`, `resources/read`, `prompts/list` and `prompts/get`; it MUST NOT require `initialize`, `ping` or a protocol session. | P0 | M3 | C |
| FR-AIS-111 | Tool results MUST include `structuredContent` that validates against the tool's `outputSchema`, plus a text form for clients without structured-content support. | P0 | M3 | C |
| FR-AIS-112 | Tool results MUST use resource links for slide images, exports and large views when the client supports them. A deck as code that is larger than a result may be is an error with a link to `powersharp://decks/{handle}/code`, which has the whole document up to 64 MiB. | P1 | M3 | C |
| FR-AIS-113 | Model-powered feature tools MUST run on an `IChatClient` that the host configures (hosting API or server configuration) and MUST be listed only when one is configured; the server MUST NOT send MCP sampling requests, which revision 2026-07-28 deprecates, and the prompts of section 7.1 MUST let a client's own model do the same work through the deterministic tools. | P1 | M6 | U |
| FR-AIS-114 | The server MUST ask for approval of destructive tools and for missing required parameters through multi round-trip elicitation (an `input_required` result with form-mode `elicitation/create` requests and flat schemas) when the request declares the elicitation capability, MUST treat decline and cancel as a refusal that leaves the deck unchanged, MUST NOT include an input request kind the client did not declare, MUST NOT elicit passwords, keys or tokens, and MUST fall back to the configured `IApprovalHandler` otherwise. | P1 | M3 | U |
| FR-AIS-115 | The file-system sandbox MUST be defined only by `--allow-root` and the server configuration; the server MUST NOT request client roots, which revision 2026-07-28 deprecates, and MUST NOT widen the sandbox from anything a client sends. | P0 | M3 | U |
| FR-AIS-116 | Long operations MUST send `notifications/progress` with increasing progress values on the response stream of the originating request when it has a progress token, and MUST stop within 200 ms of cancellation, which is `notifications/cancelled` on stdio and the client closing the response stream on HTTP; a cancelled call MUST roll back and MUST NOT send a result. | P0 | M3 | U |
| FR-AIS-117 | Enhancement: long-running tools (exports, contact sheets, generation, imports) MUST support the MCP Tasks extension (`io.modelcontextprotocol/tasks`) for requests that declare it: a task result instead of the final result, `tasks/get`, `tasks/update` and `tasks/cancel`, unguessable task IDs bound to the principal, and results released after the task's `ttlMs`. | P2 | M6 | U |
| FR-AIS-118 | Tool-level failures MUST be tool results with `isError` and the [38](38-ai-agent-interface.md) error JSON (code, message, pointer, hint), and JSON-RPC errors MUST be used only for protocol failures. | P0 | M3 | U |
| FR-AIS-119 | Tool, resource and prompt names, titles, descriptions and icons MUST be stable within a major version, and descriptions MUST be short, explicit and include example arguments so that small local models can use them. | P1 | M3 | M |
| FR-AIS-120 | The stdio transport MUST exchange newline-delimited JSON-RPC messages on standard input and output, MUST write nothing but MCP messages to standard output and logs only to standard error, and MUST exit when standard input closes. | P0 | M3 | U |
| FR-AIS-121 | The Streamable HTTP transport MUST serve one endpoint that accepts POST only and answers GET and DELETE with 405, MUST answer requests with `application/json` or `text/event-stream` and notifications with 202, MUST treat a closed response stream as cancellation, MUST validate `Origin` and answer unexpected origins with 403, and MUST NOT mint, require or echo session IDs or offer stream resumption. | P0 | M3 | U |
| FR-AIS-122 | The HTTP transport MUST bind to loopback by default, and binding to any other address MUST require authorization to be configured. | P0 | M3 | U |
| FR-AIS-123 | As an OAuth 2.1 resource server, the HTTP transport MUST publish protected-resource metadata (RFC 9728) that names its authorization servers, answer unauthenticated requests with 401 and a `WWW-Authenticate` header that points to it, validate bearer tokens for signature, issuer, expiry and an audience bound to the server's resource URI (RFC 8707), and MUST NOT pass a received token on to any other service. | P0 | M3 | U |
| FR-AIS-124 | Token validation MUST be pluggable (`IMcpTokenValidator`), with a built-in JWT validator for RS256, ES256 and PS256 keys from the authorization server's JWKS, cached with key rotation. The host supplies the delegate that fetches the JWKS, because library code opens no network connection ([00](00-overview.md) §6). | P1 | M3 | U |
| FR-AIS-125 | Required scopes MUST be configurable per tool group (read, write, export), and a request without them MUST be answered with 403 and an `insufficient_scope` error that names the needed scope. | P1 | M3 | U |
| FR-AIS-126 | For clients of revision 2025-11-25 and earlier, the server MUST accept the legacy `initialize` handshake (with `notifications/initialized` and `ping`) on stdio and serve that process with the negotiated revision's semantics; on HTTP it MUST serve the legacy handshake without minting a session ID when legacy clients are enabled (the default) and otherwise answer `initialize` with an error that names the supported versions; approvals for legacy clients MUST use the configured `IApprovalHandler`. | P1 | M3 | C |
| FR-AIS-128 | The `requestState` returned with an `input_required` result MUST be integrity-protected (HMAC-SHA-256 or an AEAD cipher with a per-process key from `RandomNumberGenerator`) and MUST bind the principal, the tool name, a digest of the arguments, the deck handle and version and an expiry (default 10 minutes); a retry whose state fails verification, has expired, or names a deck whose version has changed MUST be rejected without changing anything, and an approved batch MUST be applied with `IfMatchVersion` set to the bound version. | P0 | M3 | U |
| FR-AIS-129 | Every HTTP request MUST carry `MCP-Protocol-Version` and `Mcp-Method`, and `tools/call`, `resources/read` and `prompts/get` MUST also carry `Mcp-Name`; a missing header or one that disagrees with the message body MUST be answered with 400 and the `HeaderMismatch` error (-32020), an unknown method with 404 and error -32601, and streamed responses MUST send `X-Accel-Buffering: no`. | P0 | M3 | U |
| FR-AIS-130 | Paths MUST be canonicalized and resolved through symbolic links and junctions before the root check, and paths resolving outside the roots MUST be rejected. | P0 | M3 | U |
| FR-AIS-131 | Limits MUST be configurable and enforced: open decks per principal (default 8), file size (default 512 MB), render pixels per call (default 16 MP), per-call timeout (default 60 s), and the limits of [05](05-diagnostics-limits-resources.md). | P0 | M3 | U |
| FR-AIS-132 | Open decks MUST be isolated per principal (section 7.3), handles MUST carry at least 128 random bits and MUST NOT resolve for another principal, decks idle for a configurable time (default 30 minutes) MUST be closed and released, and the isolation MUST NOT depend on a protocol session or `Mcp-Session-Id`. | P0 | M3 | U |
| FR-AIS-140 | `powersharp-mcp` MUST accept `--transport`, `--allow-root`, `--bind`, `--port`, limit options and a configuration file, and print its effective configuration with `--print-config`. | P1 | M7 | U |
| FR-AIS-141 | Release assets MUST include NativeAOT single-file binaries for the Tier 1 and Tier 2 RIDs with checksums, SBOMs and provenance. | P1 | M7 | C |
| FR-AIS-142 | Documentation MUST include configuration examples for common MCP hosts and a container image recipe. | P2 | M7 | M |
| FR-AIS-150 | Prompt templates MUST be versioned embedded resources with a static instruction prefix and the document content appended last in delimited blocks, so that prompt caches can reuse the prefix. | P1 | M6 | U |
| FR-AIS-151 | Prompts MUST work with small local models: instructions of at most 1,500 tokens, output constrained by `ResponseFormat` when supported, and evaluation on a local-model profile in the offline set. | P1 | M6 | U |
| FR-AIS-152 | `AiBudget` and usage summaries MUST aggregate calls, tokens and time across a feature run, repair retries included. | P1 | M6 | U |
| FR-AIS-153 | Every feature MUST accept a `ChatOptions` template and model ID from the caller and MUST pass a seed when the client supports it. | P1 | M6 | U |
| FR-AIS-154 | `PowerSharp.Ai.Tokenizers` MUST provide `ITokenEstimator` implementations backed by `Microsoft.ML.Tokenizers` for common BPE vocabularies. | P2 | M3 | U |
| FR-AIS-160 | `GenerateAsync` MUST map `ContentDensity` (brief, standard, detailed) to limits on slide count and bullets per slide. Brief is 6 slides and 3 bullets, standard 12 and 5, detailed 20 and 8; `MaxSlides` replaces the first number. The bullets of each column count on their own; bullets of lower levels and the list lines of a Markdown body count too. A slide that the builder splits because its text does not fit is not counted. | P1 | M6 | U |
| FR-AIS-161 | `GenerateAsync` MUST call an optional outline approval callback, or MCP elicitation when hosted, before building the deck. The time until the answer MUST NOT count against the budget. An edited outline is built as it is, without the limits of FR-AIS-160. A refusal ends the run with `AiFailureCause.Refused`. Pictures are read only after the approval, because nobody has seen the address that a model wrote before. | P1 | M6 | U |
| FR-AIS-162 | Source documents for generation MUST be chunked and budgeted, and their text MUST be sent only as delimited data. | P1 | M6 | U |
| FR-AIS-163 | Each vision review round MUST request fixes as operations, validate them with the engine, and the loop MUST stop at `MaxReviewRounds` or when lint is clean. The first round always takes place unless `MaxReviewRounds` is 0, because the linter does not see everything that an image shows. Lint is clean when no finding is a warning or an error. The loop also stops when the model has no change. | P1 | M6 | U |
| FR-AIS-170 | Alt-text generation MUST send the element crop, slide title and nearby text, and MUST mark an element decorative only when the model's confidence is at least 0.9 (configurable). | P1 | M6 | U |
| FR-AIS-171 | Notes generation MUST honour `Overwrite`, a target length and the given sources, and MUST list generated notes in the change report. | P1 | M6 | U |
| FR-AIS-180 | Translation MUST keep fields, line breaks and hyperlinks attached to their runs and map translated text back without changing run formatting. | P1 | M6 | U |
| FR-AIS-181 | Translation MUST set language tags on translated runs, set RTL direction for RTL targets, and apply the overflow policy after re-checking PSL3820. | P1 | M6 | U |
| FR-AIS-182 | Translation MUST produce a new deck unless `InPlace` is set. | P1 | M6 | U |
| FR-AIS-190 | Citations MUST be slide refs that exist in the deck, and uncited claims MUST be flagged in the result. | P1 | M6 | U |
| FR-AIS-191 | `AskAsync` MUST retrieve the top-k chunks by cosine similarity (default k = 6), answer only from retrieved content, and say when the deck does not contain the answer. | P1 | M6 | U |
| FR-AIS-192 | `EmbedChunksAsync` MUST respect the generator's batch-size limit and return vectors aligned with chunk IDs. | P2 | M6 | U |
| FR-AIS-200 | SAF1: prompt templates MUST place document content only inside the delimited blocks of [38](38-ai-agent-interface.md) §5.4. | P0 | M6 | U |
| FR-AIS-201 | SAF2: model output MUST change decks only through validated operations, and the tool set MUST NOT offer file-system or code-execution capabilities beyond the sandboxed tools. | P0 | M6 | U |
| FR-AIS-202 | SAF3: destructive features and tools MUST support an approval hook and dry run. `AiFeatureOptions.Approval` and `AiFeatureOptions.DryRun` hold for all features that change the presentation of the caller; with either of them a run that ends early writes no part. A dry run asks the model, works on a copy, calls neither the approval nor the disclosure hook, and lists the changes. Features that make a new presentation, a translation into a copy included, do not ask, and the disclosure hook is told. | P0 | M6 | U |
| FR-AIS-203 | SAF4: the built-in redactor MUST detect e-mail addresses, phone numbers, payment card numbers (Luhn-checked) and configurable government-ID patterns, replace them with placeholders before sending, and restore them in responses. The redactor works for the features that run on `AiFeatureOptions` and for `EmbedChunksAsync`, in the messages of the user role; images are sent as they are. A translation that lost a placeholder is asked for again. A run of the agent host uses it when `AgentHostOptions.Redactor` is set (FR-AGT-513); pictures and the reasoning of the model itself are sent as they are. | P1 | M6 | U |
| FR-AIS-204 | SAF5: features MUST NOT open network connections except through the caller's clients and resolvers. Without a resolver the outline of a model may name no pictures. Pictures that the resolver does not give are left out and listed in `GenerationResult.MissingImages`. | P0 | M6 | C |
| FR-AIS-205 | SAF6: exceeding `AiBudget` MUST stop the feature with a partial result and a budget-exceeded status. | P0 | M6 | U |
| FR-AIS-206 | SAF7: telemetry MUST follow the OpenTelemetry generative-AI conventions and MUST NOT record prompts or responses unless `LogContent` is set. | P0 | M6 | U |
| FR-AIS-207 | Every change made by a model-powered feature MUST be reported as AI-generated (feature, model ID, time from `TimeProvider`) and passed to the AI-disclosure hook of chapter 40 when one is configured, so that hosts can meet EU AI Act Article 50 marking duties. | P0 | M6 | U |
| FR-AIS-210 | `PowerSharpTools.Create` MUST include the read-only tools that area chapters define (section 4 rules) through one tool registry, with unique names and `ToolsetOptions` filtering; a duplicate name MUST fail at registration. | P1 | M3–M6 | U |
| FR-AIS-211 | `export_presentation` MUST call `IPresentationExporter.ExecuteAsync` (implemented by `ExportOperations.ExecuteAsync` of `PowerSharp.Conversion`) and MUST resolve secrets and outputs only through the host's `IExportSecretResolver` and `IExportOutputResolver`. | P0 | M3 | U |
| FR-AIS-213 | `PowerSharp.Ai` MUST NOT reference `PowerSharp.Conversion`; the export tool MUST be registered only when `ToolsetOptions.Exporter` is set, and `PowerSharp.Mcp` and `PowerSharp.Agents` MUST set it to `ExportOperations.Default` (section 4.1, [27](27-pdf-export.md) FR-PDF-494). | P0 | M3 | A, U |
| FR-AIS-212 | `PowerSharp.Ai` MUST implement `ICaptionGenerator` ([15](15-media-ole-ink-zoom.md)) on a host-supplied `Microsoft.Extensions.AI` speech-to-text client, producing caption cues with timings and the language tag, and MUST fail with a clear error when no client is configured. The type is `[Experimental("PSEXP001")]` as long as `ISpeechToTextClient` is experimental (MEAI001, [D-174](../decisions.md)). Text without times is a failure. | P2 | M6 | U |
| TR-AIS-005 | The scripted fake chat client MUST replay recorded responses by turn, assert on requests (messages, tools, response format), simulate function-call loops and failures, and come with a matching fake embedding generator. | P0 | M3 | U |
| TR-AIS-006 | The MCP conformance suite MUST run on both transports and cover structured content, resource links, multi round-trip elicitation (accept, decline, cancel, and forged, replayed and expired `requestState`), subscriptions, progress, cancellation by notification and by closing the stream, the caching fields, the required HTTP headers, the absence of session IDs and the legacy `initialize` handshake; the Tasks and MCP Apps cases MUST be added with those features. | P0 | M3 | C |
| TR-AIS-007 | The red-team corpus MUST include instructions hidden in slide text, notes, alt text, comments, custom XML, file names and sheet names, delimiter spoofing, bidirectional overrides and tool-call bait. | P0 | M6 | U |
| TR-AIS-008 | The offline evaluation set MUST use `Microsoft.Extensions.AI.Evaluation` with recorded responses, include a small local-model profile, and report schema validity, lint-clean rate, overflow rate, run-ID integrity and rubric scores per release. | P2 | M6 | M |
| TR-AIS-009 | Microsoft Agent Framework samples using the tools MUST build and run in CI against the fake chat client. | P1 | M3 | C |
| FR-AIS-220 | Complete results of `server/discover`, `tools/list`, `prompts/list`, `resources/list`, `resources/templates/list` and `resources/read` MUST carry `ttlMs` and `cacheScope`; lists that do not depend on the principal MUST use `public`, deck views and slide images MUST use `private` with the shortest lifetime the protocol allows because they change with the deck, and `tools/list` MUST return tools in the same order on every call. | P1 | M3 | C |
| FR-AIS-221 | The server MUST implement `subscriptions/listen` for list changes of tools, prompts and resources and for resource subscriptions on deck views and slide images: it MUST send `notifications/subscriptions/acknowledged` first, put the subscription ID in the `_meta` of every notification, send a resource-updated notification for a subscribed deck resource after each commit notification of FR-AIS-107, and never send a notification about a deck the subscriber's principal does not own. | P1 | M3 | C |
| FR-AIS-230 | Enhancement: the server MUST declare the MCP Apps extension (`io.modelcontextprotocol/ui`) in `server/discover` and serve the deck viewer as the resource `ui://powersharp/deck-viewer` with MIME type `text/html;profile=mcp-app`, a `_meta.ui.csp` that names no external domain and no requested device permission. | P1 | M6 | C |
| FR-AIS-231 | The tools that show a deck (`open_presentation`, `create_presentation`, `describe_presentation`, `describe_slide`, `render_slide`, `render_contact_sheet`, `apply_operations`, `build_from_outline` and `lint_presentation`) MUST name the viewer in `_meta.ui.resourceUri`, and every tool MUST still return the complete text and structured result of FR-AIS-111, so that a host without MCP Apps loses nothing; the server MUST NOT offer app-only tools. | P1 | M6 | C |
| FR-AIS-232 | The viewer document MUST be the generated file specified in [41](41-agent-host-web-app.md), embedded in `PowerSharp.Mcp` with its build version, and a test MUST fail when the embedded file differs from a fresh build of its source. | P1 | M6 | C |

## 10. Open questions

1. D-012: use the official MCP C# SDK or the in-house implementation. The SDK's 2.x line implements revision 2026-07-28 (stateless HTTP by default, multi round-trip requests, down-level interoperability) and is the default; T39.02.01 confirms NativeAOT and the dependency closure. Owner decides. Tracked as D-012.
2. Whether `PresentationAssistant` should support multi-agent planning (planner/designer roles) in 1.0, or keep one model loop. Default: one model loop. Decides: owner. Tracked as D-129.
3. Deprecated MCP client features. Revision 2026-07-28 deprecates sampling, roots and logging. This chapter therefore runs model-powered features only on a host-configured chat client (FR-AIS-113) and defines the sandbox only by configuration (FR-AIS-115). A compatibility adapter that uses sampling or roots with 2025-11-25 clients is possible but is not planned. Owner decides. Tracked as D-105.
4. Skills over MCP (`io.modelcontextprotocol/skills`, an extension in beta): publish the agent documentation of [38](38-ai-agent-interface.md) §11 and task recipes as Agent Skills that a client can list and load. Default: not in 1.0; revisit when the extension is stable. Owner decides. Tracked as D-106.
5. Local HTTP without authorization (threat model gap G-03). An unauthenticated loopback endpoint serves one shared local principal, so any local process or user can drive it, and FR-AIS-121 validates `Origin` only, whereas the agent server also checks `Host` against an allow-list (FR-AGT-355), so DNS rebinding of a request that carries no `Origin` header is not excluded on the MCP transport. The HTTP transport has the `Host` allow-list since S39.05, so DNS rebinding is excluded; other local processes still reach the endpoint. Proposed for the rest: offer the loopback token of FR-AGT-353 (at least 256 bits, required as a bearer token) or a per-user pipe or socket for local HTTP. Owner decides. Tracked as D-138. The loopback token is not implemented: without `http.authorization` the program warns on standard error, and `--print-config` lists it under `weakened`.
6. Default sandbox root (threat model gap G-04). Without `--allow-root` the sandbox is the current directory, which may be a home directory or a file-system root. Proposed: refuse a file-system root, warn on a home directory, and require an explicit `--allow-root` for the HTTP transport. Lead decides. Tracked as D-139. Implemented as proposed in `powersharp-mcp` since T39.08.02: the root of a file system is refused, a directory that has the home directory in it gives a warning, and HTTP needs `--allow-root` or `allowedRoots`.
7. Approval default without an approver (threat model gap G-05). When neither an `IApprovalHandler` nor client elicitation exists, FR-AIS-011, FR-AIS-114 and FR-SEC-303 ("when configured") leave destructive tools unapproved, and saving or exporting over an existing file is not named destructive. Proposed: on network-facing hosts (HTTP bound to a non-loopback address), deny destructive tools unless the deployer configures an approver, and treat a save or export that overwrites an existing file as destructive in every host.  Owner decides. Tracked as D-140. Both halves are implemented. The first half also counts a server on loopback with a public host name (`AllowedHosts` or the authorization resource), because a proxy is in front of it. `--approval allow` or an `IApprovalHandler` is the choice of the deployer.
8. Check-then-open race in the MCP sandbox (threat model gap G-07). FR-AIS-130 canonicalizes before it opens, which leaves the race described in [05](05-diagnostics-limits-resources.md) §13 question 8. The MCP server verifies the final path of the opened handle on Windows (`GetFinalPathNameByHandle`) and Linux (`/proc/self/fd`), writes through the real path of the directory, and on Linux and macOS refuses what is no regular file before it opens it. On macOS, where no such call is used, it checks the path a second time and a short gap remains. Proposed for the rest: move this into the helper of E05. Decides: E39 with E05.
9. Rate limits and path disclosure on the HTTP transport (threat model gap G-18). FR-AIS-131 limits each call but not the request rate or the concurrency per principal, and tool errors may contain absolute paths (FR-DIA-267 covers resource diagnostics only). The concurrent-call limit exists (section 7.3), and tool errors contain no path of the machine. Proposed for the rest: a configurable per-principal request-rate limit. Decides: E39.
10. Inventory of options that weaken protection (threat model gap G-21), such as `AllowIntegrityFailure`, `AllowInlineSecrets`, `AllowSha1`, `AllowUncPaths`, `AllowLinksInsideRoots`, `ApprovalMode.None`, client tools, `LogContent` and the legacy MCP handshake (FR-AIS-126). Proposed: `powersharp-mcp --print-config` (FR-AIS-140) reports every enabled switch of this kind; the inventory and the deployment guide are specified in [41](41-agent-host-web-app.md) §13 question 15. Lead decides. Tracked as D-148. `powersharp-mcp --print-config` reports the switches of this program under `weakened`: a directory with the home directory in it, `--approval allow`, `--allow-overwrite`, the legacy handshake, a limits preset other than untrusted, HTTP without authorization, and TLS at a proxy.
11. MCP server core, found by S39.01 and S39.02. (a) `ModelContextProtocol.AspNetCore` (S39.05) and `ModelContextProtocol.Extensions.Tasks` (S39.03) are not on the allow-list of [02](02-platform-build-packaging.md) §2; they need an ADR, or these parts are written here. (b) `apply_operations` names the operations in its input schema and points to `get_schema`, because the whole operation schema has 468 KB; the batch itself is still checked against the full schema. (c) The session tools are not part of `PowerSharpTools`, because in process the host manages its session (FR-AIS-100).
