# Traces

`powersharp-bench --trace <benchmark ID>` runs one benchmark under `dotnet-trace` and writes `artifacts/perf/<ID>.nettrace` with CPU samples
and the GC and contention events of the runtime (FR-NFR-025):

`dotnet run --project benchmarks/PowerSharp.Benchmarks -c Release -- --trace load.pptx.text100`

`dotnet-trace` is an external tool, not a package of this repository. Install it once with `dotnet tool install --global dotnet-trace`.
Open the file in PerfView or Visual Studio, or convert it with `dotnet-trace convert --format Speedscope`.

## Recorded manual run

None yet. The command must be run once on a machine with `dotnet-trace` and its result recorded here (T35.02.08).
