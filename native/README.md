# PowerSharp native workspace

The optional Rust rendering core. The managed backend is always the reference and the fallback
([ADR-0003](../docs/spec/adr/0003-managed-first-rendering.md)); nothing in the library requires this
code. Specs: [02 platform, build, packaging](../docs/spec/02-platform-build-packaging.md)
(FR-PLT-030..039, FR-PLT-047) and [26 native core](../docs/spec/26-native-core.md). MIT licensed.

## Layout

| Path | What |
|---|---|
| `Cargo.toml` | Workspace root: `members = ["crates/*"]`, resolver 3, edition 2024, shared lints and the release profile |
| `rust-toolchain.toml` | Exact stable toolchain, components and targets |
| `.cargo/config.toml` | Cargo settings shared by every build |
| `Cargo.lock` | Committed; every build and test uses `--locked` |
| `crates/powersharp-render` | `cdylib` + `staticlib`, the C ABI facade |
| `target/` | Build output, git-ignored |

## Build contract (FR-PLT-032)

- The toolchain is pinned to one exact stable version (currently 1.100.1) with `rustfmt` and `clippy`
  and the targets of the RID table in spec 26 section 6.5. Update the pin only in a reviewed pull
  request.
- Crates use `edition = "2024"` and inherit `[workspace.package]` and `[workspace.lints]`
  (`lints.workspace = true`). The workspace denies `unsafe_op_in_unsafe_fn` and all warnings.
- The release profile sets `panic = "abort"`, `lto = "fat"`, `codegen-units = 1` and
  `strip = "symbols"`. Because a panic aborts the host process, no panic may be reachable from an
  ABI function (FR-NAT-032).
- On Windows MSVC the C runtime is linked statically (`.cargo/config.toml`).
- tvOS targets (`aarch64-apple-tvos`, `aarch64-apple-tvos-sim`) are Rust tier 3 and have no prebuilt
  standard library, so they cannot be listed in `rust-toolchain.toml` (spec 26 open question 2).
  Add them with a nightly `-Zbuild-std` job if the decision enables them.
- Reproducibility flags (path remapping, `SOURCE_DATE_EPOCH`, build IDs), Linux glibc 2.17 and musl
  linking, Android/Apple/WebAssembly builds and licence checks are added by the later S02.07 tasks.
  Until then `.cargo/config.toml` holds only what T02.07.01 needs.

## Build and test

```bash
cd native
cargo build --release --locked
cargo test --locked
cargo clippy --locked --all-targets -- -D warnings
cargo fmt --check
```

With `rust-toolchain.toml` present, rustup 1.29 installs every listed target the first time you run
`cargo` in this folder (several GB). To work on the host target only, select the toolchain
explicitly, which overrides the file:

```bash
rustup toolchain install 1.100.1 --profile minimal -c rustfmt -c clippy
RUSTUP_TOOLCHAIN=1.100.1 cargo build --release --locked
```

The release library is `target/release/powersharp_render.dll` on Windows,
`libpowersharp_render.so` on Linux and `libpowersharp_render.dylib` on macOS, plus
`libpowersharp_render.a` / `powersharp_render.lib` for the static library.

## ABI rule

The only export of the placeholder crate is the bootstrap probe

```c
uint32_t psr_abi_version(void);   /* (PS_ABI_MAJOR << 16) | PS_ABI_MINOR, currently 0x00010000 */
```

A binding reads it first, then negotiates the function table with `ps_get_api(major, min_minor, out)`
(spec 26 FR-NAT-020). Its name and signature never change; it is the one symbol every ABI version
exports, and the ABI version it reports follows SemVer: a major bump is a breaking change, a minor
bump only adds table entries. Exports are `#[unsafe(no_mangle)] pub extern "C"` functions only;
check the exported symbols of every built library in CI.

## Ownership and hand-off

- This story (S02.07) owns the workspace-level files: `Cargo.toml`, `rust-toolchain.toml`,
  `.cargo/config.toml`, `Cargo.lock` policy, `deny.toml`, `about.toml` and the notices file.
- S26.01 replaces the contents of the placeholder crate `powersharp-render` with the C ABI skeleton
  (`ps_get_api`, the function table, status codes and `native/include/powersharp_render.h`) and owns
  crate code from then on. It keeps `psr_abi_version` exported and does not change the build
  contract. New crates (`ps-dl`, `ps-geom`, ...) are added under `crates/` and picked up by
  `members = ["crates/*"]`.
- A crate that needs a different lint level, profile or toolchain asks for a change to the
  workspace files through this story instead of overriding them locally.
