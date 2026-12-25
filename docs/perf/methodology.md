# Performance methodology

How every number of [spec 35](../spec/35-nfr-performance.md) is measured (FR-NFR-001, FR-NFR-002, FR-NFR-003, FR-NFR-008, FR-NFR-009).
The machines are in [machines.md](machines.md), traces in [tracing.md](tracing.md).

## Running the harness

`dotnet run --project benchmarks/PowerSharp.Benchmarks -c Release -- <command>` is `powersharp-bench` with the registered benchmarks.

| Command | What it does |
|---|---|
| `list`, `run` | List or measure; filters `--filter`, `--category`, `--tag`, `--size`, `--budget`; `--quick` for pull requests |
| `run --cold` | One fresh process per sample, 10 or more (`--samples`) |
| `run --parallel 8` | 8 workers at the same time, in a process with server GC |
| `compare <baseline.json> <candidate.json>` | Significant regressions and improvements; exit code 1 on a regression |
| `gate <baseline.json> <candidate.json>` | The pull-request gate: fails on a regression unless `--label perf-accepted` and a `Perf justification:` line in the `--description` file |
| `check-budgets` | Budgets of spec 35 section 9 that no benchmark declares |
| `startup` | Publishes the start-up app as JIT and NativeAOT and times process start |

Results go to `artifacts/perf/results.json` (schema `schemas/perf/benchmark-result.schema.json`) and `results.md`.

## Inputs

`tools/PowerSharp.CorpusGen` builds the decks of spec 35 section 3.3 from a seed: `dotnet run --project tools/PowerSharp.CorpusGen -c Release -- --size XS,S,M --format pptx,ppt,odp --seed 1 --out artifacts/corpus`. It prints the size and SHA-256 of each deck; generated decks are never committed. The benchmarks use seed 1 and build what they need in memory. Their registered hashes are in `corpus/perf/manifest.json`; another hash starts a new baseline (FR-NFR-052). Licensed real-world decks are not registered yet (FR-NFR-051).

## Budget semantics

- A budget is an upper bound on time, memory or size for a named operation and input.
- Budgets are medians on R1, single-threaded and warm, unless the row says otherwise.
- A budget is met only when the median is at or below it **and** the 95th percentile is at most twice it.
- Absolute budgets are judged on R1 only. CI runners gate relative regressions against baselines of the same runner class (FR-NFR-001).

## Warm measurements

1. Warm up until the last five iterations vary by at most 2% (coefficient of variation), with at most 50 warm-up iterations. The result
   records which of the two ended warm-up.
2. Measure at least 15 iterations and at least 1 second in total.
3. Report median, 95th percentile, minimum and iteration count.
4. Per-iteration setup (opening the input, allocating the output stream) is not timed.

One iteration repeats the operation until 100 ms of measured time have passed, at least once, and records the mean time of one operation.
Warm-up does not end as stable before 5 seconds of measured time.

### Why 5 seconds: tiered compilation

Measured while the library was built (docs/HANDOFF.md): .NET first compiles a method quickly, then adds counters to the hot ones, and only
later produces the optimized code. Code with counters is several times slower. A warm-up that is short, or that is interrupted by other
work, measures that code and reports numbers several times too high. Therefore:

- Warm up for 5 s or more with the **same** workload: the same benchmark on the same input, not a similar one.
- Run nothing else on the machine: the background compiler needs a processor, and other load moves every number.
- Do not turn tiered compilation or PGO off to hide the effect; applications run with both on.

## Cold measurements

Each sample is a fresh process, at least 10 samples, the median is reported. A cold benchmark (`run --cold`) times the first call in the new
process, including JIT and first-use initialization. A start-up scenario (`startup`) times the process from its start to the marker line it
prints (FR-NFR-026).

## Allocation and memory

- Allocation per operation is `GC.GetAllocatedBytesForCurrentThread` around the operation for one thread and
  `GC.GetTotalAllocatedBytes(true)` for parallel runs (FR-NFR-004).
- Peak managed heap comes from `GC.GetGCMemoryInfo`, peak working set from the process; they are separate fields (FR-NFR-005). The working
  set belongs to the whole process, so for a memory budget run one benchmark alone (`--filter`).
- Allocation is deterministic for an input and runtime and is compared without statistics.

## Comparing runs

Ratio of medians with a 95% bootstrap confidence interval (2,000 resamples, fixed seed). A regression is significant when the lower bound
exceeds 1 + threshold (10% for time), an improvement when the upper bound is below 1 - threshold. Allocations regress above 2%. A changed
input hash starts a new baseline (FR-NFR-052).

## Environment rules

- Every result records the fields of `EnvironmentInfo` and the commit (FR-NFR-006). Set `POWERSHARP_BENCH_MACHINE` to the profile of
  [machines.md](machines.md); the host name is never recorded.
- Single-threaded benchmarks run with workstation concurrent GC, parallel-scaling ones with server GC; both are recorded (FR-NFR-007).
- Release configuration, latest .NET 10 patch, no debugger or profiler attached, no coverage.
- Machine preparation: see [machines.md](machines.md#preparation).
