# Reference machines

The profiles of [spec 35 section 3.2](../spec/35-nfr-performance.md#32-reference-machines). A run names its profile in
`POWERSHARP_BENCH_MACHINE`.

| ID | Purpose | Description |
|---|---|---|
| R1 | Absolute budgets and release gates | x86-64 desktop, 8 performance cores of the Zen 4 or Raptor Lake generation or newer, 32 GB RAM, NVMe SSD, Ubuntu 24.04 LTS or newer, latest .NET 10 patch |
| R2 | Pull-request relative gates | The CI provider's 4-vCPU Linux x64 runner with 16 GB RAM |
| R3 | ARM reference | 8-core or larger arm64 machine (Apple M-series with macOS, or Neoverse V2 class with Linux) |
| R4 | Tier 3 smoke | Android emulator, iOS simulator, headless browser for `browser-wasm`; ratios only, no absolute budgets |

Budgets are for R1, single-threaded and warm unless a row says otherwise. R3 results are reported against the same budgets for information.
No R1 machine is registered yet; [r1-runbook.md](r1-runbook.md) tells how to set one up (T35.01.03).

## Preparation

For R1 (FR-NFR-008), and as far as the system allows on R3:

1. Use the performance power profile. On Ubuntu: `powerprofilesctl set performance`.
2. Run no other workload: no builds, no tests, no other CI job, no indexing or update jobs.
3. Record whether frequency boost is enabled, with the result files. On Linux with an AMD processor:
   `cat /sys/devices/system/cpu/cpufreq/boost`; with an Intel processor: `cat /sys/devices/system/cpu/intel_pstate/no_turbo` (0 means boost
   is on).
4. Pin the benchmark process to performance cores where the system allows: on Linux, start it with `taskset -c <core list>`.
5. Keep the machine on mains power and let it cool down between suites.

R2 is a shared virtual machine: nothing above can be assumed, which is why R2 only compares runs of the same runner class.
On macOS (R3) the power mode is set in the system settings and processes cannot be pinned to cores.
