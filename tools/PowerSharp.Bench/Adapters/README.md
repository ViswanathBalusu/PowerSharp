# Runners and adapters

A benchmark implements `IBenchmark` (`../IBenchmark.cs`): a descriptor, `Setup`, `Run`, `Teardown`, and optional per-iteration setup and
teardown that are not timed. It does not know who runs it. A runner implements `IBenchmarkRunner`; the in-house `BenchmarkRunner` is the
only one (FR-NFR-020, ADR-0004 option B).

BenchmarkDotNet is pending owner decision D-003 and is not on the allow-list, so there is no adapter project. When D-003 approves it, add
`tools/PowerSharp.Bench.BenchmarkDotNet`, whose adapter calls the members of the same `IBenchmark` classes: `Setup(1)` as the global setup,
`Run(0)` as the benchmark method, the iteration members as the iteration setup and cleanup, and `Teardown` as the global cleanup.
No benchmark changes.
