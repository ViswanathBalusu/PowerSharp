# ADR-0005: Single target framework `net10.0`

Status: Accepted (2026-11-07)

## Context

Multi-targeting (net8.0, netstandard2.0) would widen reach but block .NET 10 APIs used throughout the design: `TimeProvider` improvements, `Vector512`, `SearchValues`, `CompositeFormat`, ZIP and Brotli improvements, `System.Formats.Asn1` additions, C# 14 features, and the NativeAOT analyzers.

## Decision

Every project targets `net10.0` only, except the project kinds listed below. Moving to `net11.0` is a separate decision made once .NET 11 ships (the repository has a migration skill available for that).

### Exceptions

None of these projects ships code that runs inside a consumer's application.

| Project kind | Target framework | Reason |
|---|---|---|
| Roslyn source generators and analyzers (`PowerSharp.Generators`, `PowerSharp.Migration.Analyzers`, analyzers packed into library packages) | `netstandard2.0` | The compiler host loads them, including Visual Studio on .NET Framework; Roslyn requires `netstandard2.0` for components it loads. |
| Platform smoke and test hosts (`tests/PowerSharp.Smoke.*`) | Platform TFMs such as `net10.0-android`, `net10.0-ios`, `net10.0-maccatalyst`, `net10.0-windows` | They run the `net10.0` library on those platforms (spec 02 §3). They are never packed. |

Library projects (everything under `src/` packed as a runtime library) stay `net10.0` only. Generator and analyzer projects use `netstandard2.0` APIs only and reference no PowerSharp runtime assembly.

## Consequences

Consumers must be on .NET 10 or later. No `#if` framework branches in library code. Generator, analyzer and smoke-host projects are each compiled for a single framework too, so the rule holds for them as well.
