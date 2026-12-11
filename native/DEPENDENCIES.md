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

## Build-, test- and fuzz-only crates

| Crate | Used by | Purpose | License | Approver |
|---|---|---|---|---|
| none | | | | |

Entries expected from later tasks, each to be approved in its own pull request and not yet approved:

| Crate | Task | Purpose |
|---|---|---|
| `cc` | T26.01.05 | Build-only: compiles the C harness of `ps-abi-tests` with the platform C compiler. **Pending approval; not in `Cargo.toml` or `Cargo.lock` yet** (draft entry below) |
| `libfuzzer-sys` | S26.14 | Fuzz-only: the libFuzzer entry point of `ps-fuzz` (separate workspace in `fuzz/`) |

Draft entry for `cc`, to move into the table above in the pull request that adds it and gets it approved:

| Crate | Used by | Purpose | License | Approver |
|---|---|---|---|---|
| `cc` (pinned exact version, `--locked`) | `crates/ps-abi-tests/build.rs`, as a `[build-dependencies]` entry only | Finds the platform C and C++ compiler (gcc, clang, MSVC) and compiles `tests/c-harness/harness.c` and `header_check.cpp` for the ABI conformance tests (TR-NAT-001, TR-NAT-002). Test-only: no shipped library depends on it | MIT OR Apache-2.0 (both on the `deny.toml` allow-list) | pending |

Until it is approved, `build.rs` of `ps-abi-tests` compiles nothing, `tests/c_harness.rs` holds an ignored placeholder, and the
harness is compiled by hand (the header of `harness.c` gives the MSVC and gcc/clang command lines). The `cc` crate runs the
platform compiler during the build; it reads no network and has no runtime effect on the library, but recent versions pull in
small transitive crates (to be verified with `cargo tree` when the version is pinned) that need entries too.

## Tools that are not part of the crate graph

These run in CI and are installed there with `--locked` at a pinned version; they add nothing to a shipped binary.

| Tool | Purpose | Where |
|---|---|---|
| `cargo-deny` | License, advisory, source and ban checks (`deny.toml`) | `.github/workflows/native.yml` |
| `cargo-about` | Renders `THIRD-PARTY-NOTICES.txt` (`about.toml`, `about.hbs`) | `.github/workflows/native.yml` |
