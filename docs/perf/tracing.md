# Traces

`powersharp-bench --trace <benchmark ID>` runs one benchmark and writes `artifacts/perf/<ID>.nettrace` with CPU samples and the GC and
contention events of the runtime (FR-NFR-025):

`dotnet run --project benchmarks/PowerSharp.Benchmarks -c Release -- --trace load.pptx.text100`

Nothing has to be installed. The .NET runtime of the measured process writes the file itself (EventPipe), because the command sets these
variables for it:

| Variable | Value |
|---|---|
| `DOTNET_EnableEventPipe` | `1` |
| `DOTNET_EventPipeConfig` | `Microsoft-DotNETCore-SampleProfiler:0:5,Microsoft-Windows-DotNETRuntime:4001:4` (GC `0x1`, contention `0x4000`, informational) |
| `DOTNET_EventPipeOutputPath` | The file |
| `DOTNET_EventPipeOutputStreaming` | `1`: written during the run, so that no event is lost when the buffer is full |

The same variables trace any other .NET 10 program. The file has the format that `dotnet-trace` writes: open it in PerfView or Visual Studio.
Do not use the times that the benchmark reports for a comparison, because sampling slows it down.

## Recorded manual run

2026-12-25, Apple M2 Max, macOS, .NET 10.0.16, on a computer with other work:

| Command | File | CPU samples | GC events | Contention events |
|---|---:|---|---|---|
| `--trace load.pptx.text100` | 9,977,322 bytes | yes | 1 to 5, 7 to 9, 11, 13, 14, 35, 39, 202, 204, 205 | 81 (start), 91 (stop) |
| `--trace diag.budget.charge.16threads.x16000` | 2,434,306 bytes | yes | the same | 81 (start), 91 (stop) |

The numbers are the IDs of the event types that the file declares. Both files also have the names of the methods (the rundown provider), which
the samples need. No viewer runs on this computer, so the files were read by their format, not opened in PerfView.
