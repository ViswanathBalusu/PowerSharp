# Sanitizers and Miri

What checks the memory safety of the core at run time, and which tool satisfies which part of the requirements (T26.14.04, T26.14.05, T26.14.07).

| Requirement | Part | Tool | Job of `.github/workflows/native.yml` |
|---|---|---|---|
| TR-NAT-006 | Unit tests and replays of the fuzz inputs under AddressSanitizer and LeakSanitizer | `cargo xtask test --sanitize address` | `address-sanitizer` |
| TR-NAT-006 | Crates with `unsafe` code under Miri | `cargo xtask test --miri` | `miri` |
| NFR-NFR-178 | ABI tests under AddressSanitizer | `cargo xtask test --sanitize address` for `ps-abi-tests`, its C harness and the ABI tests of `powersharp-render`; then the tests of the binding with a library that has the checks | `address-sanitizer` |
| NFR-NFR-178 | Undefined behaviour | Miri. rustc has no UndefinedBehaviorSanitizer, and Miri finds more in Rust code: broken aliasing and provenance, races, and values that were never written | `miri` |

ThreadSanitizer has a job of its own, `thread-sanitizer` (T26.10.05).

## Running them

Both need the nightly toolchain that `RUST_NIGHTLY` names in the workflow. xtask installs nothing.

```bash
rustup toolchain install nightly-2026-12-01 --profile minimal --component rust-src --component miri
```

```bash
cd native
RUSTUP_TOOLCHAIN=nightly-2026-12-01 cargo xtask test --sanitize address
```

```bash
cd native
RUSTUP_TOOLCHAIN=nightly-2026-12-01 cargo xtask test --miri
```

- AddressSanitizer runs on linux-x64 with clang, because LeakSanitizer does not work on the other systems of the core. The library is in
  `target/asan`, apart from the regular one.
- The replays run every file of `fuzz/seeds/<target>` once, for `decode` also the golden and the malformed display lists, and the files of
  `fuzz/corpus/<target>` when a corpus of the nightly campaign was put there. Then every target runs 5,000 new inputs, which are the same in
  every run: a target without a finding has no seeds.
- A report ends only the program that made it. The command runs the others too and fails at the end, so one run shows all reports.
- The functions and lines in a report come from `llvm-symbolizer`, which is taken from the LLVM of the clang on the path, or from
  `ASAN_SYMBOLIZER_PATH`.
- On GitHub `eng/ci/annotate.sh` repeats the reports as annotations, without the frames of the standard library. The summary of the job has
  what does not fit there.
- Miri runs the scalar kernels: `ps_simd::detect` finds no instruction set there. Its list of crates is checked against the sources, so a crate
  that gets its first `unsafe` has to be added to `xtask/src/miri.rs`.
- Miri skips `ps-abi-tests`, which calls the C harness.

## Where the kernels are checked

The SIMD kernels do not run under Miri. AddressSanitizer runs those of the processor, and their tests compare them with the scalar ones on rows
of every length up to 257 at every place.

## Before a release

`.github/workflows/_native-gate.yml` refuses a release unless both jobs passed for the same tree of `/native`.
