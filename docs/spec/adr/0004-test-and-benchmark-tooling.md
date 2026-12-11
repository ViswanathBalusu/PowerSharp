# ADR-0004: MSTest and Microsoft.Testing.Platform; BenchmarkDotNet and SharpFuzz pending

Status: Proposed (2026-11-07). Needs owner decision on the two pending items.

## Context

The dependency rule targets shipped code, but the owner asked for reliance on .NET packages only. Test and benchmark tools are never shipped.

## Decision

- Tests use `MSTest.Sdk` on `Microsoft.Testing.Platform`, with Microsoft extensions for coverage, TRX, crash and hang dumps.
- Benchmarks: pending. Option A: BenchmarkDotNet as a dev-only exception (the de-facto .NET standard, .NET Foundation project). Option B: an in-house harness (`tools/PowerSharp.Bench`) using `Stopwatch`, `GC.GetAllocatedBytesForCurrentThread`, EventPipe counters and warm-up/iteration control, with JSON results for trend tracking.
- Fuzzing: pending. Option A: SharpFuzz + libFuzzer as a dev-only exception. Option B: the in-house structure-aware mutation fuzzer described in [36](../36-testing-conformance.md).

Until the owner decides, E36 builds Option B for both, which works either way.

## Consequences

Option B costs about two extra weeks of tooling work but keeps the repository free of third-party packages.
