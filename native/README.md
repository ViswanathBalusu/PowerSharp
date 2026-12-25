# PowerSharp native workspace

The optional Rust rendering core. The managed backend is always the reference and the fallback
([ADR-0003](../docs/spec/adr/0003-managed-first-rendering.md)); nothing in the library requires this
code. Specs: [02 platform, build, packaging](../docs/spec/02-platform-build-packaging.md)
(FR-PLT-030..039, FR-PLT-047) and [26 native core](../docs/spec/26-native-core.md). MIT licensed.

How to work on it is in [docs/dev/native.md](../docs/dev/native.md).

## Layout

| Path | What |
|---|---|
| `Cargo.toml` | Workspace root: members `crates/*` and `xtask`, `fuzz` excluded, resolver 3, edition 2024, shared lints, the release profile |
| `rust-toolchain.toml` | Exact stable toolchain, components and targets |
| `.cargo/config.toml` | Cargo settings shared by every build: static C runtime and `/Brepro` on Windows MSVC, `--build-id=sha1` on Linux and Android, pages of 16 KB on Android |
| `size-budget.json` | How large a library may be (FR-NAT-217) |
| `clippy.toml`, `xtask/clippy.toml`, `crates/ps-abi-tests/clippy.toml` | Disallowed methods and types of the core crates (file system, network, processes, environment, clock, platform libm); the other two lift them for the build tool and for the test-only crate, whose build script writes a header |
| `UNSAFE.md` | Every `unsafe` of the shipped code with its reason; `cargo xtask test` writes it and fails when the committed file is out of date (T26.14.06) |
| `Cargo.lock` | Committed; every build and test uses `--locked` |
| `deny.toml`, `about.toml`, `about.hbs`, `THIRD-PARTY-NOTICES.txt` | cargo-deny policy; cargo-about configuration, template and the generated notices |
| `DEPENDENCIES.md` | The zero-runtime-dependency policy and the list of build-, test- and fuzz-only crates |
| `crates/powersharp-render` | `cdylib` + `staticlib` (+ `rlib` for in-workspace tests only), the C ABI facade; the only crate that builds a library for the host |
| `crates/ps-simd`, `crates/ps-geom` | Bottom of the crate graph: no workspace dependencies. `ps-simd` has the pixel kernels: the scalar reference, the NEON, SSE4.1 and AVX2 paths and the choice between them |
| `crates/ps-dl`, `crates/ps-raster`, `crates/ps-image` | Display-list decoder, coverage and compositing, image sampling; depend on the bottom two |
| `crates/ps-paint`, `crates/ps-compose` | Paints; layers, blend modes and effects |
| `crates/ps-abi-tests` | Test-only: C ABI conformance (T26.01.05) |
| `xtask` | Build tool, run as `cargo xtask <command>` (alias in `.cargo/config.toml`): `build`, `test` (also under sanitizers and Miri, [`docs/sanitizers.md`](docs/sanitizers.md)), `fuzz`, `pack`, `gate`, `repro-check` |
| `fuzz` | `ps-fuzz`, the fuzz targets, a separate workspace; [`fuzz/seeds/README.md`](fuzz/seeds/README.md) has the commands |
| `target/` | Build output, git-ignored |

Crate graph (an arrow is "depends on"; acyclic, and `tests/PowerSharp.Eng.Tests/Native` checks the layers):
`ps-dl` -> `ps-geom`; `ps-raster` -> `ps-geom`, `ps-simd` (it also holds the surface views, T26.03.01; the memory `Budget` of T26.03.05 is in `ps-geom`, because the stroker needs it); `ps-image` -> `ps-geom`, `ps-raster`, `ps-simd`; `ps-paint` -> `ps-geom`, `ps-image`,
`ps-raster`; `ps-compose` -> `ps-dl`, `ps-geom`, `ps-image`, `ps-paint`, `ps-raster`, `ps-simd`; `powersharp-render` -> `ps-dl`,
`ps-compose`, `ps-geom`, `ps-image`, `ps-paint`, `ps-raster`.

