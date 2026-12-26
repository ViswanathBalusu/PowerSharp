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
| `gate <baseline.json> <candidate.json>` | The pull-request gate: fails on a regression unless `--label perf-accepted` and a `Perf justification:` line in the `--description` file; `--regressions <file>` writes the IDs that regressed |
| `select --changed <file>` | The quick benchmarks that run the code of the changed files named in the file, by `eng/benchmark-areas.json` |
| `trend <results.json> --store <folder> --branch <name>` | Compares a run with the baseline of the [trend store](#trend-store) and adds it to the store |
| `check-budgets` | Budgets of spec 35 section 9 that no benchmark declares |
| `startup` | Publishes the start-up app, `powersharp-mcp` and `powersharp`, and times them from the start of the process; `--input` is the deck of size S, `--samples` the processes for each scenario |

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
process, including JIT and first-use initialization. A start-up scenario (`startup`) times the process from its start to the point that counts
(FR-NFR-026): the marker line of the start-up app after its first load or render, the answer of `powersharp-mcp` to `server/discover`, or the
end of `powersharp convert`. The job `startup-benchmarks` of the nightly workflow runs them.

## Allocation and memory

- Allocation per operation is `GC.GetAllocatedBytesForCurrentThread` around the operation for one thread and
  `GC.GetTotalAllocatedBytes(true)` for parallel runs (FR-NFR-004).
- Peak managed heap comes from `GC.GetGCMemoryInfo`, peak working set from the process; they are separate fields (FR-NFR-005). The working
  set belongs to the whole process, so for a memory budget run one benchmark alone (`--filter`).
- What is neither time nor allocation is in `measurements` of a result, a list of named figures. `memory.model.<size>` has the managed heap that a
  deck of the size class keeps after loading and after every slide was read, the size of its XML parts, and the memory for each shape, where all that
  the deck keeps counts as memory of its shapes, so the true value is lower (NFR-NFR-100, NFR-NFR-101).
- Allocation is deterministic for an input and runtime and is compared without statistics.

## Scaling

`scaling.decks.wN` converts one M deck to PDF on each of N workers and `scaling.slides.wN` renders the slides of one M deck with a degree of
parallelism of N, for N = 1, 2, 4 and 8. `run` starts a process with server GC for them and adds their results to its own. Read from `measurements`:

- the speedup is `itemsPerSecond` divided by that of `w1` (NFR-NFR-120, NFR-NFR-121); it means something only on a computer with 8 cores for the
  8 workers and no other work;
- `contentionShareOfCpuPercent` is the time that threads waited for locks, from the events of the runtime, as a share of the processor time
  (NFR-NFR-122);
- `sharedCachesBytes` is what the process keeps when every deck is closed, less the bytes of the input. Compare `w8` with `w1`, each measured alone with
  `--filter` (NFR-NFR-123).

## Comparing runs

Ratio of medians with a 95% bootstrap confidence interval (2,000 resamples, fixed seed). A regression is significant when the lower bound
exceeds 1 + threshold (10% for time), an improvement when the upper bound is below 1 - threshold. Allocations regress above 2%. A changed
input hash starts a new baseline (FR-NFR-052).

## Quick mode

`run --quick` has at most 10 minutes (FR-NFR-024): size classes up to M, iterations of 20 ms, half a second of measured time, still at least 15
iterations. Warm-up ends after 5 seconds of measured time and 5 iterations even when the times still vary (`max-time` in the result). Without
this limit a slow operation runs all 50 warm-up iterations on a shared computer, where its times are never steady: `agent.lint.layout.M` alone
took 561 seconds of a quick run that way. After 10 minutes no further benchmark starts and the run fails.

## The gate of pull requests

The workflow `perf-pr` runs `eng/ci/perf-gate.sh` (FR-NFR-070). It measures the target branch and the change one after the other on the same
runner, because hosted runners have different processors, and:

1. chooses the benchmarks by the changed files. `eng/benchmark-areas.json` maps folders to benchmarks; a file of `src/` in no closer area
   chooses all of them but those of `leftOut`, which take too long or need the test fonts (`font.*`) and run for their own area and in the nightly run. A new project under `src/` is
   therefore measured without an entry;
2. fails above 10% more time, with significance, or 2% more allocation;
3. measures what regressed once more on both sides in the other order. Only what regresses again, by the same limits, fails: a program that
   took the processor during one of the runs does not come back at the same benchmark.

Run it on a computer without other work. On a busy one a slowdown is not significant any more: at a load of 45 to 60 on 12 cores even twice
the time passed. The gate then names the benchmarks whose times vary too much to exclude a regression.

To run it locally, commit the change and use a second checkout:

```bash
git worktree add --detach artifacts/perf-base main
git diff --name-only main...HEAD > artifacts/changed.txt
bash eng/ci/perf-gate.sh artifacts/perf-base artifacts/changed.txt
```

A regression that is worth it is accepted with a line `Perf justification: <reason>` in the description of the pull request and the label
`perf-accepted`, which a maintainer sets.

## Trend store

The history of the results (FR-NFR-071) is a folder with one folder per computer and one JSON file per run. A file has the commit, the branch,
the computer and the results with their samples. Runs are only added, never replaced or changed.

- A computer is its profile, system, processor and number of cores. The hosted runners of the profile R2 have different processors, so each
  processor has its own history. Results without a profile are refused.
- A baseline is made from older runs of `main` on the same computer and from nothing else (FR-NFR-074): of each benchmark the newest result.

The `nightly` workflow keeps the store as the artifact `trend-store`: each night takes it over from the newest earlier run of `main` that has
one, adds its results and uploads it again. An artifact lives 90 days, so the history ends when no night succeeds in that time. The time of a clean build is in the
store too; `powersharp-eng measure` judges it by `eng/build-budgets.json` and writes it as a result file.

## Environment rules

- Every result records the fields of `EnvironmentInfo` and the commit (FR-NFR-006). Set `POWERSHARP_BENCH_MACHINE` to the profile of
  [machines.md](machines.md); the host name is never recorded.
- Single-threaded benchmarks run with workstation concurrent GC, parallel-scaling ones with server GC; both are recorded (FR-NFR-007).
- Release configuration, latest .NET 10 patch, no debugger or profiler attached, no coverage.
- Machine preparation: see [machines.md](machines.md#preparation).
