# ADR-0011: `PowerSharp.Extensions.Logging` bridge and `Microsoft.Extensions.Logging.Abstractions` for that package only

Status: Accepted (2026-12-11, under the owner's standing approval D-151; owner decision D-007 stays pending and choosing defer withdraws this ADR)

## Context

Spec 05 defines `IDiagnosticsSink` as the one place where diagnostics leave the library (FR-DIA-020) and forbids any type of the diagnostics chapter from depending on a logging framework (IR-DIA-004; spec 01 §11). ASP.NET Core and generic-host applications, however, monitor problems through `Microsoft.Extensions.Logging` (MEL), and the spec 05 open question asked whether a bridge ships in 1.0 (D-007). The bridge needs the `ILogger` type, which lives in the Microsoft package `Microsoft.Extensions.Logging.Abstractions`. Spec 02 §2.1 does not list that package for any library package, so adding it needs an ADR (spec 02 §2.1, FR-PLT-009).

`Microsoft.Extensions.Logging.Abstractions` is published by Microsoft (dotnet/runtime), MIT-licensed, trim- and AOT-compatible, and already appears in the closure of `PowerSharp.Mcp` through `ModelContextProtocol` (listed in the allow-list for `PowerSharp.Mcp` and `PowerSharp.Mcp.Tool`).

## Decision

- The bridge ships as a separate optional package `PowerSharp.Extensions.Logging` (namespace `PowerSharp.Extensions.Logging`, [namespace table](../../api/namespaces.md) NS3 carve-out). It references `PowerSharp.Primitives` (which owns `IDiagnosticsSink`) and `Microsoft.Extensions.Logging.Abstractions`, nothing else. It is milestone M3, priority P2 (S05.08), and is not part of `PowerSharp.All`.
- `Microsoft.Extensions.Logging.Abstractions` is added to the allow-list (`eng/dependency-allowlist.json`) for `PowerSharp.Extensions.Logging` in addition to the existing entries for `PowerSharp.Mcp` and `PowerSharp.Mcp.Tool`. No other package may reference it directly, and `Microsoft.Extensions.Logging` (the implementation package), `Microsoft.Extensions.Logging.Console` and every other logging framework stay off the list.
- The package version is pinned centrally in `Directory.Packages.props` at the 10.0 servicing line (the line that matches `net10.0`, ADR-0005), so consumers that already use MEL 10.x take no version bump. Locked restore applies.
- Core packages (`PowerSharp.Primitives` and every package that does not name the bridge) keep referencing no logging framework (IR-DIA-004). The layering manifest forbids a reference from them to the bridge, and the dependency audit fails on any other package that reaches the abstractions.

## Consequences

- An application that wants diagnostics in its logs adds one package and registers the sink; an application that does not pays nothing.
- The allow-list now has one more scoped use of a Microsoft.Extensions package; the audit (TR-PLT-001) covers it. If a later decision drops the bridge (D-007 reversed), the package, the allow-list scope and the central version are removed together.
- The sink itself (severity mapping, `EventId`, structured location state, `IsEnabled`) is T05.08.02; the article and sample are T05.08.03.

## Alternatives considered

- **Defer the bridge past 1.0** (the default column of D-007 before this decision). Applications could write a ten-line `IDiagnosticsSink` themselves, but every ASP.NET Core user would repeat it, and the mapping is already specified by T05.08.02. Rejected because the cost of the optional package is small and isolated.
- **Put the bridge in a core package.** Violates IR-DIA-004; rejected.
- **Reference `Microsoft.Extensions.Logging` (the full package).** Brings the options and configuration closure for no benefit; the abstractions are enough to call an `ILogger`.
- **Ship a sample only, no package.** Cannot be versioned or tested with the library; rejected.
