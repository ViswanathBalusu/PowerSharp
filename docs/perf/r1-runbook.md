# Runbook of the reference computer R1

R1 is the computer whose times are judged against the absolute budgets of [spec 35](../spec/35-nfr-performance.md) (FR-NFR-001). Its profile is in [machines.md](machines.md). No R1 computer is registered yet.

## Hardware and operating system

- x86-64 desktop computer, 8 performance cores of the Zen 4 or Raptor Lake generation or newer, 32 GB RAM, NVMe SSD.
- Ubuntu 24.04 LTS or newer, server or minimal installation, no desktop environment. Record the image version and the kernel here when the computer is set up.
- Packages: `git`, `power-profiles-daemon`, `util-linux` (for `taskset`), `fonts-liberation`, and the libraries that the .NET runtime needs. The .NET SDK comes from the workflow.
- Nothing else runs on the computer: no container services, no indexing, no second runner.

## Power profile and frequency boost

1. Set the performance profile and keep it after a restart, for example with a systemd unit that runs `powerprofilesctl set performance`.
2. Check: `powerprofilesctl get` prints `performance`. The workflow stops when it does not.
3. Frequency boost stays at the setting of the vendor. The workflow records it in `machine.txt` beside the results. A change of the setting starts a new baseline.

## Core pinning

The benchmark process runs on the performance cores only (FR-NFR-008).

1. List the cores: `lscpu --extended`. On a hybrid processor the performance cores have the higher maximum frequency; on other processors all cores are performance cores.
2. Choose one logical processor of each of the 8 performance cores, so that two benchmarks never share a core through its two threads, for example `0,2,4,6,8,10,12,14`. Check the pairs in `lscpu --extended`: processors with the same `CORE` number are one core.
3. Put the list into the file `.env` of the runner folder: `R1_CORES=0,2,4,6,8,10,12,14`.

## Registering the runner

1. Create a user without administrator rights for the runner and install the GitHub Actions runner for Linux x64 as described in the repository settings, "Actions", "Runners".
2. Give it the label `powersharp-r1`, and run it as a service.
3. Install rustup for the user of the runner, without a toolchain, for the benchmark `native.page.copy`. The job installs the pinned version itself, and leaves the benchmark out when there is no rustup.
4. Set the repository variable `R1_RUNNER` to `true`. The job of `.github/workflows/perf-nightly.yml` is skipped until then.
5. Protect the default branch: the job runs code of the default branch only, and no pull request can start it.

The registration token is entered by the maintainer on the computer. It is not stored in the repository.

## A first run

1. Start the workflow `perf-nightly` by hand.
2. Check `machine.txt` and, in `results.json`, that `machine` is `R1`, that the fields of the environment are filled in and that workstation GC is recorded for single-threaded benchmarks.
3. Note the run, the date and the hardware in [machines.md](machines.md).

## Maintenance

| When | What |
|---|---|
| Monthly | Install system updates and the current runner, restart, and run the workflow by hand. A shift of the results is examined before the next release. |
| Before a release | Run the workflow, and publish the budgets with the values (NFR-NFR-266). |
| After a change of hardware, kernel, firmware or boost setting | Note it in `machines.md` and start a new baseline. |
| When the computer is off | Set `R1_RUNNER` to `false`, so that runs do not wait for it. |