## Build contract (FR-PLT-032, FR-NAT-001, FR-NAT-002, FR-NAT-004, FR-NAT-005)

- The toolchain is pinned to one exact stable version (currently 1.100.1) with `rustfmt` and `clippy`
  and the targets of the RID table in spec 26 section 6.5. Update the pin only in a reviewed pull
  request.
- Crates use `edition = "2024"` and inherit `[workspace.package]` and `[workspace.lints]`
  (`[lints] workspace = true`). The workspace denies all warnings, `clippy::unwrap_used`, `expect_used`, `panic`,
  `unreachable`, `indexing_slicing`, `undocumented_unsafe_blocks`, `disallowed_methods` and `disallowed_types`, and forbids
  `unsafe_op_in_unsafe_fn`. Unit tests and `#[test]` functions may use `unwrap`, `expect`, `panic!` and indexing
  (`clippy.toml`); an integration test under `tests/` may opt out of the disallowed-method and disallowed-type bans with a
  file-level `#![allow(clippy::disallowed_methods, clippy::disallowed_types)]`, nothing else may.
- The release profile sets `panic = "abort"`, `lto = "fat"`, `codegen-units = 1`, `opt-level = 3`, `strip = "symbols"`,
  `debug = "full"` and `split-debuginfo = "packed"`. Because a panic aborts the host process, no panic may be reachable from
  an ABI function (FR-NAT-032).
- The core has no third-party runtime dependencies (FR-NAT-212); see `DEPENDENCIES.md` before adding one.
- On Windows MSVC the C runtime is linked statically (`.cargo/config.toml`).
- The toolchain has the standard library of tvOS too ([why this one](../docs/native/tvos-toolchain.md)).
- `cargo xtask build` links Linux against glibc 2.17 or musl with cargo-zigbuild, Android with the NDK for pages of 16 KB, and makes a
  static library for iOS, tvOS and Mac Catalyst (FR-NAT-120 to FR-NAT-124). It fails when the library exports more than `ps_get_api`,
  needs a library that not every system has, or is larger than `size-budget.json` allows.

## Threads and SIMD paths (FR-NAT-068, FR-NAT-150..152)

- The commands of a page run one after the other on the calling thread. Each step with many pixels (a fill, a clip mask, a layer, a
  pass of an effect) is cut into bands of 64 rows, or into strips of 16 columns for the vertical passes, which the threads of the
  context take one by one (`ps_raster::bands`, `ps_compose::pool`). A step with few pixels stays on one thread (`LIGHT`, `HEAVY`).
- A kernel exists once as the scalar reference (`ps_simd::scalar`) and once per instruction set. Every path gives the bytes of the
  reference: integer arithmetic, or float operations in the same order. `cargo xtask test` refuses fused multiply-add and
  approximate reciprocals in `ps-simd` (`xtask/src/simd_scan.rs`).
- `PsContextOptions.simd_override` forces a path for tests. The binding sets it from `PS_NATIVE_FORCE_SIMD` only while the AppContext
  switch `PowerSharp.Rendering.Native.AllowForcedSimd` is set.
- `cargo test --release -p powersharp-render --test speed -- --ignored --nocapture` prints the times by path and threads.

## Libraries for tests

Some tests of the binding need a library that is wrong on purpose. Each is built beside the regular one with
`cargo build --release --locked -p powersharp-render --target-dir target/<name> --features <features>`:

| Name | Features | For |
|---|---|---|
| `unsupported` | `test-disable-sweep,test-disable-operators,test-disable-blur` | Pages that go back to the managed rasterizer (T26.09.06, T26.17.04) |
| `abi2` | `test-abi-major-2` | A library that the binding refuses (T26.17.04) |
| `perturb` | `parity-perturb` | The parity suite has to fail (T26.13.01) |

