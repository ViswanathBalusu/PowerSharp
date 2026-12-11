# ADR-0010: Agent host, open agent protocols and a Svelte web app

Status: Accepted for the direction (2026-12-05, owner direction: the product gets a web UI in which a user generates decks with an agent, PowerSharp integrates with AG-UI, A2UI, MCP and A2A, and "we will go with Svelte for the UI"). The dependency, priority and deployment choices below are defaults until the owner settles D-107 to D-111.

## Context

Until now PowerSharp was a library with a command-line tool and an MCP server, and "a presentation editor UI" was a non-goal ([00](../00-overview.md) §3). The owner now wants a product on top of it: a web application in which a person works with an agent to create and change decks.

The engine already has what an agent needs: stable element refs, budgeted views, validated and reversible operations, versions, lint and vision renders ([38](../38-ai-agent-interface.md)), plus tool functions and an MCP server ([39](../39-ai-services-mcp.md)). What is missing is everything between a model and a person: who owns an open deck between requests, how a run streams to a screen, how a person approves a change, and how other agents delegate work.

Four open protocols cover those gaps, and each has a stable version:

| Protocol | Connects | Version | Role in PowerSharp |
|---|---|---|---|
| MCP | an agent to tools and data | 2026-07-28, with MCP Apps 2026-01-26 | Other people's agents use PowerSharp as a tool server; hosts can show a deck viewer |
| AG-UI | an agent to the application a person uses | 1.0 | The web app talks to the deck agent: streamed text, tool activity, shared state, approvals |
| A2A | an agent to another agent | 1.0 | Other agents hand the deck agent a task and get a deck back |
| A2UI | an agent to a renderer, as declarative UI | 1.0 | Forms and reports that a front end PowerSharp did not write can still render |

Two constraints shape the design. PowerSharp depends only on .NET and Microsoft-published packages ([02](../02-platform-build-packaging.md) §2), and every library must stay NativeAOT and trimming safe. The .NET packages for AG-UI (`AGUI.*`, MIT, published from the AG-UI repository) and for A2A (`A2A`, `A2A.AspNetCore`, Apache-2.0, prerelease) are not published by Microsoft, and the Microsoft Agent Framework hosting packages that wrap them are prereleases that depend on them.

## Decision

1. **A protocol-neutral agent host.** A new package, `PowerSharp.Agents`, owns workspaces (an open deck with its history), threads, runs, interactions (approvals, questions, outline review), shared state, the change feed and artifacts, and runs the deck agent on a caller-supplied `IChatClient`. It references no web framework and no protocol SDK ([41](../41-agent-host-web-app.md)).
2. **Thin protocol adapters.** `PowerSharp.Agents.AgUi` serves AG-UI 1.0 and `PowerSharp.Agents.A2A` serves A2A 1.0 (HTTP+JSON and JSON-RPC bindings). Both translate the host's events and states and hold no logic of their own. By default they are implemented in-house on the ASP.NET Core shared framework and `System.Text.Json`, which keeps the dependency rule and NativeAOT (D-108). MCP stays in `PowerSharp.Mcp`, moves to revision 2026-07-28 and links a deck viewer through MCP Apps.
3. **A2UI is an output format, not a dependency.** PowerSharp code builds A2UI surfaces from the basic catalog for approvals, questions and reports. No model writes user interface, and nothing in PowerSharp depends on an A2UI library at run time on the server.
4. **One engine behind every door.** The typed API, the CLI, the MCP server, the AG-UI and A2A adapters and the web app all change a deck only through the operations engine, on sessions from one provider, so a deck opened in the web app is the same deck an MCP client sees. Approval rules are enforced by the host in code, never by instructions to a model.
5. **The server is the authority.** Decks, threads, pending approvals and state live on the server. State and history sent by a client are untrusted input.
6. **Two applications outside the library.** `apps/agent-server` is an ASP.NET Core host for the adapters, the MCP endpoint and a small REST API. `apps/web` is the web app: Svelte 5, TypeScript and Vite, built to static files and served by the agent server with no Node.js at run time. The Node toolchain is confined to `apps/web`; building the .NET solution never needs it, and no library package depends on either application.
7. **Svelte, and what follows from it.** The ready-made AG-UI chat components are React-only, and the official A2UI renderers do not include Svelte. The web app therefore talks AG-UI through the framework-neutral official client behind a small interface, renders the interaction kinds it knows as its own Svelte components, and uses the official A2UI web-component renderer only as a fallback for surfaces it does not know.
8. **The non-goal narrows.** PowerSharp still does not build a full manual editor that replaces PowerPoint, or a slide show player. The web app is an agent workspace: chat, a canvas to look at and point into, approvals, quick edits that are single operations, and downloads.
9. **Standards baseline.** MCP 2026-07-28, A2A 1.0, AG-UI 1.0 and A2UI 1.0 join the baseline of [ADR-0008](0008-latest-standards-policy.md).

## Consequences

- A new chapter ([41](../41-agent-host-web-app.md)) and epic (E41); chapter 39 is rewritten for the stateless MCP revision; chapters 00, 01, 02, 05, 35, 37, 38 and 40 change where they named the old scope.
- The repository gains a second non-.NET toolchain (npm, after Cargo). Its packages are governed by an allow-list, a lock file, license and audit gates and an SBOM, like every other dependency (D-109).
- Two more packages reference the ASP.NET Core shared framework. The core, rendering and export packages are unaffected, and an application that uses PowerSharp only as a library pays nothing.
- In-house protocol code costs more to write than adopting the SDKs. The risk of drifting from the protocols is handled by schema fixtures taken from the published specifications and by interoperability tests against the official clients.
- The attack surface grows: HTTP endpoints, a browser, uploads, a model connection and client-held state. The threat model ([35](../35-nfr-performance.md)) and chapter 41 §8 cover them.
- The agent server needs a model. It bundles no vendor SDK: a deployer plugs in any `IChatClient`, and a generic chat-completions client inside the application (not in any package) is the proposed way to run it out of the box (D-110).
- The minimal path (host, AG-UI, agent server, web app) is planned for milestone M3 as required work, and the rest for M6 and M7 (D-107).

## Alternatives considered

- **Microsoft Agent Framework hosting with the `AGUI.*` and `A2A*` packages.** The least code and maintained by others, but it brings non-Microsoft packages and prereleases into shipped libraries, and its NativeAOT behaviour is not documented. Kept as the alternative of D-108; the adapters isolate the choice, so switching later does not touch the host.
- **Blazor instead of Svelte.** Keeps one language and no npm, and Microsoft is building AI components for it. Not chosen: the owner decided on Svelte (D-104).
- **React with CopilotKit.** The most ready-made AG-UI and A2UI components. Not chosen for the same reason; the cost is that chat and interaction components are written in this repository.
- **Letting a model generate the user interface (A2UI or HTML).** Flexible, but it makes what a person approves depend on model output. Rejected: surfaces for approvals must be deterministic.
- **Putting the host logic into the web application's server.** Faster for one front end, but MCP, A2A and third-party front ends would each need their own copy. Rejected by decision 4.
- **Only MCP, with MCP Apps as the user interface.** Works inside other vendors' chat applications, but gives PowerSharp no product of its own and no agent-to-agent path. Kept as one of the doors, not the only one.
