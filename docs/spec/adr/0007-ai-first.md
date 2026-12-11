# ADR-0007: AI-first through one operations engine and provider-neutral AI services

Status: Accepted (2026-11-07, owner direction: "Our library should be AI first")

## Context

Presentation work is increasingly done by AI agents: generating decks from content, editing them on request, fixing accessibility, translating. Agents need different things from a library than human developers do: small and budgeted views, stable addresses, schemas, atomic and reversible edits, machine-readable errors, and a way to look at results.

## Decision

1. The core package contains a provider-neutral agent interface: element refs, `DeckView`/`TemplateView`, the operations engine with atomic batches, guards and history, structural lint, outline-to-deck builder, chunking and JSON schemas ([38](../38-ai-agent-interface.md)). Rendering adds vision renders and layout lint.
2. Typed convenience APIs, the CLI, AI tool functions and the MCP server all go through the same operations engine.
3. Every area chapter specifies its AI surface, and a feature is not done until that surface exists (AP9, FR-ARC-091).
4. Model-powered features live in `PowerSharp.Ai` on `Microsoft.Extensions.AI` abstractions supplied by the caller. No vendor SDKs, no built-in HTTP clients ([39](../39-ai-services-mcp.md)).
5. `PowerSharp.Mcp` exposes the tool set over MCP with a file-system sandbox and limits.

## Consequences

- Each area epic carries extra stories for its operations, view fields and lint rules (roughly 10–15% more work per area).
- Behaviour is identical whether a human calls the API or an agent sends operations, which makes agent behaviour testable with ordinary unit tests.
- The core stays free of AI dependencies; apps that do not use AI pay nothing beyond the (small) operations engine.

## Alternatives considered

- AI features only as a separate add-on over the typed API: rejected; agents would get a second-class, drifting surface.
- Built-in vendor clients (as in Aspose's `AI` namespace): rejected; ties PowerSharp to vendors and adds network code to the library.