## Reproducible builds (FR-PLT-030, FR-PLT-033)

Two builds of one RID from different checkout paths must produce byte-identical native assets. What makes that so:

- `.cargo/config.toml` holds the machine-independent flags: `/Brepro` (no timestamp in the PE header and debug directory) on
  Windows MSVC and `--build-id=sha1` on Linux and Android.
- `powersharp-eng native-build --rid <rid> --out <dir>` adds, for one build, `--locked`, `--remap-path-prefix` for the
  workspace (to `/powersharp/native`), `CARGO_HOME` and `RUSTUP_HOME`, `SOURCE_DATE_EPOCH` from the commit time and
  `CARGO_INCREMENTAL=0`, and removes `RUSTFLAGS` so that nothing replaces the flags above. The remapping goes in through
  `cargo --config`, which joins it with the flags of `.cargo/config.toml`. `--dry-run` prints the command.
- `powersharp-eng native-double-build --rid <rid>` copies this folder (without `target`) to two folders of different path
  lengths, builds in each and compares the SHA-256 of the asset. When they differ it prints the first differing offset and the
  checkout paths found inside the file. A source line such as `env!("CARGO_MANIFEST_DIR")` embeds the absolute path and is the
  usual cause: `--remap-path-prefix` does not touch it.
- Symbol files (PDB, `.dwp`, `.dSYM`) are not part of the check; only the shipped asset is compared.

```bash
dotnet run --project tools/PowerSharp.Eng -c Release -- native-double-build --rid linux-x64
```

Select the toolchain with `RUSTUP_TOOLCHAIN` as described below when a developer machine does not have every target of
`rust-toolchain.toml` installed.

## Supply chain (FR-PLT-031, FR-PLT-036, FR-PLT-037)

The `native` workflow runs, in this folder:

```bash
cargo deny --locked check --config deny.toml
cargo about generate --manifest-path crates/powersharp-render/Cargo.toml --locked --fail --config about.toml --output-file THIRD-PARTY-NOTICES.txt about.hbs
git diff --exit-code -- THIRD-PARTY-NOTICES.txt
```

The notices cover the shipped library, so `cargo about` scans `crates/powersharp-render` and what it depends on, not the whole
workspace: the build-only crates of the test crate `ps-abi-tests` (`cc` and its two dependencies, see `DEPENDENCIES.md`) never
reach a shipped binary and need no notice.

`deny.toml` allows only MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, Zlib, ISC and Unicode-3.0, denies RustSec advisories
and yanked crates, allows only crates.io as a source, bans crates that do file or network I/O or link system libraries, and
warns on duplicate versions. Regenerate `THIRD-PARTY-NOTICES.txt` with the second command whenever `Cargo.lock` changes.

## Build and test

```bash
cd native
cargo build --release --locked
cargo test --workspace --locked
cargo clippy --workspace --all-targets --locked -- -D warnings
cargo fmt --all --check
```

With `rust-toolchain.toml` present, rustup 1.29 installs every listed target the first time you run
`cargo` or `rustup` in this folder (several GB). To work on the host target only, select the toolchain
explicitly, which overrides the file:

```bash
rustup toolchain install 1.100.1 --profile minimal -c rustfmt -c clippy
RUSTUP_TOOLCHAIN=1.100.1 cargo build --release --locked
```

The release library is `target/release/powersharp_render.dll` on Windows,
`libpowersharp_render.so` on Linux and `libpowersharp_render.dylib` on macOS, plus
`libpowersharp_render.a` / `powersharp_render.lib` for the static library.

## cargo xtask (FR-NAT-006)

`cargo xtask <command>` runs the build tool of `xtask/` from anywhere inside `native/`. It has no third-party
dependencies, never downloads anything and never runs `rustup`; a Rust target or tool that is missing is reported with a
message and you install it. Exit status: 0 success, 1 a check or command failed, 2 usage error, 3 not implemented yet.

