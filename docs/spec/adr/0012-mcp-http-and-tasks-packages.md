# ADR-0012: `ModelContextProtocol.AspNetCore` and `ModelContextProtocol.Extensions.Tasks`

Status: accepted under D-151, for review by the owner (2026-12-23)

## Context

`PowerSharp.Mcp` is built on `ModelContextProtocol` 2.4.1, the official C# SDK (D-012, spec 02 §2.1). Spec 39 §3 named two more packages of the same SDK: one for the Streamable HTTP transport (FR-AIS-121 to FR-AIS-129, S39.05) and one for the Tasks extension (FR-AIS-117, T39.03.05). The allow-list does not have them, so using them takes an ADR (FR-PLT-009). Both were checked on 2026-12-23 from the packages on nuget.org:

| | `ModelContextProtocol.AspNetCore` | `ModelContextProtocol.Extensions.Tasks` |
|---|---|---|
| Version | 2.4.1 | 2.4.1 |
| Source | github.com/modelcontextprotocol/csharp-sdk, commit 668a3f817e379f3b74353328ea75b9ac476c56eb | the same |
| Author and copyright | ModelContextProtocol; © Model Context Protocol a Series of LF Projects, LLC. | the same |
| License expression | Apache-2.0 | Apache-2.0 |
| Dependencies for `net10.0` | `ModelContextProtocol` 2.4.1 and the framework reference `Microsoft.AspNetCore.App` | `ModelContextProtocol` 2.4.1 |
| New in the closure of `PowerSharp.Mcp` | only the package itself | only the package itself |
| SHA-512 of the package | `DBA7667367DD749720C5463D7A681D1F96E65488ADF0D1B631D823E6D669001CDF7AFC17F9118BDAD4EEE72AB80CD1A847431416F77D92361B59445D232D7CA3` | `ADD1C52F320828A0A0D221744023C0C5FFE59FF77939EF7CD516924DEDD9B88E6A95EF123DEE245389C5473BB832179E1830E745E25DBE551E0352F812ACC576` |

Nothing in either closure comes from anyone but Microsoft and the MCP project.

NativeAOT: a small server with both packages, HTTP and an in-memory task store was published for `win-x64` without a trim or AOT warning (22 MB), and answered `tools/list` and `tools/call` of revision 2026-07-28 over loopback.

## Decision

**Both packages are allowed, and at present neither is used**, because the security checks must run before the SDK sees a message and the tasks must belong to the principal and the limits of our server (reasons below).

- Both packages are approved for `PowerSharp.Mcp`, in the version of `ModelContextProtocol` that `Directory.Packages.props` pins, and for no other package.
- **`PowerSharp.Mcp` does not reference them today.** The HTTP endpoint (`Transports/StreamableHttpTransport.cs`) and the task store (`Server/TaskManager.cs`) are in-house, on the ASP.NET Core shared framework and the core package. No PowerSharp package references either of the two, so `eng/dependency-allowlist.json` has no entry for them.
- An entry in the allow-list, `Directory.Packages.props` and the lock files is made in the change that references one of them, and cites this ADR.

The reasons for doing without them:

- The checks that spec 39 asks for (address, `Host`, `Origin`, token, headers against the body, scope of the tool group) must come before the SDK sees a message, and most of the endpoint is these checks. What remains is reading one message and writing one answer or a stream of events.
- Tasks must be bound to the principal, live in the sandbox and limits of the server, and end with it. The package would store and name the tasks, and all of this would still be ours.
- `IMcpServerCore` keeps the protocol library replaceable. Each package that knows types of the SDK makes that harder.

## Consequences

- The closure of `PowerSharp.Mcp` stays as it is. A server on standard input and output loads no assembly of ASP.NET Core.
- We follow changes of the HTTP transport and of the Tasks extension ourselves. `StreamableHttpTests` and `TaskManagerTests` hold the rules of revision 2026-07-28.
- The tasks use two members of the core package that it marks as experimental (`MCPEXP002`). The version is pinned, and only `SdkServerCore.cs` uses them; an update of the SDK has to look at them.

## Alternatives considered

- **Reference both packages.** Less code for the bare transport, and it works with NativeAOT. Kept as the alternative that this ADR approves: `SdkServerCore` and `PowerSharpMcpHttp` are the places to change.
- **Reference only the Tasks package.** Its types for the messages would replace `Protocol/TaskMessages.cs`, about 130 lines.
- **Offer no HTTP transport.** Spec 39 requires it with priority P0.
