# MCP server: official SDK or an implementation of our own

Task T39.02.01, for decision D-012. Evaluated on 2026-12-23 with `ModelContextProtocol` 2.4.1 and protocol revision 2026-07-28.

## Result

PowerSharp uses the official C# SDK. That is the default of D-012, whose two conditions, NativeAOT and the dependency closure, are met. The choice is behind `IMcpServerCore` in `src/PowerSharp.Mcp/Hosting`: only `SdkServerCore` and the folder `Protocol` name types of the SDK, and a test keeps it so. The tools, resources, prompts and subscriptions are written against `IMcpApplication`, which has no type of any protocol library.

## Comparison

| Question | Official SDK 2.4.1 | Implementation of our own |
|---|---|---|
| Revision 2026-07-28 | Discovery, metadata, `resultType`, caching fields, structured content, subscriptions and the new error codes are there. We close four gaps ourselves (see below). | Everything has to be written and kept current. |
| Tasks extension | In the separate package `ModelContextProtocol.Extensions.Tasks`, which is not on the allow-list. | Has to be written. |
| MCP Apps | A UI resource and `_meta` on a tool; the low-level types carry both. | Same work. |
| Streamable HTTP | In the separate package `ModelContextProtocol.AspNetCore`, which is not on the allow-list. | Has to be written on ASP.NET Core. |
| Clients of earlier revisions | The `initialize` handshake with version negotiation is there. | Has to be written and tested for each revision. |
| NativeAOT | Works with the low-level handlers, which take delegates and source-generated contracts. The attributes and `McpServerTool.Create` use reflection; we do not use them. | Works, with contracts of our own. |
| License | Apache-2.0 | MIT |

## Dependency closure

`ModelContextProtocol` 2.4.1 brings `ModelContextProtocol.Core` 2.4.1, `Microsoft.Extensions.Caching.Abstractions`, `Microsoft.Extensions.Hosting.Abstractions`, `Microsoft.Extensions.Logging.Abstractions` and `Microsoft.Extensions.AI.Abstractions` with their abstractions packages. All but the first two are published by Microsoft as part of .NET, and PowerSharp.Ai has `Microsoft.Extensions.AI.Abstractions` already. Only `PowerSharp.Mcp` and what is built on it get these packages.

## What we add to the SDK

Observed by sending JSON-RPC lines to a server over pipes in memory. Each point has a test in `tests/PowerSharp.Mcp.Tests`.

1. The SDK serves a request without a protocol version even when no `initialize` came before. An incoming message filter refuses it with -32602.
2. The SDK has no switch against older clients. The same filter answers `initialize` with -32022 and the supported versions when `AcceptLegacyClients` is off.
3. Notifications that the server sends by itself carry no subscription ID. Our own handler for `subscriptions/listen` sends the acknowledgement and tags every notification.
4. The SDK's code for a missing resource, -32002, belongs to the older revisions. A client of revision 2026-07-28 gets -32602 with the URI.

## Open

- Streamable HTTP (S39.05) and long-running tasks (S39.03) need the two packages above, which the allow-list of spec 02 section 2 does not have. That takes an ADR or an implementation of our own for these parts.
- Changing the core means writing one more class that implements `IMcpServerCore`, and moving the two filter rules of `Protocol` to it.