| Command | What it does |
|---|---|
| `build --rid <rid> [--out <dir>]` | Builds the release library of a RID, checks its exports, what it needs from the system and its size, and puts it with its symbol file and `size-report.json` into `<dir>/<rid>/` (default `<dir>`: `target/dist`) |
| `test [--rid <rid>] [--bless]` | Checks that `rust-toolchain.toml` pins an exact `1.MINOR.PATCH`, that every crate is on edition 2024 and that no `allow` of `clippy::disallowed_methods` or `clippy::disallowed_types` appears outside a `tests` folder; runs `cargo test --workspace --locked`; builds the release library and checks that it exports only `ps_get_api` (PE export table read directly, `nm -D --defined-only` on Linux and Android, `nm -gU` on macOS; static libraries have no exports and are skipped). `--bless` sets `PS_NATIVE_BLESS=1` for the test processes so that snapshot tests rewrite their expected files, and first derives `tests/fixtures/psdl-malformed` again from the golden files |
| `fuzz --target <name> --seconds <n>` | Runs a fuzz target for n seconds of the processor with the corpus of `fuzz/corpus/<name>`, which it reduces afterwards. Findings go to `target/fuzz/findings` |
| `pack --artifacts <dir> --out <dir>` | Puts the libraries of `<artifacts>/<rid>/`, the notices (cargo-about) and the SBOM of the crates together for `dotnet pack -p:PowerSharpNativeAssets=<out>` |
| `gate --rid <rid>` | Not implemented yet (S26.15), exit 3 |
| `repro-check --rid <rid>` | Not implemented yet (S26.16), exit 3 |

`--rid` takes any RID of the table; for a RID other than the machine's own, the Rust target must already be installed
(`rustup target add <triple>`), and `test` runs the tests of that target through whatever runner the cargo configuration
names. Set `RUSTUP_TOOLCHAIN` as described above when the machine does not have every target of `rust-toolchain.toml`.

## ABI rule

The only export of the library (FR-NAT-003) is

```c
PsStatus ps_get_api(uint16_t major, uint16_t min_minor, const PsApi** out);
```

A binding negotiates the function table with it (spec 26 FR-NAT-020): it succeeds when `major` is the library's ABI major
and `min_minor` is at most its minor, and otherwise returns `PS_ERR_ABI_MISMATCH` without touching `out`. The table
starts with `size`, `abi_major` and `abi_minor`, and `version()` returns `"<crate version>+abi.<major>.<minor>"`. The ABI
version follows SemVer: a major bump is a breaking change, a minor bump only adds table entries (rule in
`crates/powersharp-render/src/api.rs`). The bootstrap probe `psr_abi_version` of the placeholder crate (T02.07.01) was
removed by T26.01.02, so its packing (spec 26 open question 9) no longer applies. Exports are
`#[unsafe(no_mangle)] pub extern "C"` functions only; check the exported symbols of every built library in CI.

## Ownership and hand-off

- This story (S02.07) owns the build-contract files: the toolchain pin, `.cargo/config.toml`, the `Cargo.lock` policy,
  `deny.toml`, `about.toml`, `about.hbs` and the notices file. T26.01.01 owns the crate layout, the lint set and `clippy.toml`.
- S26.01 replaces the contents of the placeholder crate `powersharp-render` with the C ABI skeleton
  (`ps_get_api`, the function table, status codes and `native/include/powersharp_render.h`) and owns
  crate code from then on. T26.01.02 replaced the `psr_abi_version` export with `ps_get_api`; the story does not change the
  build contract, except that the facade crate also builds an `rlib` for in-workspace tests. New crates are added under `crates/` and picked up by `members = ["crates/*"]`.
- A crate that needs a different lint level, profile or toolchain asks for a change to the
  workspace files through this story instead of overriding them locally.
