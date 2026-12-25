# Native workspace dependencies

Spec: [26 native core](../docs/spec/26-native-core.md) FR-NAT-210..212, [02 platform](../docs/spec/02-platform-build-packaging.md) section 2.3. MIT licensed.

## Policy

- **No third-party runtime dependencies.** The crates in `crates/` depend only on each other and on `std`
  (allocation, slices and threads; `std::fs`, `std::net`, `std::process` and `std::env` are banned by
  `clippy.toml`). A shipped library therefore carries no third-party code and
  [`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt) lists none.
- A third-party crate may be added only when it
  1. is licensed under MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, Zlib, ISC or Unicode-3.0 (`deny.toml`),
  2. does no file or network I/O, spawns no threads outside the context pool and links no system library beyond
     the C runtime (spec 02 section 2.3),
  3. passes `cargo deny check` and `cargo about generate`, and
  4. is entered in the table below in the same pull request, with its purpose, license and approver.
- A crate that is only used by the build, the tests or the fuzz targets never reaches a shipped library, but it
  still needs an entry here, because it runs in the supply chain.
- The graph of `Cargo.lock` is committed and every build uses `--locked`.

`cargo xtask test` compares the tables below with the locked graph (`xtask/src/deps.rs`): it fails for a crate without a row with its version, for a
crate in a library without an approver in the first table, and for a `-sys` crate in a library.

## Runtime crates

None. A crate that is linked into a library, or whose build script runs for one, gets a row here:
`| name version | Used by | Purpose | License | Approver |`.

## Build-, test- and fuzz-only crates

| Crate | Used by | Purpose | License | Approver |
|---|---|---|---|---|
| `cc` 1.14.0 (pinned exact: `cc = "=1.14.0"`, `--locked`) | `crates/ps-abi-tests/build.rs`, as a `[build-dependencies]` entry only (T26.01.05) | Finds the platform C and C++ compiler (gcc, clang, MSVC) and compiles `tests/c-harness/harness.c` and `header_check.cpp` with warnings as errors for the ABI conformance tests (TR-NAT-001, TR-NAT-002). Test-only: no shipped library depends on it. Default features only (`jobserver` and `parallel` are off, so there is no `jobserver` or `libc` crate) | MIT OR Apache-2.0 (both on the `deny.toml` allow-list) | owner, decision D-151 (2026-12-11) |
| `find-msvc-tools` 0.1.18 | `cc` (transitive; locates the MSVC toolchain on Windows hosts) | Build-only, pulled in by `cc` | MIT OR Apache-2.0 | owner, decision D-151 (2026-12-11), as a dependency of `cc` |
| `shlex` 2.0.1 | `cc` (transitive; splits `CFLAGS`-style environment variables) | Build-only, pulled in by `cc` | MIT OR Apache-2.0 | owner, decision D-151 (2026-12-11), as a dependency of `cc` |

Versions and SHA-256 checksums are the ones of [`Cargo.lock`](Cargo.lock), which takes them from the crates.io index (`cc` 1.14.0
`e2c83b04...`, `find-msvc-tools` 0.1.18 `4bdf85a5...`, `shlex` 2.0.1 `f8fadd59...`); the three crates come from crates.io only
(`deny.toml` `[sources]`) and are downloaded only by `cargo` with `--locked`. `cargo tree -p ps-abi-tests -e normal,build` shows
exactly these three below `ps-abi-tests`, and `cargo tree -p powersharp-render` shows none: the crates reach no shipped library,
so `THIRD-PARTY-NOTICES.txt` is generated for `crates/powersharp-render` only (the `native` workflow) and stays empty. The `cc`
crate runs the platform C compiler and reads environment variables and files while the build script runs, which policy item 2
above forbids for a runtime dependency; that is accepted here because it happens on the build machine, in the test build of a
`publish = false` crate, and never in a library.

The fuzz targets in `fuzz/` (T26.14.01) have no third-party crate: `fuzz/src/driver.rs` and `fuzz/src/source.rs` do what `libfuzzer-sys` and
`arbitrary` would, on the pinned stable toolchain. If a target is to run under libFuzzer, both crates need an entry above, as fuzz-only crates.

## Tools that are not part of the crate graph

These run in CI and are installed there with `--locked` at a pinned version; they add nothing to a shipped binary.

| Tool | Purpose | Where |
|---|---|---|
| `cargo-deny` | License, advisory, source and ban checks (`deny.toml`) | `.github/workflows/native.yml` |
| `cargo-about` | Renders `THIRD-PARTY-NOTICES.txt` (`about.toml`, `about.hbs`) | `.github/workflows/native.yml` |
