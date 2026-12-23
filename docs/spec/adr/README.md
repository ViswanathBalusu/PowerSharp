# Architecture decision records

| ADR | Title | Status |
|---|---|---|
| [0001](0001-original-api-feature-parity.md) | Original API with feature parity, not an Aspose.Slides clone | Accepted (owner may revisit) |
| [0002](0002-no-open-xml-sdk.md) | Own streaming PresentationML implementation instead of the Open XML SDK | Accepted; Amendment 1: own deterministic ZIP writer (owner confirmation D-024) |
| [0003](0003-managed-first-rendering.md) | Managed-first rendering through a display list; Rust core as optional accelerator | Accepted (1.5× enable, 1.3× disable hysteresis) |
| [0004](0004-test-and-benchmark-tooling.md) | MSTest and Microsoft.Testing.Platform; BenchmarkDotNet and SharpFuzz pending | Proposed |
| [0005](0005-single-target-net10.md) | Single target framework `net10.0` | Accepted (exceptions: generators and analyzers, smoke hosts) |
| [0006](0006-clean-room-process.md) | Clean-room process | Accepted |
| [0007](0007-ai-first.md) | AI-first through one operations engine and provider-neutral AI services | Accepted |
| [0008](0008-latest-standards-policy.md) | Latest-standards policy (with the 2026-11 baseline) | Accepted |
| [0009](0009-mit-license.md) | MIT license | Accepted |
| [0010](0010-agent-host-and-web-app.md) | Agent host, open agent protocols and a Svelte web app | Accepted for the direction; dependency, priority and deployment choices pending D-107 to D-111 |
| [0011](0011-logging-bridge.md) | `PowerSharp.Extensions.Logging` bridge and `Microsoft.Extensions.Logging.Abstractions` for that package only | Accepted (D-007; standing approval D-151) |
| [0012](0012-mcp-http-and-tasks-packages.md) | `ModelContextProtocol.AspNetCore` and `ModelContextProtocol.Extensions.Tasks`: approved for `PowerSharp.Mcp`, not referenced | Accepted under D-151, for review by the owner |

Template: Context · Decision · Consequences · Alternatives considered. New ADRs take the next number and are linked here.
