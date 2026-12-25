# E26 — Rust native rendering core

- Status: todo
- Milestones: M3, M4, M5, M6, M7
- Priority: P1
- Spec: [26-native-core.md](../spec/26-native-core.md)
- Depends on: E02, E03, E25, E36
- Goal: An optional Rust rasterizer behind a versioned C ABI renders display lists with the algorithms of chapter 25, byte-identical to the managed backend wherever those algorithms are exact and always within the 03 §7 parity tolerance; it is built reproducibly and license-checked for every native RID, falls back to the managed backend with diagnostics PS2601–PS2605 whenever it is missing, mismatched or fails, and is enabled by default only on RIDs that pass the 1.5× enablement gate.

## Scope

In scope: the crates of spec 26 §3.1 inside the `/native` workspace that S02.07 creates; the C ABI (`ps_get_api`, the `PsApi` function table, status codes, opaque handles, borrowed buffers, image and glyph-outline callbacks, cancellation, limits, threading and the no-panic rule) and its hand-maintained header; the PSDL decoder; the raster pipeline of chapter 25 §6–7 (flattening, coverage, fill rules, clips, strokes, glyphs, paints, image sampling, layers, blend modes, soft masks, effects, raster islands), the sweep gradients and Porter-Duff composite operators that chapter 03 adds for `COLR` v1 colour glyphs (S03.14), and the `resample` and `blur` entry points; band and tile parallelism; SIMD kernels with runtime dispatch; the `PowerSharp.Rendering.Native` binding (probing, loading, fallback, pinned surfaces, callbacks, context pooling, status API); per-RID builds; ABI conformance, kernel-fixture, parity, fuzzing, sanitizer, Miri and smoke testing; the enablement gate; supply-chain policy, reproducibility, packaging, signing and size budgets; backend reporting for agent-facing renders; user and contributor guides.

Out of scope: text shaping, layout and font parsing (E12, ADR-0003); scene construction (E24); the managed PSDL encoder, golden files and conformance scenes (S03.10, S03.12); raster sizing, post-processing and file encoders, which stay managed so outputs are byte-identical with or without the core (E25, FR-RAS-305); the workspace build contract, toolchain pin, CI matrix plumbing, `native` workflow skeleton and base package layout (S02.07, S02.06), which E26 extends rather than replaces; the chapter 35 benchmark suite (E35) and the parity harness (S36.07), which E26 consumes. Native image decoding (FR-NAT-071) is limited to a recorded decision (spec 26 open question 3).

## Exit criteria

1. ABI conformance (TR-NAT-001, TR-NAT-002) passes from Rust and from the C harness built with each platform's C compiler on every P0 and P1 RID: version negotiation, struct-size handling, null and invalid arguments, every status code, `last_error` and the layout baseline.
2. Every shared golden `.psdl` file decodes and every malformed fixture returns its expected status (TR-NAT-003).
3. The parity job passes the 03 §7 tolerance on every native RID, and the S03.12 conformance scenes render within tolerance and exactly for integer-exact scenes (TR-NAT-004, RR-NAT-002, RR-NAT-003).
4. Every cargo-fuzz target ran at least one CPU hour in the nightly runs of the release's native source commit with no crash, panic, hang or limit violation, and the AddressSanitizer, LeakSanitizer and Miri jobs are green (TR-NAT-005, TR-NAT-006).
5. The release workflow's double build is byte-identical for every RID it ships (TR-NAT-007), and `cargo-deny` and `cargo-about` pass on every change under `/native` (TR-NAT-013).
6. The package smoke test renders a slide with the core on Windows, Linux glibc and musl, macOS, an Android emulator, the iOS simulator and Mac Catalyst (TR-NAT-008).
7. Fallback tests for a missing library, a wrong ABI version, a context failure, an unsupported command and a cancelled render produce PS2601, PS2602, PS2603, PS2604 and `OperationCanceledException` respectively, with managed output wherever a page is rendered (TR-NAT-009).
8. Forced SIMD paths and 1, 2, 3 and 8 threads produce byte-identical surfaces (TR-NAT-010, TR-NAT-011).
9. `native/gate/<rid>.json` records the gate decision for every RID the release enables, and `NativeMode.Auto` follows the generated gate table (TR-NAT-012, FR-NAT-191..194).
10. With `NativeMode.Disabled`, and with the native library absent, every managed test suite passes unchanged.

## Stories

### S26.01 — Cargo workspace and C ABI skeleton

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T02.07.01
- Spec: FR-NAT-001..006, FR-NAT-020..024, FR-NAT-033, FR-NAT-212, FR-NAT-243
- Story: As the native-core implementer, I want the crate layout, lint policy, versioned function table, status codes, opaque handles, header and xtask commands in place, so that every later native story adds behaviour behind a stable, tested C ABI.
- Acceptance criteria:
  1. `cargo build --release --locked` in `native/` produces `powersharp_render` as `cdylib` and `staticlib`, and the dynamic library exports only `ps_get_api`.
  2. `ps_get_api(1, 0, &out)` returns `PS_OK` with a table whose `size`, `abi_major` and `abi_minor` match the header; any other major, or a minimum minor above 0, returns `PS_ERR_ABI_MISMATCH` and leaves `out` unchanged.
  3. Every table function returns a status of spec 26 §6.2 (release functions return nothing), stores a UTF-8 message readable with `last_error` on error, and destroy and release functions accept null.
  4. The C harness compiles against `native/include/powersharp_render.h` with the platform C compiler and negotiates the ABI on linux-x64, osx-arm64 and win-x64.
  5. `cargo xtask build`, `test`, `pack`, `gate` and `repro-check` exist, and `cargo clippy --workspace --all-targets -- -D warnings` passes with the lints of FR-NAT-004 and FR-NAT-005 active.

#### T26.01.01 — Workspace, toolchain, profiles and lints

- Status: done
- Estimate: M
- Depends on: T02.07.01
- Spec: FR-NAT-001, FR-NAT-002, FR-NAT-004, FR-NAT-005, FR-NAT-212, FR-NAT-243
- Files: native/Cargo.toml, native/rust-toolchain.toml, native/clippy.toml, native/xtask/clippy.toml, native/crates/powersharp-render/Cargo.toml, native/crates/ps-dl/Cargo.toml, native/crates/ps-geom/Cargo.toml, native/crates/ps-raster/Cargo.toml, native/crates/ps-paint/Cargo.toml, native/crates/ps-image/Cargo.toml, native/crates/ps-compose/Cargo.toml, native/crates/ps-simd/Cargo.toml, native/crates/ps-abi-tests/Cargo.toml, native/crates/*/src/lib.rs, native/DEPENDENCIES.md
- Done when: The workspace of T02.07.01 contains the crates of spec 26 §3.1, all on edition 2024 (`xtask` at `native/xtask`; `ps-fuzz` at `native/fuzz` as a separate cargo-fuzz workspace listed in `exclude`), with acyclic crate dependencies: ps-simd and ps-geom at the bottom, then ps-dl, ps-raster and ps-image, then ps-paint, ps-compose and powersharp-render; the release profile adds `opt-level = 3`, `debug = "full"` and `split-debuginfo = "packed"` to the S02.07 settings; `[workspace.lints]` denies `clippy::unwrap_used`, `clippy::expect_used`, `clippy::panic`, `clippy::unreachable`, `clippy::indexing_slicing` and `clippy::undocumented_unsafe_blocks` and forbids `unsafe_op_in_unsafe_fn`, and every core crate sets `[lints] workspace = true`; `native/clippy.toml` bans through `disallowed-methods` and `disallowed-types` the items of `std::fs`, `std::net`, `std::process` and `std::env`, `Instant::now`, `SystemTime::now` and the platform-libm float functions (`exp`, `ln`, `powf`, `sin`, `cos`, `tan`, `atan2`, `mul_add` on `f32` and `f64`), so kernels must use the deterministic math of T26.05.01; integration tests under `tests/` may opt out with a file-level `allow`; `native/xtask/clippy.toml` lifts the I/O bans for the build tool; `DEPENDENCIES.md` states the zero-runtime-dependency policy and lists every build-, test- or fuzz-only crate with purpose, license and approver.
- Tests: `cargo clippy --workspace --all-targets --locked -- -D warnings` passes in the `native` workflow; a branch that adds `std::env::var` and `.unwrap()` to ps-raster fails with `disallowed_methods` and `unwrap_used` (link recorded in the PR).

#### T26.01.02 — ps_get_api and function table

- Status: done
- Estimate: M
- Depends on: T26.01.01
- Spec: FR-NAT-003, FR-NAT-020, FR-NAT-021, FR-NAT-022, FR-NAT-033
- Files: native/crates/powersharp-render/Cargo.toml, native/crates/powersharp-render/src/lib.rs, native/crates/powersharp-render/src/api.rs, native/crates/powersharp-render/src/abi_types.rs, native/crates/powersharp-render/src/version.rs, tests/PowerSharp.Rendering.Native.Tests/AbiVersionTests.cs
- Done when: `#[unsafe(no_mangle)] pub unsafe extern "C" fn ps_get_api(major: u16, min_minor: u16, out: *mut *const PsApi) -> PsStatus` replaces the S02.07 placeholder export; `abi_types.rs` defines every `#[repr(C)]` struct of spec 26 §3.2 plus `PsRenderParams` (size, flags with `PS_RENDER_ANTIALIAS` and `PS_RENDER_TRANSPARENT_BACKGROUND`, device transform as six `f32`, interpolation override) and `PsIslandParams` (size, flags with `PS_ISLAND_INCLUDE_BACKDROP`, layer command index, island device transform) as spec 26 §3.2 defines them, plus the trailing `PsRenderResult` out-parameter of `render_page` and `render_island`; the returned `'static` table has `size = size_of::<PsApi>()`, `abi_major` 1, `abi_minor` 0 and every function of the sketch, with rendering entries returning `PS_ERR_UNSUPPORTED` until later stories implement them; a major other than 1 or a `min_minor` above 0 returns `PS_ERR_ABI_MISMATCH` without writing `out`, and a null `out` returns `PS_ERR_INVALID_ARGUMENT`; the table and the CPU feature set are the only statics (no `static mut`, no `thread_local!`); `version()` returns a static NUL-terminated `"<crate version>+abi.1.0"`; crate types are `cdylib`, `staticlib` and `rlib` (the last only for in-workspace tests); a module comment in `api.rs` states the FR-NAT-022 minor/major rule.
- Tests: native/crates/powersharp-render/tests/get_api.rs (negotiation matrix: (1, 0) succeeds; (0, 0), (2, 0) and (1, 1) fail with a sentinel `out` left unchanged; null `out`; table `size` and non-null entries); tests/PowerSharp.Rendering.Native.Tests/AbiVersionTests.cs loads the built library on linux-x64 and win-x64 and reads `abi_major`, `abi_minor` and `version()`.

#### T26.01.03 — Status codes and last_error

- Status: done
- Estimate: S
- Depends on: T26.01.02
- Spec: FR-NAT-023, FR-NAT-032, FR-NAT-033
- Files: native/crates/powersharp-render/src/status.rs, native/crates/powersharp-render/src/error.rs, native/crates/powersharp-render/src/ffi.rs, native/crates/powersharp-render/src/api.rs
- Done when: `PsStatus` constants 0 and −1 to −10 match spec 26 §6.2 by name and value; an internal `Error` enum maps one-to-one onto the negative codes and carries a UTF-8 message; every ABI function body runs through one `ffi::entry` helper that turns `Result<T, Error>` into a status and, when a context is passed, stores the message in that context's error slot (the most recent failure wins; successes leave it unchanged); `last_error(ctx, buffer, capacity)` returns the message length in bytes, copies at most `capacity − 1` bytes cut at a UTF-8 character boundary plus a NUL, writes nothing when `buffer` is null or `capacity` is 0, and for a null `ctx` reports the fixed text `"no context"`, because `ps_get_api` and `context_create` have no context to hold a message and FR-NAT-033 forbids global error state (gap reported); the helper code contains no `panic!`, `unwrap`, `expect` or indexing.
- Tests: native/crates/powersharp-render/tests/status.rs (each `Error` variant maps to its code; `last_error` with capacity 0, 1, exact length, length + 1 and larger; truncation inside a three-byte UTF-8 character; null buffer returns the length; the slot keeps the latest failure across a later success; null context text).

#### T26.01.04 — Handle lifecycle

- Status: done
- Estimate: S
- Depends on: T26.01.03
- Spec: FR-NAT-024, FR-NAT-021, FR-NAT-025
- Files: native/crates/powersharp-render/src/context.rs, native/crates/powersharp-render/src/display_list.rs, native/crates/powersharp-render/src/handles.rs, native/crates/powersharp-render/src/api.rs
- Done when: `context_create` rejects a null `options` or `out`, or an `options.size` below the 1.0 size, with `PS_ERR_INVALID_ARGUMENT`, reads only the 1.0 fields of a larger struct, and returns a heap-allocated opaque `PsContext` holding the error slot and the limits; `display_list_load` returns an opaque `PsDisplayList` that owns its data (until S26.02 it checks the `PSDL` magic and keeps a copy reserved with `try_reserve_exact`; no pointer to the caller's bytes survives the call); both handle kinds start with a distinct 64-bit type tag checked on entry, so a list passed as a context, or a context passed as a list, returns `PS_ERR_INVALID_ARGUMENT`; `context_destroy(NULL)` and `display_list_release(NULL)` are no-ops.
- Tests: native/crates/powersharp-render/tests/handles.rs (create and destroy 10,000 contexts and lists with a counting global allocator that returns to zero live bytes; null destroy and release; undersized options rejected; an options struct 64 bytes larger with non-zero trailing bytes accepted; wrong-kind handles rejected; the caller's buffer overwritten after `display_list_load` does not change the loaded list).

#### T26.01.05 — Header and C harness skeleton

- Status: done
- Estimate: M
- Depends on: T26.01.04
- Spec: FR-NAT-021, TR-NAT-001, TR-NAT-002
- Files: native/include/powersharp_render.h, native/tests/c-harness/harness.c, native/tests/c-harness/tap.h, native/crates/ps-abi-tests/build.rs, native/crates/ps-abi-tests/src/lib.rs, native/crates/ps-abi-tests/tests/c_harness.rs, native/crates/ps-abi-tests/tests/layout.rs, native/crates/ps-abi-tests/baseline/layout-ptr64.txt, native/crates/ps-abi-tests/baseline/layout-ptr32.txt, native/DEPENDENCIES.md
- Done when: The hand-maintained header declares `PS_ABI_MAJOR`, `PS_ABI_MINOR`, every status, flag and format constant, every struct, the `PsApi` table and `ps_get_api` with `PS_EXPORT` (`__declspec(dllimport)` on Windows unless `PS_STATIC` is defined, default visibility elsewhere) and `extern "C"` guards, and compiles warning-free as C11 and C++17 under `-Wall -Wextra -Werror` and `/W4 /WX`; the two layout baselines list `struct.field offset size align` for every field on 64-bit and 32-bit pointer targets, and `layout.rs` checks the Rust definitions against the baseline of the build target with `size_of`, `align_of` and `offset_of!`; `build.rs` compiles `harness.c` with the platform C compiler through the build-only `cc` crate (recorded in DEPENDENCIES.md); the harness negotiates the ABI, creates and destroys a context, prints TAP lines and returns its failure count, which `c_harness.rs` asserts is zero.
- Tests: native/crates/ps-abi-tests/tests/c_harness.rs and native/crates/ps-abi-tests/tests/layout.rs run in the `native` workflow with gcc on linux-x64, clang on osx-arm64 and MSVC on win-x64.

#### T26.01.06 — xtask skeleton

- Status: done
- Estimate: M
- Depends on: T26.01.02
- Spec: FR-NAT-006, FR-NAT-001, FR-NAT-003
- Files: native/.cargo/config.toml, native/xtask/Cargo.toml, native/xtask/src/main.rs, native/xtask/src/cli.rs, native/xtask/src/rids.rs, native/xtask/src/build.rs, native/xtask/src/test.rs, native/xtask/src/exports.rs, native/xtask/src/pack.rs, native/xtask/src/gate.rs, native/xtask/src/repro.rs, .github/workflows/native.yml
- Done when: `.cargo/config.toml` aliases `xtask` to `run --package xtask --`; the CLI parses `build --rid <rid> [--out <dir>]`, `test [--rid <rid>] [--bless]`, `pack --artifacts <dir> --out <dir>`, `gate --rid <rid>` and `repro-check --rid <rid>` and exits 2 with usage on unknown commands or missing arguments; `rids.rs` holds the RID → Rust target → artifact table of spec 26 §6.5; `build` runs `cargo build --release --locked --target <triple> -p powersharp-render` and copies the §6.5 artifact to `<out>/<rid>/`; `test` runs `cargo test --workspace --locked`, checks that `rust-toolchain.toml` pins an exact `1.MINOR.PATCH` channel, that every crate in `cargo metadata` uses edition 2024 and that no `allow(clippy::disallowed_methods)` or `allow(clippy::disallowed_types)` appears outside `tests/` directories, and runs the export check (only `ps_get_api` among the defined exported symbols of the dynamic library, read with `nm -D --defined-only`, `nm -gU` or `dumpbin /exports`); `pack`, `gate` and `repro-check` exit 3 with "not implemented" until S26.16 and S26.15 fill them; the `native` workflow calls `cargo xtask build` and `cargo xtask test`.
- Tests: Unit tests in native/xtask/src/rids.rs (every row of spec 26 §6.5) and native/xtask/src/cli.rs (arguments of each command; unknown command and missing `--rid` exit 2); a branch exporting a second `#[unsafe(no_mangle)]` function fails the export check (link recorded).

### S26.02 — Display-list binary decoder

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S26.01, T03.10.05
- Spec: FR-NAT-060, FR-NAT-240..241, SR-NAT-001..005, FR-DLS-083, FR-DLS-087, TR-DLS-001, FR-NAT-075
- Story: As the native-core implementer, I want a validating decoder for the PSDL binary format, so that the rasterizer only sees well-formed display lists and malformed bytes fail with a status instead of undefined behaviour.
- Acceptance criteria:
  1. Every golden file under `tests/fixtures/psdl/` loads through `display_list_load` with `PS_OK`, and its canonical dump matches the committed snapshot.
  2. Every malformed fixture returns its expected status, and truncating or bit-flipping a golden file never panics or reads outside the buffer.
  3. A different major version returns `PS_ERR_UNSUPPORTED_VERSION`; a newer minor version with unknown optional sections and zero-valued unknown trailing fields decodes, and one whose unknown fields carry values returns `PS_ERR_UNSUPPORTED`.
  4. Size-arithmetic overflow returns `PS_ERR_LIMIT` and allocation failure `PS_ERR_OUT_OF_MEMORY`.
  5. Sweep-gradient paints and layer composite operators of the T03.14.05 format decode.

#### T26.02.01 — Header, section table and version checks

- Status: done
- Estimate: S
- Depends on: T26.01.01
- Spec: SR-NAT-001, SR-NAT-002, FR-NAT-240, FR-DLS-082, FR-DLS-086
- Files: native/crates/ps-dl/src/lib.rs, native/crates/ps-dl/src/reader.rs, native/crates/ps-dl/src/header.rs, native/crates/ps-dl/src/error.rs
- Done when: A bounds-checked little-endian `Reader` over `&[u8]` (only `get`, `split_at_checked` and `from_le_bytes`; no `unsafe`, no indexing) parses magic `PSDL`, major and minor `u16`, flags `u32`, section count `u32` and the section table of (kind `u32`, flags `u32`, offset `u64`, length `u64`) entries defined in docs/formats/psdl.md; a wrong magic returns `Decode`, a major other than 1 `UnsupportedVersion`, and any minor is accepted; section offsets must be 8-byte aligned, lie inside the buffer after the table and not overlap, else `Decode` with the section index and byte offset; unknown optional sections are skipped and unknown required ones rejected; records whose stride exceeds the size this decoder knows are read up to the known fields, and their unknown trailing fields are ignored when all their bytes are zero, while a non-zero unknown trailing field returns `Unsupported`, so a field a newer encoder adds with meaning (such as the T03.14.05 layer operator) makes the page fall back to the managed backend instead of being silently ignored (FR-NAT-075, SR-NAT-001; encoders write new fields' defaults as zero).
- Tests: native/crates/ps-dl/tests/header.rs (hand-built minimal list; wrong magic; major 0 and 2; minor 65535; unaligned, out-of-range, overlapping and table-overlapping sections; unknown optional section skipped; unknown required section rejected; larger record stride read correctly; truncation at every byte of the header and table).

#### T26.02.02 — Strings, paths, strokes and paints

- Status: done
- Estimate: M
- Depends on: T26.02.01
- Spec: SR-NAT-003, FR-NAT-241, FR-NAT-060
- Files: native/crates/ps-dl/src/model.rs, native/crates/ps-dl/src/strings.rs, native/crates/ps-dl/src/paths.rs, native/crates/ps-dl/src/strokes.rs, native/crates/ps-dl/src/paints.rs, native/crates/ps-dl/src/alloc.rs
- Done when: Strings are validated with `core::str::from_utf8`; paths decode verb bytes and `f32` point pairs, and the points each verb consumes (move 1, line 1, quad 2, cubic 3, close 0) must sum to the point count; strokes decode width, joins, caps, miter limit, dash array, dash offset and `CapsOnDashes`; paints decode solid, linear, radial, rectangle, shape, pattern and image paints with transforms, extend modes, interpolation spaces, alpha modes, stops and tile parameters; values the builder never emits (FR-DLS-013: non-finite numbers, negative widths, odd or non-positive dash arrays, empty or unsorted stops) return `Decode`, and an unknown paint kind or enum value returns `Unsupported` in a list whose minor version is above the decoder's and `Decode` otherwise; every count × record size and offset sum uses `checked_mul` and `checked_add`, returning `Limit` on overflow, and every buffer is reserved with `try_reserve_exact`, returning `OutOfMemory` on failure.
- Tests: native/crates/ps-dl/tests/resources.rs (one hand-built record per kind; verb/point mismatch; invalid UTF-8; NaN coordinate; odd dash count; out-of-range enum; unsorted stops; count × size overflow gives `Limit`; a test allocator that fails the next allocation gives `OutOfMemory`).

#### T26.02.03 — Images, glyph outlines, glyph runs, sub-lists and annotations

- Status: done
- Estimate: M
- Depends on: T26.02.02
- Spec: SR-NAT-003, FR-NAT-060, FR-DLS-084
- Files: native/crates/ps-dl/src/images.rs, native/crates/ps-dl/src/glyphs.rs, native/crates/ps-dl/src/sublists.rs, native/crates/ps-dl/src/annotations.rs, native/crates/ps-dl/src/model.rs
- Done when: Image entries decode the `u32` handle resolved later through `get_image`, the intrinsic pixel size and, for vector images, the sub-list reference; glyph-outline entries map outline IDs either to embedded paths or to outlines requested through `get_glyph_outline`, whichever form docs/formats/psdl.md defines (spec 03 §8 and T03.10.03 embed outline paths, FR-NAT-028 fetches them by callback; both forms are accepted and the gap is reported); glyph runs decode outline references, per-glyph 2 × 3 transforms, the synthetic-bold stroke width, fill and stroke references and vertical flags; the optional glyph-run-info section is skipped; sub-lists decode command ranges and must form an acyclic graph with `DrawList` depth at most 32 (FR-DLS-015); links, tags, artifacts and element annotations are kept only as no-op records; every index into another section is range-checked.
- Tests: native/crates/ps-dl/tests/references.rs (dangling image, outline, paint, stroke and sub-list indices; a two-node sub-list cycle; depth 33 rejected and 32 accepted; glyph-run-info skipped; embedded and callback outline forms both decode).

#### T26.02.04 — Command stream validation and feature set

- Status: done
- Estimate: S
- Depends on: T26.02.03
- Spec: SR-NAT-004, FR-NAT-060, FR-NAT-073
- Files: native/crates/ps-dl/src/commands.rs, native/crates/ps-dl/src/validate.rs, native/crates/ps-dl/src/features.rs
- Done when: Commands decode as opcode `u8` plus the payload of the docs/formats/psdl.md opcode table; scoped commands (transform, clip, glyph clip, layer, tag, artifact, element) must pop the innermost open scope of the same kind, and every page and sub-list must end balanced, else `Decode` with the command index; resource references and layer parameters (opacity in [0, 1], non-negative radii, finite angles) are validated; an unknown opcode returns `Unsupported` when the list's minor version is above the decoder's, so the binding renders that page with the managed backend, and `Decode` otherwise; validation records the set of opcodes, paint kinds, blend modes, mask kinds and effects the list uses, for the unsupported-feature check of T26.09.06.
- Tests: native/crates/ps-dl/tests/commands.rs (each opcode with a minimal payload; pop without push; pop of the wrong kind; scope left open at page and sub-list end; unknown opcode at minor 0 gives `Decode` and at minor 1 `Unsupported`; recorded feature set of a mixed list).

#### T26.02.05 — Golden files and the load entry point

- Status: done
- Estimate: S
- Depends on: T26.02.04, T26.01.04
- Spec: SR-NAT-005, TR-NAT-003, FR-NAT-060, TR-DLS-001
- Files: native/crates/ps-dl/src/dump.rs, native/crates/ps-dl/tests/golden.rs, native/crates/ps-dl/tests/golden/*.dump.txt, native/crates/powersharp-render/src/display_list.rs, native/crates/powersharp-render/tests/load.rs
- Done when: `display_list_load` runs the decoder in place of the S26.01 magic check and maps `Decode`, `UnsupportedVersion`, `Unsupported`, `Limit` and `OutOfMemory` to their statuses, with the section, command index and byte offset in `last_error`; every `tests/fixtures/psdl/*.psdl` golden file of S03.10 decodes with `PS_OK` (a golden that uses constructs of a newer PSDL minor, such as the sweep-and-operator file of T03.14.05 before T26.02.07, must return `PS_ERR_UNSUPPORTED` instead), and its canonical dump (section sizes, resource counts, opcodes indented by scope depth, floats as hexadecimal bit patterns) matches a committed `.dump.txt` that only `cargo xtask test --bless` rewrites; a golden file without a dump, or a dump without a golden file, fails the test; three scenes (one path, one linear gradient, one glyph run) also have hand-written assertions on decoded field values.
- Tests: native/crates/ps-dl/tests/golden.rs; native/crates/powersharp-render/tests/load.rs (status and `last_error` text through the ABI for one golden and one malformed file).

#### T26.02.06 — Malformed inputs and mutation sweep

- Status: done
- Estimate: S
- Depends on: T26.02.05
- Spec: FR-NAT-240, FR-NAT-241, TR-NAT-003, FR-DLS-083
- Files: native/tests/fixtures/psdl-malformed/*.psdl, native/tests/fixtures/psdl-malformed/expected.txt, native/crates/ps-dl/tests/malformed.rs, native/xtask/src/fixtures.rs
- Done when: At least 40 malformed files (each header field, a count overflow in each section kind, dangling references, unbalanced scopes, invalid UTF-8, non-finite floats, an unknown required section, an unknown opcode at a newer minor) are derived from golden files by `cargo xtask test --bless` and listed in `expected.txt` with their expected status; every golden file truncated at each byte offset, and every golden file under 4 KB with each single bit flipped, decodes to a defined status without panicking in the dev profile with overflow checks on.
- Tests: native/crates/ps-dl/tests/malformed.rs (expected status per file; truncation and bit-flip sweeps).

#### T26.02.07 — Sweep-gradient paints and layer composite operators

- Status: done
- Estimate: S
- Depends on: T26.02.05, T03.14.05
- Spec: FR-DLS-087, FR-DLS-038, FR-DLS-047, SR-NAT-003, SR-NAT-005
- Files: native/crates/ps-dl/src/paints.rs, native/crates/ps-dl/src/commands.rs, native/crates/ps-dl/src/features.rs, native/crates/ps-dl/src/header.rs, native/crates/ps-dl/tests/sweep_composite.rs, native/crates/ps-dl/tests/golden/*.dump.txt
- Done when: The decoder's known PSDL minor becomes the one T03.14.05 introduces; it decodes the sweep-gradient paint kind (center, start and end angles in radians, stops, extend, interpolation space and transform, with non-finite values returning `Decode`) and the layer operator field (the 13 operators of FR-DLS-047, out-of-range values returning `Decode`, `SourceOver` for layer records of older minors); the feature set records sweep paints and every operator other than `SourceOver`, which the rasterizer reports as `PS_ERR_UNSUPPORTED` until S26.19 implements them; the T03.14.05 golden file decodes with `PS_OK` and its dump is blessed, and the older golden files decode unchanged.
- Tests: native/crates/ps-dl/tests/sweep_composite.rs (hand-built records for each extend mode and each operator; an out-of-range operator and a NaN angle give `Decode`; a layer record of the older minor defaults to `SourceOver`; the recorded feature set of a list with both); native/crates/ps-dl/tests/golden.rs over the new golden file.

### S26.03 — Buffers, callbacks, cancellation and threading contract

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S26.01
- Spec: FR-NAT-025..032, FR-NAT-072, FR-NAT-242
- Story: As the binding implementer, I want the ownership, callback, cancellation, limit and threading rules of the ABI implemented and tested before the rasterizer exists, so that the managed side can rely on them from the first rendered page.
- Acceptance criteria:
  1. A call writes only inside the rows and columns a `PsSurfaceDesc` describes; guard bytes and row padding stay untouched.
  2. `get_image` runs at most once per (image ID, size) per call and is always paired with `release_image`, including on error and cancellation; `get_glyph_outline` runs once per outline per context.
  3. Callbacks run only on the calling thread, before any worker thread starts.
  4. A set `cancel_flag` ends the call within 10 ms with `PS_ERR_CANCELLED`.
  5. Limit violations return `PS_ERR_LIMIT` before allocating, allocation failures return `PS_ERR_OUT_OF_MEMORY`, and concurrent use of one context is rejected.

#### T26.03.01 — Surface and image descriptors

- Status: done
- Estimate: S
- Depends on: T26.01.04
- Spec: FR-NAT-025, FR-NAT-026
- Files: native/crates/ps-raster/src/surface.rs, native/crates/powersharp-render/src/surface.rs, native/crates/powersharp-render/src/api.rs
- Done when: `PsSurfaceDesc` and `PsImageDesc` are validated on entry: format `PS_FORMAT_RGBA8_PREMUL` (value 1, the only 1.0 format), non-null pixels unless width or height is 0, `stride ≥ width × 4`, and the extent `(height − 1) × stride + width × 4` computed with checked arithmetic (overflow gives `PS_ERR_LIMIT`, anything else invalid gives `PS_ERR_INVALID_ARGUMENT`); the raw pointer is converted once, in one `unsafe` block with a `SAFETY:` comment, into a `SurfaceMut<'call>` or `ImageRef<'call>` whose rows are slices of exactly `width × 4` bytes, so kernels cannot address padding, other rows or the memory after the call returns.
- Tests: native/crates/ps-raster/tests/surface.rs (rows over a buffer with 64 guard bytes before, 12 padding bytes per row and 64 after: filling every row leaves guards and padding unchanged); native/crates/powersharp-render/tests/surface_args.rs (null pixels, stride below `width × 4`, unknown format and overflowing extent through `render_page`).

#### T26.03.02 — Image callbacks and the prefetch phase

- Status: done
- Estimate: M
- Depends on: T26.03.01, T26.02.05
- Spec: FR-NAT-027, FR-NAT-029, FR-NAT-025
- Files: native/crates/powersharp-render/src/callbacks.rs, native/crates/powersharp-render/src/prefetch.rs, native/crates/powersharp-render/src/render.rs
- Done when: `PsCallbacks` is validated (`size` at least the 1.0 size, non-null function pointers); before any rasterization `render_page` and `render_island` walk the commands they will execute (sub-lists, pattern tiles and image paints included) with a transform-only state stack, compute each image's target pixel size with the managed rule of FR-RAS-171 (device size of the destination, capped by the intrinsic size), call `get_image` once per distinct (image ID, size) on the calling thread, validate each returned `PsImageDesc` like a surface (its size may differ from the request), and keep the images in a per-call table whose drop guard calls `release_image` for each one on every exit path; a non-zero status from `get_image` releases the images obtained so far and returns `PS_ERR_CALLBACK`; rasterization still returns `PS_ERR_UNSUPPORTED` until S26.05. The same walk runs `limits::LayerScan` (from T26.03.05) and returns its `PS_ERR_UNSUPPORTED` for `max_layer_depth` or `max_layer_pixels` before any callback or write, and charges the display list against the context `Budget` on each render call.
- Tests: native/crates/powersharp-render/tests/callbacks.rs with recording callbacks (an image drawn three times at one size and once at another gives two `get_image` and two `release_image` calls; releases happen after success, a decode error, a callback failure and cancellation; every callback sees the caller's thread ID).

#### T26.03.03 — Glyph outline sink and per-context cache

- Status: done
- Estimate: S
- Depends on: T26.03.02
- Spec: FR-NAT-028, FR-NAT-029, FR-NAT-242
- Files: native/crates/powersharp-render/src/path_sink.rs, native/crates/powersharp-render/src/glyph_cache.rs, native/crates/powersharp-render/src/api.rs
- Done when: `PsPathSink` is a context-owned path builder with an active flag set only while `get_glyph_outline` runs; the five `path_sink_*` table functions append verbs while it is active and are ignored and counted otherwise, so a stale sink pointer cannot corrupt state; a non-finite coordinate or a segment before `move_to` marks the outline invalid and the call returns `PS_ERR_CALLBACK`; the prefetch phase requests every outline the page references that is neither embedded in the list nor already cached, and stores it per context by outline ID in the units the list records; cache memory counts toward `memory_budget_bytes`, and when a page's new outlines would exceed the budget the cache is cleared before that page's prefetch, never during rendering.
- Tests: native/crates/powersharp-render/tests/glyph_outlines.rs (two renders on one context request each outline once; a second context requests them again; sink calls after the callback returns are ignored; a NaN coordinate and `line_to` before `move_to` give `PS_ERR_CALLBACK`; a budget-triggered clear between pages re-requests outlines).

#### T26.03.04 — Cancellation flag

- Status: done
- Estimate: S
- Depends on: T26.03.02
- Spec: FR-NAT-030, FR-NAT-243
- Files: native/crates/ps-raster/src/cancel.rs, native/crates/powersharp-render/src/cancel.rs, native/crates/powersharp-render/src/render.rs
- Done when: A `Cancel` handle wraps the optional `cancel_flag` pointer as a relaxed atomic read (null never cancels) and is the single polling primitive of the core: polled before and after every callback and between commands now, and every 64 rows of span loops, between blur passes and per band or tile as later stories add those loops (the core never reads a clock); on cancellation the call releases callback images, joins any started workers, leaves the target partially written and returns `PS_ERR_CANCELLED`.
- Tests: native/crates/ps-raster/tests/cancel.rs (null flag, flag set before the call, flag polled at each checkpoint kind); native/crates/powersharp-render/tests/cancel.rs (a flag set before the call returns `PS_ERR_CANCELLED` with no callback; with 10,000 images whose `get_image` takes 1 ms, a flag set by a second thread ends the call within 10 ms of the store, measured by the test).

#### T26.03.05 — Limits, memory budget and fallible allocation

- Status: done
- Estimate: M
- Depends on: T26.01.04
- Spec: FR-NAT-072, FR-NAT-242, FR-NAT-032, FR-NAT-241
- Files: native/crates/powersharp-render/src/limits.rs, native/crates/ps-raster/src/budget.rs, native/crates/powersharp-render/src/context.rs
- Done when: `context_create` stores `max_pixels`, `max_layer_depth`, `max_layer_pixels`, `max_island_pixels` and `memory_budget_bytes` (0 selects the chapter 25 `RasterLimits.Default` value) and rejects `max_threads` above 64 with `PS_ERR_INVALID_ARGUMENT`; layer-depth, layer-pixel and effect-radius (`max_effect_radius_px`) limits degrade exactly as the managed backend does and set `PsRenderResult.degraded_flags`, which the binding reports as PS2502 (FR-NAT-072); a per-context `Budget` accounts every native buffer of 4 KB or more (decoded lists, layer, mask and tile surfaces, caches) and refuses before allocating with `PS_ERR_LIMIT`; a target or island surface above `max_pixels` or `max_island_pixels` is refused before any callback; large buffers use `try_reserve_exact`, mapping failure to `PS_ERR_OUT_OF_MEMORY`; the `last_error` text starts with the limit token (`max_pixels`, `max_island_pixels`, `memory_budget_bytes`, `max_layer_depth`, `max_layer_pixels`) followed by the requested and allowed values, so the binding can name the chapter 05 limit; because the managed backend degrades layers beyond `max_layer_depth` or `max_layer_pixels` with PS2502 instead of failing (FR-RAS-023), a pre-scan returns `PS_ERR_UNSUPPORTED` for those two limits before writing, so the page renders with the managed backend, and the task records this exception to FR-NAT-072 in spec 26 (gap reported).
- Tests: native/crates/powersharp-render/tests/limits.rs (a target one pixel above `max_pixels` fails with no callback; a 1 MB budget with a 2 MB layer fails with `memory_budget_bytes` in the message; a failing test allocator gives `PS_ERR_OUT_OF_MEMORY`; 65 nested layers under `max_layer_depth` 64 give `PS_ERR_UNSUPPORTED` with the target unchanged; each message token).

#### T26.03.06 — Context threading model

- Status: done
- Estimate: S
- Depends on: T26.03.02
- Spec: FR-NAT-031, FR-NAT-029, FR-NAT-033
- Files: native/crates/powersharp-render/src/context.rs, native/crates/powersharp-render/src/display_list.rs, native/crates/powersharp-render/src/ffi.rs
- Done when: Each context has an in-use flag swapped atomically on entry and cleared on exit, so a second simultaneous call on the same context, or a re-entrant call from inside a callback, returns `PS_ERR_INVALID_ARGUMENT` with "context in use" instead of racing; decoded display lists hold no interior mutability and a compile-time assertion proves the list type is `Send + Sync`; per-call scratch state lives in the context, never in statics.
- Tests: native/crates/powersharp-render/tests/threading.rs (8 threads with 8 contexts share one list for 1,000 calls each; while a callback blocks on a barrier a second thread calls the same context and gets `PS_ERR_INVALID_ARGUMENT`; a `get_image` callback that calls `render_page` on its own context gets `PS_ERR_INVALID_ARGUMENT`).

### S26.04 — .NET binding

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S26.01, S25.08
- Spec: FR-NAT-090..100, FR-NAT-075
- Story: As a .NET application developer, I want `PowerSharp.Rendering.Native` to use the core when it is present and enabled and to fall back to the managed backend with a diagnostic otherwise, so that adding the package can make rendering faster but never breaks it.
- Acceptance criteria:
  1. The binding declares only `ps_get_api` with `[LibraryImport]`, calls the table through `delegate* unmanaged[Cdecl]` pointers with blittable structs, and a NativeAOT probe app using it publishes with zero trim and AOT warnings.
  2. Probing tries `LibraryPath`, the application base directory, `runtimes/<rid>/native/` and default probing in that order (`__Internal` on iOS, tvOS and Mac Catalyst), and PS2601 lists every probed path when all fail.
  3. ABI mismatch, context failure and render failures fall back to the managed backend with PS2602, PS2603 and PS2604; RIDs the gate leaves disabled report PS2605 under `Auto`; `PS_ERR_CANCELLED` becomes `OperationCanceledException`.
  4. Target surfaces are pinned pooled buffers passed without copying, and callback images stay pinned until `release_image`.
  5. `NativeRenderCore.Status` reports load state, version, ABI, CPU features, gate decision and the load diagnostics.

#### T26.04.01 — LibraryImport entry point and function-table wrapper

- Status: done
- Estimate: M
- Depends on: T26.01.05
- Spec: FR-NAT-090, FR-PLT-027
- Files: src/PowerSharp.Rendering.Native/Interop/NativeMethods.cs, src/PowerSharp.Rendering.Native/Interop/PsApi.cs, src/PowerSharp.Rendering.Native/Interop/PsStructs.cs, src/PowerSharp.Rendering.Native/Interop/PsStatus.cs, src/PowerSharp.Rendering.Native/Interop/NativeApi.cs, src/PowerSharp.Rendering.Native/Properties/AssemblyInfo.cs, tests/PowerSharp.Rendering.Native.Tests/Interop/StructLayoutTests.cs, tests/PowerSharp.Rendering.Native.AotProbe/PowerSharp.Rendering.Native.AotProbe.csproj, tests/PowerSharp.Rendering.Native.AotProbe/Program.cs
- Done when: `[LibraryImport("powersharp_render")] internal static unsafe partial PsStatus ps_get_api(ushort major, ushort minMinor, PsApi** table)` is the only import; `PsApi`, `PsContextOptions`, `PsRenderParams`, `PsIslandParams`, `PsSurfaceDesc`, `PsImageDesc` and `PsCallbacks` are blittable sequential structs with `delegate* unmanaged[Cdecl]<…>` fields and `nuint` for `size_t`; `[assembly: DisableRuntimeMarshalling]` is applied; `NativeApi.TryCreate` calls `ps_get_api(1, 0, …)`, checks `size ≥ sizeof(PsApi)`, `abi_major == 1` and `abi_minor ≥ 0`, and copies the table into a managed object; every `unsafe` block carries a `// SAFETY:` comment.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Interop/StructLayoutTests.cs compares `sizeof` and field offsets (`Unsafe.ByteOffset` on a struct instance) with `native/crates/ps-abi-tests/baseline/layout-ptr64.txt`, or the ptr32 file in a 32-bit process, copied to the test output; `tests/PowerSharp.Rendering.Native.AotProbe`, which negotiates the ABI and creates and destroys a context, publishes with `PublishAot=true` on linux-x64 and win-x64 with zero IL2xxx and IL3xxx warnings and exits 0.

#### T26.04.02 — DllImportResolver probing

- Status: done
- Estimate: S
- Depends on: T26.04.01
- Spec: FR-NAT-091, FR-NAT-092, FR-NAT-093, FR-PLT-013
- Files: src/PowerSharp.Rendering.Native/Loading/ProbePlan.cs, src/PowerSharp.Rendering.Native/Loading/NativeLibraryLoader.cs, eng/source-policy.json, tests/PowerSharp.Rendering.Native.Tests/Loading/ProbePlanTests.cs, tests/PowerSharp.Rendering.Native.Tests/Loading/NativeLibraryLoaderTests.cs
- Done when: The loader registers one `DllImportResolver` for the assembly on first use of the binding (no module initializer); `ProbePlan` yields, in order, `NativeBackendOptions.LibraryPath`, the file in `AppContext.BaseDirectory`, the file in `AppContext.BaseDirectory/runtimes/<rid>/native/`, and the bare name for default probing, where the file is `powersharp_render.dll`, `libpowersharp_render.so` or `libpowersharp_render.dylib` and `<rid>` is the portable RID derived from `OperatingSystem.Is*`, `RuntimeInformation.ProcessArchitecture` and the musl marker in `RuntimeInformation.RuntimeIdentifier` (distro RIDs map to `linux-<arch>` or `linux-musl-<arch>`); on iOS, tvOS and Mac Catalyst the plan is `__Internal` only; each candidate is tried with `NativeLibrary.TryLoad` and recorded (path and result) for the status, and when none loads PS2601 (info) lists every probed path; `ProbePlan.cs` is added to the OS-branch allow-list of `eng/source-policy.json`.
- Tests: ProbePlanTests.cs (order and paths for win-x64, linux-musl-arm64, osx-arm64, a distro RID and ios-arm64; explicit path first; paths built only with `Path.Combine`); NativeLibraryLoaderTests.cs (a temporary base directory with a zero-byte library file gives PS2601 listing four candidates; a valid library under `runtimes/<rid>/native/` loads).

#### T26.04.03 — Status mapping and fallback diagnostics

- Status: done
- Estimate: M
- Depends on: T26.04.01, T05.01.01
- Spec: FR-NAT-093, FR-NAT-094, FR-NAT-097
- Files: src/PowerSharp.Rendering.Native/Diagnostics/NativeDiagnosticCodes.cs, src/PowerSharp.Rendering.Native/Diagnostics/StatusMapper.cs, src/PowerSharp.Rendering.Native/Diagnostics/LimitTokenMap.cs, tests/PowerSharp.Rendering.Native.Tests/Diagnostics/StatusMapperTests.cs
- Done when: PS2601 (info), PS2602 (warning), PS2603 (warning), PS2604 (warning) and PS2605 (info) are registered with the chapter 05 code registry; `StatusMapper` returns an action per status following spec 26 §6.2 and FR-NAT-094: `PS_ERR_ABI_MISMATCH` and `PS_ERR_UNSUPPORTED_VERSION` disable the core for the process with PS2602 naming both versions; a `context_create` failure gives PS2603 and managed rendering on that thread; `PS_ERR_UNSUPPORTED` re-renders the page with the managed backend and reports PS2604 at info severity; `PS_ERR_INVALID_ARGUMENT`, `PS_ERR_DECODE`, `PS_ERR_OUT_OF_MEMORY` and `PS_ERR_INTERNAL` re-render with PS2604 (warning) carrying the status name and the `last_error` text; `PS_ERR_CALLBACK` rethrows the captured exception (FR-NAT-094); `PS_ERR_LIMIT` throws `ResourceLimitExceededException` with the chapter 05 limit name looked up from the message token; `PS_ERR_CANCELLED` throws `OperationCanceledException` for the caller's token; an unknown negative status is treated as `PS_ERR_INTERNAL`.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Diagnostics/StatusMapperTests.cs (every status: action, code, severity and message; each limit token; an unknown status; a captured cancellation rethrown).

#### T26.04.04 — Pinned surfaces, encoded-list cache and callbacks

- Status: done
- Estimate: M
- Depends on: T26.04.01
- Spec: FR-NAT-095, FR-NAT-096, FR-NAT-097
- Files: src/PowerSharp.Rendering.Native/Rendering/PinnedSurfacePool.cs, src/PowerSharp.Rendering.Native/Rendering/EncodedListCache.cs, src/PowerSharp.Rendering.Native/Rendering/NativeCallbacks.cs, src/PowerSharp.Rendering.Native/Rendering/RenderCallState.cs, tests/PowerSharp.Rendering.Native.Tests/Rendering/NativeCallbacksTests.cs, tests/PowerSharp.Rendering.Native.Tests/Rendering/EncodedListCacheTests.cs
- Done when: Target surfaces are rented from a pool of pinned-object-heap arrays (`GC.AllocateUninitializedArray<byte>(n, pinned: true)`) with rows aligned to 64 bytes and passed by address without copying; each `DisplayList` is encoded once with the S03.10 `PsdlWriter` and loaded once into a native list handle, both cached in a `ConditionalWeakTable` whose entries release the native handle when the list is collected or the binding is disposed; `get_image`, `release_image` and `get_glyph_outline` are `[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]` static methods that reach the per-call `RenderCallState` through a `GCHandle` in `user`, materialize images with `IImageMaterializer.Materialize(resource, targetSize)`, keep each returned buffer pinned with a `MemoryHandle` until `release_image`, emit glyph outlines from the `PowerSharp.Text` outline cache through the sink functions, and catch every exception, storing it in the call state and returning `PS_ERR_CALLBACK`; after each call any pin still held is released and, in Debug builds, counted as a leak.
- Tests: NativeCallbacksTests.cs (a throwing materializer yields `PS_ERR_CALLBACK` and the stored exception; no pin survives success, failure or cancellation; pooled surface addresses are unchanged across a compacting `GC.Collect`); EncodedListCacheTests.cs (a second render reuses the bytes and the handle; a collected list releases its native handle).

#### T26.04.05 — NativeRasterBackend

- Status: done
- Estimate: M
- Depends on: T26.04.03, T26.04.04, T26.03.02, S03.12, S25.12
- Spec: FR-NAT-094, FR-NAT-095, FR-NAT-098
- Files: src/PowerSharp.Rendering.Native/NativeRasterBackend.cs, src/PowerSharp.Rendering.Native/Rendering/NativeRenderCall.cs, tests/PowerSharp.Rendering.Native.Tests/NativeRasterBackendTests.cs, tests/PowerSharp.Rendering.Native.Tests/Fakes/FakeNativeApi.cs
- Done when: `internal sealed class NativeRasterBackend : IRasterEngine` plugs into the S25.12 selection hook, so device transform, sizing, background, post-processing and encoding stay in the managed pipeline; `RenderPage` takes a pooled surface, fills `PsRenderParams` from the managed device transform and options, calls `render_page` with the call's callbacks and a cancellation flag mirrored from the caller's token, and on any fallback status renders the same page with `ManagedRasterBackend` through the S25.12 hook, reporting as `StatusMapper` directs; `RenderIsland` does the same with `render_island` and the island grid computed by the managed island helper.
- Tests: NativeRasterBackendTests.cs with `FakeNativeApi`, an `INativeRenderApi` returning scripted statuses (test projects have no unsafe code) (each status produces the documented fallback, diagnostic or exception, and a fallback page equals the managed output byte for byte); with the real library on linux-x64, every S03.12 scene renders byte-identical to the managed backend, pages the core does not support yet taking the PS2604 info fallback.

#### T26.04.06 — NativeRenderCore, options and status

- Status: done
- Estimate: S
- Depends on: T26.04.02, T26.04.03
- Spec: FR-NAT-098, FR-NAT-099
- Files: src/PowerSharp.Rendering.Native/NativeRenderCore.cs, src/PowerSharp.Rendering.Native/NativeBackendOptions.cs, src/PowerSharp.Rendering.Native/NativeCoreStatus.cs, src/PowerSharp.Rendering.Native/NativeMode.cs, src/PowerSharp.Rendering.Native/Gate/GateTable.cs, src/PowerSharp.Rendering.Native/PublicAPI.Unshipped.txt, tests/PowerSharp.Rendering.Native.Tests/NativeRenderCoreTests.cs
- Done when: `NativeRenderCore.Status` and `IsAvailable` load at most once per process, thread-safely, and return the cached result afterwards; `NativeBackendOptions.Validate()` rejects `MaxThreads` outside 1–64 and a non-positive `MemoryBudgetBytes`; `NativeRenderCore.CreateFactory(NativeBackendOptions? options = null)` gives the factory that `RasterBackendRegistry.WithNative` of S25.12 takes; `Disabled` never calls the loader, `Prefer` uses the core whenever it is loaded, and `Auto` uses it only when `GateTable` enables the current RID and CPU level, the table staying empty until S26.15 so `Auto` reports PS2605 and stays managed; `RasterOptions.Backend = Managed` never loads the core, `Native` behaves as `Prefer`, and `Auto` defers to `NativeMode` (precedence not stated in spec 26 or 25; gap reported); public members are XML-documented and recorded in `PublicAPI.Unshipped.txt`.
- Tests: NativeRenderCoreTests.cs (the `NativeMode` × `RasterBackendKind` matrix with a counting fake loader; status contents after a successful load, a missing library and an ABI mismatch; concurrent first access from 8 threads loads once).

#### T26.04.07 — Context pooling and disposal

- Status: done
- Estimate: S
- Depends on: T26.04.05
- Spec: FR-NAT-100, FR-NAT-031, FR-PLT-014
- Files: src/PowerSharp.Rendering.Native/Rendering/ContextPool.cs, src/PowerSharp.Rendering.Native/NativeRasterBackend.cs, tests/PowerSharp.Rendering.Native.Tests/Rendering/ContextPoolTests.cs
- Done when: `ContextPool` keeps one context per thread in a `ThreadLocal<NativeContext>` created with `trackAllValues: true`, built from `NativeBackendOptions` and the chapter 05 and 25 limits (`MaxThreads` defaulting to min(4, processor count)), so no context is used by two threads at once; when the FR-PLT-014 parallelism policy selects sequential execution (browser-wasm) a context is created and destroyed per render with `max_threads` 1; `NativeRasterBackend.Dispose` and an `AppDomain.ProcessExit` handler destroy every tracked context exactly once, a context in use being destroyed when its call returns.
- Tests: ContextPoolTests.cs with `FakeNativeApi` (4 threads × 100 renders create exactly 4 contexts; disposal destroys each once, including one in use during disposal; the sequential policy, forced with `PowerSharp.Threading.ForceSequential`, creates and destroys one context per render).

### S26.05 — Native rasterizer core

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S25.01
- Spec: FR-NAT-061..062, RR-NAT-001, FR-NAT-151
- Story: As a performance-focused user, I want the native core to flatten, fill, clip and composite paths with exactly the managed algorithms, so that native fills are byte-identical to managed ones and the later native stories build on a proven base.
- Acceptance criteria:
  1. Deterministic math, flattened points, 8-bit coverage and composited pixels equal the managed results bit for bit on the shared kernel fixtures on every CI RID.
  2. The S03.12 fill-rule, precision and clip scenes render byte-identical to the managed backend at 72, 96 and 300 DPI.
  3. A page that uses a command or paint the core does not implement yet returns `PS_ERR_UNSUPPORTED` before writing to the target.

#### T26.05.01 — Deterministic math and kernel fixtures

- Status: done
- Estimate: M
- Depends on: T26.01.01, S25.01
- Spec: FR-NAT-151, RR-NAT-004, RR-NAT-001
- Files: native/crates/ps-geom/src/math.rs, native/crates/ps-geom/tests/math.rs, native/tests/fixtures/kernels/README.md, native/tests/fixtures/kernels/math.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureTests.cs
- Done when: `ps-geom::math` implements `exp`, `ln`, `pow`, `sin`, `cos`, `tan` and `atan2` for `f64`, the type of the managed math, with the same range reduction, polynomial coefficients and operation order as the managed backend's deterministic math, never calling platform libm (if the managed backend calls `MathF` directly, which is not deterministic across RIDs, the task stops and reports the gap to E25 before porting); `KernelFixtureWriter`, in the E25 test project so it can reach internal managed kernels, is the single generator of cross-language fixtures under `native/tests/fixtures/kernels/`: plain-text files with one case per line (`<case id> <inputs as hex> => <expected outputs as hex>`), rewritten only when `POWERSHARP_UPDATE_SNAPSHOTS=1` is set; both sides test 100,000 inputs per function from a fixed seed, including range-reduction boundaries, subnormals, zeros and infinities; `math.sums` holds a checksum per 1,000 cases and `math.txt` a readable sample.
- Tests: native/crates/ps-geom/tests/math.rs (every `math.txt` case bit-exact on each CI RID); tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureTests.cs (regenerating every fixture reproduces the committed files, so a managed change cannot silently diverge from the native core).

#### T26.05.02 — Device transform and flattening

- Status: done
- Estimate: S
- Depends on: T26.05.01, S26.02, S26.03
- Spec: FR-NAT-061, RR-NAT-001, FR-DLS-024
- Files: native/crates/ps-geom/src/matrix.rs, native/crates/ps-geom/src/path.rs, native/crates/ps-geom/src/flatten.rs, native/tests/fixtures/kernels/flatten.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: `Matrix` composition and point transforms use the managed operation order without fused multiply-add, with points mapped in `double` and rounded once to `float`, as the managed rasterizer does; quadratics and cubics flatten with Wang's formula of chapter 25 §6.2 (τ = 0.1 device pixel, n clamped to [1, 1024], equal parameter steps evaluated as `PathGeometry` flattening does); coordinates beyond ±2^23 device pixels are clipped before fixed-point conversion as FR-RAS-044 requires; `flatten.txt` covers 1,000 random quadratics and cubics under 10 transforms, degenerate curves and n at both clamps.
- Tests: native/crates/ps-geom/tests/flatten.rs (every `flatten.txt` case bit-exact).

#### T26.05.03 — Fixed-point edges and cell accumulation

- Status: done
- Estimate: M
- Depends on: T26.05.02, T26.03.05
- Spec: FR-NAT-062, RR-NAT-001
- Files: native/crates/ps-raster/src/fixed.rs, native/crates/ps-raster/src/edges.rs, native/crates/ps-raster/src/cells.rs, native/crates/ps-raster/src/sweep.rs
- Done when: Steps 1–4 of chapter 25 §6.3 are implemented in integer arithmetic: 24.8 conversion with round half to even, vertical clipping with left-of-clip extents folded into the first column, per-cell `cover` and `area` accumulation along each edge, and the per-row sweep with a running cover giving signed coverage (C × 512 − area) ÷ 131,072, with cell sums in wrapping `i32` as in the managed rasterizer, which is exact up to a winding number of 16,383; cell buffers are pooled per context, budget-accounted and visited in a deterministic row and column order.
- Tests: native/crates/ps-raster/tests/cells.rs (cover and area of single edges at all 256 subpixel x offsets against hand-derived values; edges crossing many cells; edges left of and above the clip; a 10^6-pixel-tall edge without overflow).

#### T26.05.04 — Fill rules, rounding and non-antialiased coverage

- Status: done
- Estimate: S
- Depends on: T26.05.03
- Spec: FR-NAT-062
- Files: native/crates/ps-raster/src/fill_rule.rs, native/crates/ps-raster/src/aliased.rs, native/tests/fixtures/kernels/coverage.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: Steps 5–6 of chapter 25 §6.3: `NonZero` uses min(1, |c|), `EvenOdd` the triangle fold of |c| mod 2, and 8-bit coverage is round(coverage × 255) with the managed integer rounding; non-antialiased fills and clips use the winding number at pixel centres (FR-RAS-043); empty and zero-area paths draw nothing; `coverage.txt` holds the 8-bit coverage of 500 random polygons (convex, concave, self-intersecting, sub-pixel slivers) at subpixel offsets on 64 × 64 surfaces, for both rules and both antialias modes, as rendered by the managed rasterizer.
- Tests: native/crates/ps-raster/tests/fill_rules.rs (every `coverage.txt` case bit-exact; a zero-area path leaves the surface unchanged).

#### T26.05.05 — Clip stack, masks and glyph clips

- Status: done
- Estimate: M
- Depends on: T26.05.04, T26.03.03
- Spec: FR-NAT-062
- Files: native/crates/ps-raster/src/clip.rs, native/crates/ps-raster/src/mask.rs, native/crates/ps-geom/src/glyph_transform.rs, native/tests/fixtures/kernels/clip.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: `PushClip` intersects the current clip with the path under its fill rule and antialias flag; axis-aligned rectangles on pixel boundaries after the transform stay rectangles with no mask (FR-RAS-071); other clips are 8-bit masks allocated lazily over their bounds from the budget, and nested masks multiply with div255 (FR-RAS-072); `PushClipGlyphs` builds the mask from the non-zero union of the run's outlines placed by the run matrix (em size, origin, per-glyph offset, vertical rotation, oblique skew), a transform shared with glyph drawing in S26.06; `PopClip` restores the previous clip exactly.
- Tests: native/crates/ps-raster/tests/clip.rs (rectangle clips allocate no mask; nested antialiased and aliased clips and a glyph clip match `clip.txt` bit for bit; push and pop restore the prior mask byte for byte).

#### T26.05.06 — Span compositing and command executor

- Status: done
- Estimate: M
- Depends on: T26.05.05
- Spec: FR-NAT-061, RR-NAT-001, FR-NAT-073
- Files: native/crates/ps-raster/src/span.rs, native/crates/ps-raster/src/div255.rs, native/crates/ps-compose/src/executor.rs, native/crates/ps-compose/src/state.rs, native/crates/powersharp-render/src/render.rs
- Done when: Spans multiply coverage into the paint alpha with div255(x) = (x + 128 + ((x + 128) >> 8)) >> 8 and composite source-over d = s + div255(d × (255 − α_s)), skipping transparent runs and using a fill fast path for full-coverage opaque runs with identical results (chapter 25 §6.4, FR-RAS-046); the executor runs commands in order with the transform and clip stack, executes `DrawList` with the transform pre-multiplied under the `max_layer_depth` bound, treats tag, link, artifact and element commands as no-ops, and polls cancellation between commands and every 64 rows; `render_page` now draws solid-paint fills and clips and still returns `PS_ERR_UNSUPPORTED` before writing when the decoder's feature set contains anything not implemented yet.
- Tests: native/crates/ps-raster/tests/span.rs (div255 exhaustive over 0..=65,025; source-over exhaustive over every premultiplied source (s ≤ α_s) and destination channel value; fast path equals the general path); native/crates/powersharp-render/tests/render_fill.rs (solid fills through the ABI keep guard bytes intact; a page with an unimplemented paint leaves the target untouched).

#### T26.05.07 — Fill and clip parity on the conformance scenes

- Status: done
- Estimate: S
- Depends on: T26.05.06, T26.04.05, S03.12
- Spec: RR-NAT-001, RR-NAT-003, FR-NAT-062
- Files: tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs, tests/PowerSharp.Rendering.Native.Tests/Parity/ParityAssert.cs
- Done when: A data-driven test renders each S03.12 scene of the enabled categories through `NativeRasterBackend` with `NativeMode.Prefer` and through `ManagedRasterBackend` at 72, 96 and 300 DPI and compares the surfaces: scenes whose manifest tolerance class is integer-exact must be byte-identical, others must have at least 99.9% of pixels within 2/255 per channel and none beyond 16/255, and a page that fell back counts as a failure; the `fill` category and the clip scenes of `composite` pass on linux-x64 and win-x64; `ParityAssert` reports the first differing pixel and writes both surfaces as PNG test artifacts.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs with the `fill` category and clip scenes enabled (later stories enable more categories).

### S26.06 — Native strokes and glyphs

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S26.05, S25.02, S25.10
- Spec: FR-NAT-063, RR-NAT-005, FR-DLS-026..028
- Story: As a performance-focused user, I want native strokes, dashes, hairlines and glyph runs to match the managed backend, so that lines and text look the same with or without the core.
- Acceptance criteria:
  1. Stroke and dash outlines equal the managed `PathGeometry` outlines bit for bit on the kernel fixtures for every join, cap and miter-limit case.
  2. Hairlines are one device pixel wide under every transform, and sub-pixel strokes are one pixel wide in their full color (FR-RAS-112).
  3. Glyph runs render from embedded or callback outlines with the FR-RAS-093 cache quantization, and cached and uncached renders are identical.
  4. The S03.12 stroke and glyph scenes pass the parity check without fallback.

#### T26.06.01 — Stroker matching PathGeometry

- Status: done
- Estimate: L
- Depends on: T26.05.02
- Spec: FR-NAT-063, FR-DLS-026
- Files: native/crates/ps-geom/src/stroke.rs, native/crates/ps-geom/src/joins.rs, native/crates/ps-geom/src/caps.rs, native/crates/ps-geom/src/stroke_cache.rs, native/tests/fixtures/kernels/stroke.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: Stroke outlines are generated in user space for `Miter`, `Round` and `Bevel` joins with miter-to-bevel fallback when 1/sin(θ/2) exceeds the limit, `Flat`, `Square` and `Round` caps, closed subpaths joined at their start point, zero-length subpaths with caps, and curve offsets within the flattening tolerance scaled by the inverse of the largest transform scale (FR-RAS-110), emitting the same points in the same order and float operation order as `PathGeometry` stroke-to-outline; outlines are cached per page by (path, style, transform class) as FR-RAS-115 describes; `stroke.txt` covers every join × cap × miter-limit case of the S03.12 stroke scenes and 200 random paths.
- Tests: native/crates/ps-geom/tests/stroke.rs (every `stroke.txt` case bit-exact; cached and uncached outlines identical).

#### T26.06.02 — Hairlines and thin strokes

- Status: done
- Estimate: S
- Depends on: T26.06.01, T26.05.06
- Spec: FR-NAT-063, FR-DLS-028
- Files: native/crates/ps-raster/src/hairline.rs, native/crates/ps-compose/src/stroke_cmd.rs, native/tests/fixtures/kernels/hairline.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: Width-0 strokes render as one-device-pixel centred strokes with flat caps and miter joins built in device space regardless of the transform (FR-RAS-111); strokes whose device width is below one pixel render one pixel wide in their full colour, as the managed backend does (FR-RAS-112); `StrokePath` chooses the hairline, thin or outline route with the managed thresholds.
- Tests: native/crates/ps-raster/tests/hairline.rs (rotated, scaled, skewed and mirrored hairlines and 0.25 px strokes match `hairline.txt` bit for bit).

#### T26.06.03 — Dashes

- Status: done
- Estimate: M
- Depends on: T26.06.01
- Spec: FR-NAT-063, FR-DLS-027
- Files: native/crates/ps-geom/src/dash.rs, native/tests/fixtures/kernels/dash.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: Dashing measures arc length along the flattened centreline from the dash offset taken modulo the pattern length (negative offsets allowed), splits at dash boundaries, keeps joins inside a dash, restarts the pattern for each subpath and caps every dash when `CapsOnDashes` is true (FR-RAS-113), producing the same segments as `PathGeometry` dashing; `dash.txt` covers positive, negative and beyond-pattern offsets, caps on and off, dashes across sharp joins and closed subpaths.
- Tests: native/crates/ps-geom/tests/dash.rs (every `dash.txt` case bit-exact).

#### T26.06.04 — Glyph runs and the glyph mask cache

- Status: done
- Estimate: M
- Depends on: T26.05.05, T26.06.01
- Spec: RR-NAT-005, FR-NAT-063, FR-NAT-028
- Files: native/crates/ps-compose/src/glyphs.rs, native/crates/ps-raster/src/glyph_mask_cache.rs, native/crates/ps-compose/tests/glyphs.rs
- Done when: `DrawGlyphRun` fills each glyph's outline transformed by the run matrix with the non-zero rule, adds the synthetic-bold stroke of the run's width in the fill paint, strokes after filling when the run has a stroke, and draws nothing for runs with neither (FR-RAS-090..092, FR-RAS-095); coverage masks are cached per context by (outline ID, device em size rounded to 1/64 pixel, 2 × 2 transform rounded to 1/4096, subpixel origin rounded to 1/4 pixel), equivalent to the managed key because the encoder assigns one outline ID per (face identity, glyph ID); cache memory is budget-accounted and cleared only between pages; glyphs are unhinted with linear coverage (FR-RAS-094).
- Tests: native/crates/ps-compose/tests/glyphs.rs (the S03.12 glyph scenes render byte-identical with the mask cache enabled and disabled; keys at each rounding boundary; a run with no fill and no stroke leaves the surface unchanged).

#### T26.06.05 — Stroke and glyph parity

- Status: done
- Estimate: S
- Depends on: T26.06.02, T26.06.03, T26.06.04, T26.05.07
- Spec: FR-NAT-063, RR-NAT-005, RR-NAT-003
- Files: tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs
- Done when: The `stroke` and `glyph` categories of S03.12 pass `SceneParityTests` at 72, 96 and 300 DPI on linux-x64 and win-x64 without fallback.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs with the two categories enabled.

### S26.07 — Native paints

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S26.05, S25.03
- Spec: FR-NAT-064
- Story: As a performance-focused user, I want every display-list paint rendered natively with the managed formulas, so that gradients, patterns and image fills match across backends.
- Acceptance criteria:
  1. Gradient lookup tables equal the managed tables byte for byte for both interpolation spaces and both alpha modes.
  2. Linear, radial, rectangle and shape gradients give the managed values at pixel centres for every extend mode.
  3. Patterns tile without seams, and image paints support every tile and flip mode.
  4. The S03.12 paint scenes pass the parity check without fallback.

#### T26.07.01 — Paint-space evaluation and gradient lookup table

- Status: done
- Estimate: M
- Depends on: T26.05.06
- Spec: FR-NAT-064
- Files: native/crates/ps-paint/src/lib.rs, native/crates/ps-paint/src/space.rs, native/crates/ps-paint/src/solid.rs, native/crates/ps-paint/src/lut.rs, native/tests/fixtures/kernels/gradient-lut.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: Paints are evaluated at pixel centres through the inverse paint transform in the managed operation order; solid paints convert straight alpha to premultiplied as FR-RAS-130 does; gradient tables have 1,024 premultiplied entries interpolated in float32 in `Srgb` or `LinearSrgb` (transfer functions through `ps-geom::math`) with `Premultiplied` or `Straight` alpha interpolation, rounded to 8 bits and indexed by round(t × 1023) (FR-RAS-135); equal offsets give a hard edge with the later stop winning after the offset, a single stop gives a solid colour (FR-RAS-136), and no dithering is applied (FR-RAS-139); tables are cached per paint for the call; `gradient-lut.txt` covers 100 stop sets × 2 spaces × 2 alpha modes.
- Tests: native/crates/ps-paint/tests/lut.rs (every table bit-exact; hard stops; single stop).

#### T26.07.02 — Linear and radial gradients

- Status: done
- Estimate: M
- Depends on: T26.07.01
- Spec: FR-NAT-064
- Files: native/crates/ps-paint/src/linear.rs, native/crates/ps-paint/src/radial.rs, native/crates/ps-paint/src/extend.rs, native/tests/fixtures/kernels/gradient-t.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: Linear gradients compute t = ((p − s) · (e − s)) ÷ ‖e − s‖² (FR-RAS-131) and radial gradients the largest s with r(s) ≥ 0 whose circle contains the point (FR-RAS-132), with pad, repeat and reflect extends and focal points inside, on and outside the end circle, in the managed operation order; `gradient-t.txt` lists t and the resulting pixel for 10,000 points per S03.12 linear and radial paint scene.
- Tests: native/crates/ps-paint/tests/linear_radial.rs (every case bit-exact).

#### T26.07.03 — Rectangle gradients

- Status: done
- Estimate: S
- Depends on: T26.07.01
- Spec: FR-NAT-064
- Files: native/crates/ps-paint/src/rect.rs, native/tests/fixtures/kernels/gradient-t.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: `RectGradientPaint` computes t_x and t_y per chapter 25 §6.5 with a zero denominator giving 1, t = clamp(max(t_x, t_y), 0, 1), and t = 0 inside the focus rectangle (FR-RAS-133).
- Tests: native/crates/ps-paint/tests/rect.rs (the rectangle cases of `gradient-t.txt` bit-exact, including degenerate focus rectangles on each bounds edge).

#### T26.07.04 — Exact distance transform and shape gradients

- Status: done
- Estimate: M
- Depends on: T26.07.01, T26.05.04
- Spec: FR-NAT-064
- Files: native/crates/ps-image/src/edt.rs, native/crates/ps-paint/src/shape.rs, native/tests/fixtures/kernels/edt.txt, native/tests/fixtures/kernels/gradient-t.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: `ps-image::edt` implements the Felzenszwalb–Huttenlocher squared Euclidean distance transform over pixel centres with the managed arithmetic, fallibly allocated, budget-accounted and polling cancellation per row, and is shared with soft edges and glow (S26.09); `ShapeGradientPaint` rasterizes the boundary path with the non-zero rule over its device bounds, takes d_boundary from the transform and d_focus as the distance to the focus rectangle (0 inside it), and computes t = d_focus ÷ (d_focus + d_boundary), with t = 0 when both are 0 (chapter 25 §6.5, FR-RAS-134).
- Tests: native/crates/ps-image/tests/edt.rs (squared distances equal a brute-force search on 500 random 64 × 64 masks and match `edt.txt`); native/crates/ps-paint/tests/shape.rs (the shape cases of `gradient-t.txt` bit-exact on convex and concave shapes).

#### T26.07.05 — Pattern paints

- Status: done
- Estimate: M
- Depends on: T26.07.01, T26.05.06
- Spec: FR-NAT-064
- Files: native/crates/ps-paint/src/pattern.rs, native/crates/ps-compose/src/paint.rs, native/tests/fixtures/kernels/pattern.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: `PatternPaint` renders its tile sub-list through the executor, or uses its tile image, into a tile surface of whole device pixels and repeats it with the pattern transform, adjusting the tile scale by at most half a pixel per tile so repetition is seamless (FR-RAS-137); tile surfaces are budget-accounted and reused within the call.
- Tests: native/crates/ps-paint/tests/pattern.rs (adjacent tiles show no seam row or column at 7 scales; tile sizes, scale adjustments and pixels match `pattern.txt` bit for bit).

#### T26.07.06 — Image paints

- Status: done
- Milestone: M5
- Estimate: M
- Depends on: T26.07.05, T26.08.01
- Spec: FR-NAT-064, FR-NAT-065, RR-NAT-003
- Files: native/crates/ps-paint/src/image_paint.rs, native/crates/powersharp-render/src/prefetch.rs, native/tests/fixtures/kernels/image-paint.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs, tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs
- Done when: `ImagePaint` supports tile modes none, tile, flip X, flip Y and flip XY with alignment, scale and transform (FR-RAS-138), samples the callback image with the paint's interpolation through the M5 samplers of T26.08.01 (hence this task's M5 milestone), and has its image size requested in the prefetch phase; the image-paint scenes of the S03.12 `paint` category pass `SceneParityTests` without fallback.
- Tests: native/crates/ps-paint/tests/image_paint.rs (each tile and flip mode at three scales matches `image-paint.txt` bit for bit); tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs with the image-paint scenes enabled.

#### T26.07.07 — Paint parity

- Status: done
- Estimate: S
- Depends on: T26.07.02, T26.07.03, T26.07.04, T26.07.05, T26.05.07
- Spec: FR-NAT-064, RR-NAT-003
- Files: tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs
- Done when: The `paint` category of S03.12, except its image-paint scenes (enabled by T26.07.06) and the T03.14.06 sweep-gradient scenes (enabled by T26.19.04), passes `SceneParityTests` at 72, 96 and 300 DPI on linux-x64 and win-x64 without fallback.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs with the solid, linear, radial, rectangle, shape and pattern scenes of the `paint` category enabled.

### S26.08 — Native images and sampling

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S26.05, S25.04
- Spec: FR-NAT-065, FR-NAT-070, FR-NAT-071
- Story: As a performance-focused user, I want native image drawing and the `resample` and `blur` entry points to reproduce the managed kernels exactly, so that pictures, thumbnails and blurred effects are identical across backends.
- Acceptance criteria:
  1. Nearest, bilinear, bicubic and high-quality sampling give the managed sample values exactly, with source-rectangle clamping.
  2. Image edges, opacity and vector images match the managed backend on the S03.12 image scenes.
  3. `resample` implements the six chapter 14 filters and `blur` the chapter 25 Gaussian, both byte-identical to the managed kernels.
  4. The decision on native image decoding is recorded with benchmark data.

#### T26.08.01 — Inverse mapping and sampling modes

- Status: done
- Estimate: M
- Depends on: T26.05.06, T26.03.02
- Spec: FR-NAT-065
- Files: native/crates/ps-image/src/sample.rs, native/crates/ps-image/src/bilinear.rs, native/crates/ps-image/src/bicubic.rs, native/tests/fixtures/kernels/sampling.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: Destination pixel centres map through the inverse of the unit-square-to-destination matrix into the normalized source rectangle (FR-RAS-170); `Nearest` takes the containing texel, `Bilinear` interpolates the four nearest texel centres with 8-bit weights, and `Bicubic` uses Catmull–Rom on 4 × 4 texels with 14-bit fixed-point weights and clamping (FR-RAS-172); samples clamp to the source rectangle (FR-RAS-174) and are multiplied by the image opacity (FR-RAS-176); `sampling.txt` covers each mode at 0.25×, 1× and 4× with rotation and skew.
- Tests: native/crates/ps-image/tests/sample.rs (every case bit-exact, including texels at the source-rectangle edges).

#### T26.08.02 — Mip pyramid and HighQuality sampling

- Status: done
- Estimate: S
- Depends on: T26.08.01
- Spec: FR-NAT-065
- Files: native/crates/ps-image/src/mip.rs, native/tests/fixtures/kernels/sampling.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: `HighQuality` builds box-filtered mip levels lazily per image per call and, when the smaller axis scale s is below 0.5, samples level ⌊log2(1 ÷ s)⌋ bicubically (FR-RAS-173); levels are budget-accounted and released at the end of the call.
- Tests: native/crates/ps-image/tests/mip.rs (mip levels and HighQuality samples at scales 0.49, 0.25 and 0.1 bit-exact against `sampling.txt`).

#### T26.08.03 — DrawImage edges and vector images

- Status: done
- Estimate: M
- Depends on: T26.08.02, T26.05.05, T26.05.07
- Spec: FR-NAT-065, RR-NAT-003
- Files: native/crates/ps-compose/src/image_cmd.rs, native/crates/powersharp-render/src/prefetch.rs, native/crates/ps-compose/tests/image_cmd.rs, tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs
- Done when: `DrawImage` antialiases the destination parallelogram by its exact coverage through `ps-raster` (FR-RAS-175), composites under the current clip, requests the image at the FR-RAS-171 size in the prefetch phase, and draws vector image resources as their sub-lists with `DrawList` semantics (FR-RAS-177); a failed materialization makes `get_image` fail, so the placeholder and PS2504 of FR-RAS-178 come from the managed fallback; the `image` category of S03.12 passes `SceneParityTests` without fallback.
- Tests: native/crates/ps-compose/tests/image_cmd.rs (rotated and skewed images with fractional edges match the `sampling.txt` destination cases; a vector image draws its sub-list); tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs with the `image` category enabled.

#### T26.08.04 — resample entry point

- Status: done
- Estimate: M
- Depends on: T26.08.01, T26.03.05
- Spec: FR-NAT-070
- Files: native/crates/ps-image/src/resample.rs, native/crates/powersharp-render/src/api.rs, src/PowerSharp.Rendering.Native/Imaging/NativeImageKernels.cs, native/tests/fixtures/kernels/resample.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs, tests/PowerSharp.Rendering.Native.Tests/Imaging/NativeImageKernelsTests.cs
- Done when: `resample(ctx, source, target, filter)` implements the chapter 14 filters (`filter` 0–5 = Nearest, Box, Triangle, CatmullRom, MitchellNetravali, Lanczos3 in `ResampleFilter` order; other values give `PS_ERR_INVALID_ARGUMENT`) as separable passes with support widened for downsampling, normalized weights, premultiplied pixels and edge clamping, bit-identical to the managed `Resample`; intermediates are budget-accounted; the internal `NativeImageKernels.TryResample` wraps it for the binding and tests; `resample.txt` covers 20 images × 6 filters × upscales and downscales, including 1-pixel sources and targets.
- Tests: native/crates/ps-image/tests/resample.rs (every case bit-exact); tests/PowerSharp.Rendering.Native.Tests/Imaging/NativeImageKernelsTests.cs (native and managed `Resample` outputs equal for random images and sizes; an invalid filter value is rejected).

#### T26.08.05 — blur entry point

- Status: done
- Estimate: M
- Depends on: T26.08.04, T26.05.01
- Spec: FR-NAT-070
- Files: native/crates/ps-image/src/blur.rs, native/crates/powersharp-render/src/api.rs, src/PowerSharp.Rendering.Native/Imaging/NativeImageKernels.cs, native/tests/fixtures/kernels/blur.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: `blur(ctx, image, sigma_x, sigma_y)` blurs in place with the chapter 25 Gaussian: a kernel to 3σ whose weights come from `ps-geom::math::exp` quantized to 16-bit fixed point, separable passes with at least 16-bit intermediates, and the three-box approximation above σ = 8 pixels exactly when the managed blur uses it (chapter 25 open question 8); negative or non-finite σ returns `PS_ERR_INVALID_ARGUMENT`, and σ = 0 on an axis leaves that axis unchanged; cancellation is polled between passes.
- Tests: native/crates/ps-image/tests/blur.rs (every `blur.txt` case bit-exact for σ from 0.5 to 40 on each axis, including the σ = 8 switch-over).

#### T26.08.06 — Native image decoding decision

- Status: todo
- Milestone: M7
- Priority: P3
- Estimate: S
- Depends on: T26.08.04, T35.05.01
- Spec: FR-NAT-071
- Files: docs/native/image-decoding-decision.md, benchmarks/PowerSharp.Benchmarks/Native/DecodeShareBenchmarks.cs
- Done when: A benchmark measures the share of PNG and JPEG decoding in the chapter 35 render suite with the managed decoders on each Tier 1 RID; the document records the numbers, the owner's decision on spec 26 open question 3 and, if native decoding is approved, the follow-up tasks added to this story with the next free IDs and the minor ABI version they would introduce.
- Tests: The benchmark runs in the nightly performance job; the owner's sign-off is recorded in the document.

### S26.09 — Native layers, blending and effects

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S26.05, S25.05
- Spec: FR-NAT-066, FR-NAT-073
- Story: As a performance-focused user, I want layers, the 16 blend modes, soft masks and every effect rendered natively with the managed arithmetic, and anything unsupported detected before drawing, so that composited slides match and partial native output never reaches the caller.
- Acceptance criteria:
  1. Isolated and non-isolated layers, opacity, all 16 blend modes and both soft-mask kinds equal the managed results bit for bit on the kernel fixtures.
  2. Blur, soft edge, glow, shadows, reflection and fill overlay compose in the 03 §4.5 order and match the managed backend on the S03.12 composite and effect scenes (the composite-operator scenes of T03.14.06 belong to S26.19).
  3. A page that uses a feature the core does not support, or that would reach a limit the managed backend degrades, returns `PS_ERR_UNSUPPORTED` before any write and renders through the managed backend with PS2604 at info severity.

#### T26.09.01 — Layer surfaces, isolation and opacity

- Status: done
- Estimate: M
- Depends on: T26.05.06, T26.03.05
- Spec: FR-NAT-066
- Files: native/crates/ps-compose/src/layer.rs, native/crates/ps-compose/src/layer_stack.rs, native/tests/fixtures/kernels/layers.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: `PushLayer` sizes the layer to its bounds hint ∩ clip ∩ parent rounded outward to whole pixels (FR-RAS-023), starts isolated layers transparent and non-isolated ones with a copy of the backdrop, and draws non-isolated `Normal` layers with opacity 1, no mask and no effects straight into the parent (FR-RAS-201); `PopLayer` applies effects, soft mask, opacity and blend mode in that order and composites under the current clip (chapter 25 §6.6, FR-RAS-200, FR-RAS-206); layers with empty bounds skip their content while balancing state (FR-RAS-207); layer surfaces come from the budget.
- Tests: native/crates/ps-compose/tests/layers.rs (nested isolated and non-isolated groups with opacity match `layers.txt` bit for bit; an empty-bounds layer leaves the surface unchanged and the stack balanced).

#### T26.09.02 — Blend modes

- Status: done
- Estimate: M
- Depends on: T26.09.01
- Spec: FR-NAT-066
- Files: native/crates/ps-compose/src/blend.rs, native/crates/ps-compose/src/blend_nonsep.rs, native/tests/fixtures/kernels/blend.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: The separable modes follow the W3C formulas on unpremultiplied float32 values and the non-separable modes use `Lum`, `ClipColor`, `SetLum`, `Sat` and `SetSat`, in the managed operation order without fused multiply-add, combined with the W3C general formula and rounded half up to 8 bits (chapter 25 §6.4, FR-RAS-202..204); `blend.txt` covers 4,096 (backdrop, source) pairs per mode including alpha 0 and 255 and unpremultiply edge cases.
- Tests: native/crates/ps-compose/tests/blend.rs (every case bit-exact for all 16 modes).

#### T26.09.03 — Soft masks

- Status: done
- Estimate: S
- Depends on: T26.09.01
- Spec: FR-NAT-066
- Files: native/crates/ps-compose/src/soft_mask.rs, native/tests/fixtures/kernels/softmask.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: Alpha masks multiply the layer by the mask sub-list's alpha, and luminosity masks by the BT.709 luminance of the mask composited on its backdrop colour (black by default) times its alpha, with the optional transfer function (FR-RAS-205); mask surfaces cover the layer bounds and come from the budget.
- Tests: native/crates/ps-compose/tests/soft_mask.rs (alpha and luminosity masks with and without a backdrop colour and a transfer function match `softmask.txt` bit for bit).

#### T26.09.04 — Blur, soft edge and glow

- Status: done
- Estimate: M
- Depends on: T26.09.01, T26.08.05, T26.07.04
- Spec: FR-NAT-066
- Files: native/crates/ps-compose/src/effects/mod.rs, native/crates/ps-compose/src/effects/blur.rs, native/crates/ps-compose/src/effects/soft_edge.rs, native/crates/ps-compose/src/effects/glow.rs, native/tests/fixtures/kernels/effects.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: Layer blur uses σ = radius ÷ 2 through `ps-image::blur`, clipping to the content bounds without grow and extending them by the radius with grow (FR-RAS-231, FR-RAS-238); soft edges and glow use the exact distance transform and the widths and feathers of the managed `EffectPipeline` (FR-RAS-232, FR-RAS-233); effect surfaces include the effect extents of FR-DLS-044 and use at least 16 bits per channel for intermediates; radii above `MaxBlurRadiusPoints` never reach the core (T26.09.06).
- Tests: native/crates/ps-compose/tests/effects_blur.rs (blur with and without grow, soft edge and glow at radii from 0.5 to 50 device pixels match `effects.txt` bit for bit).

#### T26.09.05 — Shadows, reflection, fill overlay and composition order

- Status: done
- Estimate: L
- Depends on: T26.09.04, T26.09.02
- Spec: FR-NAT-066
- Files: native/crates/ps-compose/src/effects/shadow.rs, native/crates/ps-compose/src/effects/inner_shadow.rs, native/crates/ps-compose/src/effects/reflection.rs, native/crates/ps-compose/src/effects/fill_overlay.rs, native/crates/ps-compose/src/effects/stack.rs, native/tests/fixtures/kernels/effects.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs
- Done when: Outer shadows (blur, scale and skew about the alignment point, offset by distance and direction with `ps-geom::math` sine and cosine, colourize, beneath the content), inner shadows (blurred inverted alpha, offset, colourized, source-atop inside the content), reflections (mirror about the alignment edge, alpha ramp, blur, scale, skew, offset, beneath the content) and fill overlays (paint blended inside the content alpha) follow chapter 25 §6.7 and FR-RAS-234..237; stacks apply soft edge, blur, inner shadow and fill overlay to the content, then output reflection, outer shadow, glow and content in that order (FR-RAS-230).
- Tests: native/crates/ps-compose/tests/effects_stack.rs (each effect alone with extreme parameters and the full stack match `effects.txt` bit for bit).

#### T26.09.06 — Unsupported-feature and degrade-limit detection

- Status: done
- Estimate: S
- Depends on: T26.09.05, T26.02.04, T26.04.05
- Spec: FR-NAT-073, FR-NAT-066
- Files: native/crates/powersharp-render/src/support.rs, native/crates/powersharp-render/src/render.rs, native/crates/powersharp-render/tests/support.rs, src/PowerSharp.Rendering.Native/Rendering/ManagedOnlyFeatures.cs, src/PowerSharp.Rendering.Native/Rendering/PageImages.cs, tests/PowerSharp.Rendering.Native.Tests/Rendering/UnsupportedFeatureTests.cs
- Done when: `support.rs` holds one table of implemented opcodes, paint kinds, blend modes, mask kinds and effects; `render_page` and `render_island` compare it with the decoder's feature set and run the layer depth and layer pixel pre-scan of T26.03.05 before any callback or write, returning `PS_ERR_UNSUPPORTED` with the first unsupported item in `last_error`; the binding sends pages whose effect radii exceed `MaxBlurRadiusPoints` straight to the managed backend, which clamps them with PS2502, because `PsContextOptions` carries no blur limit (gap reported); every fallback reports PS2604 at info severity and produces the managed bytes.
- Tests: native/crates/powersharp-render/tests/support.rs (each table entry, disabled through a test-only cargo feature named `test-disable-<entry>` such as `test-disable-blur`, makes a list using it return `PS_ERR_UNSUPPORTED` with the target untouched; with all features enabled no S03.12 scene is unsupported except the T03.14.06 sweep-gradient and composite-operator scenes, which S26.19 enables); tests/PowerSharp.Rendering.Native.Tests/Rendering/UnsupportedFeatureTests.cs (fallback pages equal the managed output with PS2604 at info severity; an over-limit blur page never calls `render_page`).

#### T26.09.07 — Composite and effect parity

- Status: done
- Estimate: S
- Depends on: T26.09.03, T26.09.06, T26.05.07
- Spec: FR-NAT-066, RR-NAT-003
- Files: tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs
- Done when: The `composite` and `effects` categories of S03.12, except the T03.14.06 composite-operator scenes (S26.19), pass `SceneParityTests` at 72, 96 and 300 DPI on linux-x64 and win-x64 without fallback, so every S03.12 scene except the T03.14.06 scenes now renders natively.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs with every category enabled except the T03.14.06 scenes.

### S26.10 — Raster islands and internal parallelism

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S26.09, S25.06
- Spec: FR-NAT-067..069, RR-NAT-004, FR-DLS-074
- Story: As a server developer, I want native raster islands and multi-threaded rendering of a single page, so that PDF and XPS exports with effects and large renders get faster without changing a single output byte.
- Acceptance criteria:
  1. `render_island` produces the managed island pixels for the requested layer, bounds, grid and backdrop option.
  2. With `max_threads` above 1 the context starts at most `max_threads − 1` workers lazily and joins them in `context_destroy`.
  3. Outputs for 1, 2, 3 and 8 threads are byte-identical on every golden file and island request.

#### T26.10.01 — render_island

- Status: done
- Estimate: M
- Depends on: T26.09.06, T26.19.03
- Spec: FR-NAT-067, FR-DLS-074, FR-DLS-079
- Files: native/crates/ps-compose/src/island.rs, native/crates/powersharp-render/src/render.rs, src/PowerSharp.Rendering/Raster/Islands/IslandPage.cs, src/PowerSharp.Rendering.Native/NativeRasterBackend.cs, tests/PowerSharp.Rendering.Native.Tests/Parity/IslandParityTests.cs
- Done when: `render_island` validates `PsIslandParams`, renders the layer at `layer_command_index` and its subtree with the island device transform into a transparent premultiplied target (FR-RAS-260), and with `PS_ISLAND_INCLUDE_BACKDROP` first draws the page content preceding the layer within the bounds (FR-RAS-261); islands that the fallback planner requests for sweep-gradient fills and for the isolated ancestor group of a composite-operator layer (FR-DLS-079) render with the S26.19 paths; a command index that is not a `PushLayer` returns `PS_ERR_INVALID_ARGUMENT`; the binding computes bounds, grid snapping and DPI reduction under `MaxIslandPixels` with the managed island helper, so PS2506 stays managed (FR-RAS-262, FR-RAS-263) and native and managed islands share one pixel grid.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Parity/IslandParityTests.cs (islands for every S03.12 effect, blend, sweep-gradient and composite-operator scene at 150 and 300 DPI, with and without backdrop, byte-identical to the managed island renderer; two adjacent islands meet without a seam).

#### T26.10.02 — Context worker pool

- Status: done
- Estimate: M
- Depends on: T26.03.06
- Spec: FR-NAT-069, FR-NAT-029, FR-NAT-033
- Files: native/crates/ps-compose/src/pool.rs, native/crates/powersharp-render/src/context.rs, native/crates/ps-compose/tests/pool.rs
- Done when: Each context owns a pool of at most `max_threads − 1` `std::thread` workers created on the first render that needs them, after the prefetch phase, so callbacks never run while workers exist (FR-NAT-029); work is handed out through a `Mutex` and `Condvar` queue owned by the context; `context_destroy` signals and joins every worker before freeing; a failed thread spawn makes the render continue on fewer threads with identical output; no static state is added.
- Tests: native/crates/ps-compose/tests/pool.rs (the worker count never exceeds `max_threads − 1`; `max_threads` 1 starts none; destroy joins all workers, checked with per-worker drop counters; a simulated spawn failure still renders correctly).

#### T26.10.03 — Band scheduler

- Status: done
- Estimate: M
- Depends on: T26.10.02, T26.09.07
- Spec: FR-NAT-068, RR-NAT-004
- Files: native/crates/ps-compose/src/bands.rs, native/crates/ps-compose/src/executor.rs, native/crates/ps-raster/src/scratch.rs, native/crates/ps-compose/tests/bands.rs
- Done when: With `max_threads` above 1 each step of the command stream with many pixels is split into bands of 64 rows (spec 26 §6.3); each band has its own scratch state (cell buffers, span buffers, clip-mask rows) and writes only its rows, with the calling thread acting as one worker; cancellation is polled per band; band scratch memory is budget-accounted and checked for the worst case before the workers start, so whether `PS_ERR_LIMIT` occurs does not depend on the thread count.
- Tests: native/crates/ps-compose/tests/bands.rs (content crossing band boundaries at every row offset 0–63 renders identically with 1 and 4 threads; each band writes only its rows, checked with guard rows between bands).

#### T26.10.04 — Tiled layers and effects across bands

- Status: done
- Estimate: M
- Depends on: T26.10.03
- Spec: FR-NAT-068, RR-NAT-004
- Files: native/crates/ps-compose/src/tiles.rs, native/crates/ps-compose/src/layer.rs, native/crates/ps-compose/src/effects/stack.rs, native/crates/ps-compose/tests/tiles.rs
- Done when: Layers and effects that span bands are drawn into a layer surface first, their passes cut into bands of 64 rows and strips of 16 columns that the workers take (spec 26 §6.3), with results identical to processing in one piece.
- Tests: native/crates/ps-compose/tests/tiles.rs (blur, glow and shadow layers larger than one tile and crossing bands render identically tiled and untiled and with 1, 3 and 8 threads).

#### T26.10.05 — Thread-count equivalence

- Status: done
- Estimate: S
- Depends on: T26.10.04, T26.10.01
- Spec: RR-NAT-004, FR-NAT-068, TR-NAT-011
- Files: native/crates/powersharp-render/tests/threads_equivalence.rs, .github/workflows/native.yml
- Done when: Every golden `.psdl` file and a set of island requests render byte-identically with `max_threads` 1, 2, 3 and 8 through the ABI; the `native` workflow runs the test on linux-x64, linux-arm64, win-x64 and osx-arm64, and on linux-x64 also under ThreadSanitizer with the pinned nightly toolchain.
- Tests: native/crates/powersharp-render/tests/threads_equivalence.rs in the `native` workflow.

### S26.11 — SIMD runtime detection and kernels

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S26.05
- Spec: FR-NAT-150..153
- Story: As a performance-focused user, I want vectorized kernels chosen at run time for the CPU, so that the core is fast on every machine while every path produces exactly the scalar path's bytes.
- Acceptance criteria:
  1. `cpu_features()` reports the detected level, and the kernel table is selected once per process, or per context when a test forces a path.
  2. SSE4.1, AVX2 and NEON paths produce surfaces byte-identical to the scalar path on every golden file.
  3. `PS_NATIVE_FORCE_SIMD` forces a path only when the binding passes it for tests, and the core reads no environment.
  4. The AVX-512 decision is recorded with benchmark evidence, and WebAssembly builds use `simd128` kernels when built with it.

#### T26.11.01 — CPU detection and kernel dispatch

- Status: done
- Estimate: M
- Depends on: T26.05.06
- Spec: FR-NAT-150, FR-NAT-033
- Files: native/crates/ps-simd/src/lib.rs, native/crates/ps-simd/src/detect.rs, native/crates/ps-simd/src/dispatch.rs, native/crates/ps-simd/src/kernels.rs, native/crates/powersharp-render/src/api.rs, native/include/powersharp_render.h
- Done when: Detection uses `is_x86_feature_detected!` and `is_aarch64_feature_detected!` once per process into an immutable `OnceLock`, the CPU feature set that FR-NAT-033 allows; `cpu_features()` returns the bits `PS_CPU_SSE2` (bit 0), `PS_CPU_SSE41` (1), `PS_CPU_AVX2` (2), `PS_CPU_AVX512` (3, meaning F, BW and VL), `PS_CPU_NEON` (16) and `PS_CPU_SIMD128` (24), declared in the header (spec 26 assigns no bits; gap reported); a `Kernels` table of function pointers (span composite, mask multiply, gradient span fill, bilinear and bicubic rows, blur passes, blend rows) is chosen for the highest available level, `#[target_feature(enable = …)]` implementations being called through `unsafe` blocks whose `SAFETY:` comments cite the detection result; the scalar table is the reference implementation.
- Tests: native/crates/ps-simd/tests/detect.rs (the bits match the standard detection macros; the chosen level is the highest available; the scalar table is always selectable).

#### T26.11.02 — SSE4.1 and AVX2 compositing and mask kernels

- Status: done
- Estimate: M
- Depends on: T26.11.01
- Spec: FR-NAT-150, FR-NAT-151
- Files: native/crates/ps-simd/src/x86/mod.rs, native/crates/ps-simd/src/x86/composite.rs, native/crates/ps-simd/src/x86/mask.rs, native/crates/ps-simd/src/x86/sse41.rs, native/crates/ps-simd/src/x86/avx2.rs
- Done when: Span source-over, coverage-to-alpha and mask-multiply kernels exist for SSE4.1 and AVX2 using integer arithmetic only (div255 by the same shift-and-add sequence as the scalar kernel), with scalar tails for partial vectors and no read or write outside the row slices.
- Tests: native/crates/ps-simd/tests/x86_composite.rs (random rows of every length from 0 to 257 give bytes identical to the scalar kernels for each level the runner supports).

#### T26.11.03 — SSE4.1 and AVX2 paint, sampling, blend and blur kernels

- Status: done
- Estimate: L
- Depends on: T26.11.02
- Spec: FR-NAT-150, FR-NAT-151
- Files: native/crates/ps-simd/src/x86/gradient.rs, native/crates/ps-simd/src/x86/sample.rs, native/crates/ps-simd/src/x86/blend.rs, native/crates/ps-simd/src/x86/blur.rs, native/xtask/src/simd_scan.rs
- Done when: Gradient span fill (t computation and table lookup), bilinear and bicubic row sampling, blend rows and blur passes exist for SSE4.1 and AVX2; float kernels perform the scalar operations lane by lane in the scalar order, with no fused multiply-add, no approximate reciprocal or reciprocal-square-root instructions and no reassociated horizontal sums; `cargo xtask test` scans `ps-simd` and fails on `fmadd`, `fmsub`, `rcp` and `rsqrt` intrinsics.
- Tests: native/crates/ps-simd/tests/x86_paint.rs (random inputs give bytes identical to the scalar kernels for each level the runner supports); unit tests in native/xtask/src/simd_scan.rs (a fixture source using `_mm256_fmadd_ps` is rejected).

#### T26.11.04 — NEON kernels

- Status: done
- Estimate: L
- Depends on: T26.11.03
- Spec: FR-NAT-150, FR-NAT-151
- Files: native/crates/ps-simd/src/aarch64/mod.rs, native/crates/ps-simd/src/aarch64/composite.rs, native/crates/ps-simd/src/aarch64/mask.rs, native/crates/ps-simd/src/aarch64/gradient.rs, native/crates/ps-simd/src/aarch64/sample.rs, native/crates/ps-simd/src/aarch64/blend.rs, native/crates/ps-simd/src/aarch64/blur.rs, native/xtask/src/simd_scan.rs
- Done when: The kernel set of T26.11.02 and T26.11.03 exists for NEON, the AArch64 baseline, under the same arithmetic rules, and the source scan also rejects `vfma`, `vfms`, `vrecpe` and `vrsqrte`; 32-bit ARM targets (linux-arm, android-arm) use the scalar table.
- Tests: native/crates/ps-simd/tests/neon.rs on linux-arm64 and osx-arm64 runners (random rows give bytes identical to the scalar kernels).

#### T26.11.05 — Forced SIMD path and equivalence

- Status: review (green runs of the jobs checks and parity with the test of each level)
- Estimate: M
- Depends on: T26.11.03, T26.11.04, T26.04.07
- Spec: FR-NAT-152, FR-NAT-151, FR-NAT-243, FR-NAT-022
- Files: native/crates/powersharp-render/src/abi_types.rs, native/crates/powersharp-render/src/context.rs, native/include/powersharp_render.h, native/crates/ps-abi-tests/baseline/layout-ptr64.txt, native/crates/ps-abi-tests/baseline/layout-ptr32.txt, src/PowerSharp.Rendering.Native/Interop/PsStructs.cs, src/PowerSharp.Rendering.Native/Rendering/ContextPool.cs, native/crates/powersharp-render/tests/simd_equivalence.rs, tests/PowerSharp.Rendering.Native.Tests/Rendering/ForcedSimdTests.cs
- Done when: The binding passes the forced path in the `simd_override` field of `PsContextOptions` (spec 26 §3.2: 0 auto, 1 scalar, 2 sse41, 3 avx2, 4 avx512, 5 neon), as FR-NAT-152 and FR-NAT-243 require; a context uses the forced kernel table, and a level the CPU lacks makes `context_create` fail with `PS_ERR_UNSUPPORTED`; the binding reads `PS_NATIVE_FORCE_SIMD` (`scalar`, `sse41`, `avx2`, `avx512`, `neon`) only when the AppContext switch `PowerSharp.Rendering.Native.AllowForcedSimd` is set, which only test projects set, and ignores it otherwise.
- Tests: native/crates/powersharp-render/tests/simd_equivalence.rs (every golden file renders byte-identically under each level the runner supports, on linux-x64, win-x64, linux-arm64 and osx-arm64); tests/PowerSharp.Rendering.Native.Tests/Rendering/ForcedSimdTests.cs (the variable is ignored without the switch and honoured with it; an unavailable level falls back with PS2603).

#### T26.11.06 — AVX-512 kernels and evaluation

- Status: todo
- Milestone: M7
- Priority: P2
- Estimate: M
- Depends on: T26.11.05, T35.05.01
- Spec: FR-NAT-150, FR-NAT-151
- Files: native/crates/ps-simd/src/x86/avx512.rs, native/crates/ps-simd/src/dispatch.rs, docs/native/avx512-evaluation.md
- Done when: AVX-512 (F, BW, VL) versions of the span-composite, gradient and blur kernels exist behind `PS_CPU_AVX512` and pass the equivalence tests on an AVX-512 runner; the document records chapter 35 render-suite timings with AVX2 and AVX-512 on at least two CPU generations and the decision on spec 26 open question 6 (selected automatically, or selectable only by force).
- Tests: native/crates/ps-simd/tests/x86_paint.rs and native/crates/powersharp-render/tests/simd_equivalence.rs on an AVX-512 runner; the decision record reviewed in the PR.

#### T26.11.07 — WebAssembly simd128 kernels

- Status: todo
- Milestone: M7
- Priority: P3
- Estimate: S
- Depends on: T26.11.02, T26.12.05
- Spec: FR-NAT-153
- Files: native/crates/ps-simd/src/wasm/simd128.rs, native/crates/ps-simd/src/dispatch.rs, native/crates/ps-simd/tests/wasm.rs
- Done when: Builds with `-C target-feature=+simd128` select `simd128` versions of the compositing and gradient kernels at compile time, because WebAssembly has no runtime feature detection, and builds without it use the scalar table; `cpu_features()` reports `PS_CPU_SIMD128` exactly when the `simd128` table is compiled in.
- Tests: native/crates/ps-simd/tests/wasm.rs under Node.js for `wasm32-unknown-emscripten` in the weekly workflow (random rows give bytes identical to the scalar kernels).

### S26.12 — Platform builds

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S26.01, T02.07.01
- Spec: FR-NAT-120..126, FR-PLT-034
- Story: As a platform maintainer, I want the core built and tested for every RID that chapter 02 marks for native support, so that each runtime package asset is a tested binary and RIDs without one fall back to managed rendering.
- Acceptance criteria:
  1. `cargo xtask build --rid <rid>` produces the spec 26 §6.5 artifact for every P0, P1 and P2 RID, and the P3 RIDs build in best-effort jobs.
  2. Linux glibc assets need no symbol version above `GLIBC_2.17`, and musl assets have no dynamic dependencies.
  3. Android assets are aligned for 16 KB pages, and the Apple static libraries carry their link requirements in the `buildTransitive` targets.
  4. Each RID runs the native unit tests and the ABI conformance tests natively or under emulation.

#### T26.12.01 — Desktop and server targets

- Status: review (first run of the jobs build for Windows)
- Estimate: M
- Depends on: T26.01.06, T02.07.04
- Spec: FR-NAT-120, FR-NAT-126
- Files: native/xtask/src/build.rs, native/xtask/src/rids.rs, native/xtask/src/test.rs, native/.cargo/config.toml, .github/workflows/native.yml
- Done when: `cargo xtask build --rid` builds win-x64, win-x86, win-arm64, linux-x64, linux-arm64, linux-arm, linux-musl-x64, linux-musl-arm64, osx-x64 and osx-arm64 with per-target settings (static CRT on MSVC so the DLL needs no Visual C++ redistributable, a build ID on ELF and Mach-O outputs, symbol files beside each asset); every E26 crate compiles warning-free for each triple; the S02.07 matrix calls this command; `cargo xtask test --rid <rid>` runs the unit and ABI conformance tests on the runner, win-x86 on win-x64 runners and linux-arm under QEMU user mode.
- Tests: A dispatched `native` run produces the ten assets with their symbol files and passes the tests for each (link recorded).

#### T26.12.02 — glibc 2.17 floor and static musl

- Status: review (first run of the jobs build for glibc, musl and linux-arm, and of the load check in Alpine)
- Estimate: S
- Depends on: T26.12.01
- Spec: FR-NAT-121
- Files: native/xtask/src/elf.rs, native/xtask/src/build.rs, native/xtask/tests/elf.rs
- Done when: Linux glibc RIDs build against glibc 2.17 with the toolchain S02.07 provides (`cargo-zigbuild` with the `.2.17` target suffix, or the manylinux2014 container); a std-only ELF reader in xtask fails the build when `.gnu.version_r` requires a `GLIBC_` version above 2.17 or when a musl asset needs another library than the musl C library; each musl asset is loaded by the .NET runtime in an Alpine container and renders a page (spec 26 FR-NAT-121: the Rust standard library is linked statically, and the only `DT_NEEDED` entry is the C library of musl, since a second C library in a process that .NET started with the first is never initialised).
- Tests: native/xtask/tests/elf.rs (minimal ELF images built in the test that need `GLIBC_2.18` or, for musl, need another library than the C library are rejected; compliant images pass); the Alpine load check in a dispatched run (link recorded).

#### T26.12.03 — Android ABIs with 16 KB pages

- Status: review (first run of the Android emulator)
- Estimate: M
- Depends on: T26.12.01, T02.07.05
- Spec: FR-NAT-122, FR-NAT-126
- Files: native/xtask/src/android.rs, native/xtask/src/elf.rs, native/.cargo/config.toml, .github/workflows/native.yml
- Done when: android-arm64, android-x64, android-arm and android-x86 each build one `libpowersharp_render.so` with the NDK pinned by S02.07, linked with `-z max-page-size=16384`; xtask fails the build when any `PT_LOAD` segment is aligned below 0x4000; `cargo xtask test --rid android-x64` pushes the unit and ABI test binaries to an emulator with `adb` and runs them.
- Tests: native/xtask/tests/elf.rs (a 4 KB-aligned image is rejected); a weekly run passes the tests on the android-x64 emulator (link recorded).

#### T26.12.04 — Apple static libraries and link requirements

- Status: review (first run of the iOS simulator and of the link for iOS and tvOS)
- Estimate: M
- Depends on: T26.12.01, T02.07.05
- Spec: FR-NAT-123, FR-NAT-126
- Files: native/xtask/src/apple.rs, native/rust-toolchain.toml, src/PowerSharp.Rendering.Native/buildTransitive/PowerSharp.Rendering.Native.targets, docs/native/tvos-toolchain.md
- Done when: ios-arm64, iossimulator-arm64, iossimulator-x64, tvos-arm64, tvossimulator-arm64, maccatalyst-arm64 and maccatalyst-x64 build `libpowersharp_render.a` as deterministic archives; tvOS uses the pinned stable toolchain if it ships the tvOS standard library, otherwise `-Zbuild-std` on a pinned nightly, and `tvos-toolchain.md` records the choice (spec 26 open question 2); the system libraries that `rustc --print native-static-libs` reports become `LinkerFlags` on the `NativeReference` items of the S02.07 `buildTransitive` targets; `cargo xtask test --rid iossimulator-arm64` runs the unit and ABI tests in the simulator.
- Tests: A weekly run builds all seven libraries and passes the simulator tests (link recorded); a C program linked against each device library with only the recorded flags has no undefined symbols.

#### T26.12.05 — WebAssembly static library

- Status: todo
- Priority: P3
- Estimate: S
- Depends on: T26.12.01, T26.10.02, T02.07.05
- Spec: FR-NAT-124, FR-NAT-153
- Files: native/xtask/src/wasm.rs, native/crates/ps-compose/src/pool.rs, .github/workflows/native.yml
- Done when: The weekly workflow builds `wasm32-unknown-emscripten` as a static library with a pinned Emscripten SDK in a `continue-on-error` job; without the `atomics` target feature the context never starts workers, whatever `max_threads` says; the browser-wasm smoke app links the library through the S02.07 `NativeFileReference` target.
- Tests: The weekly job builds the library and the browser-wasm smoke app renders a slide with it in headless Chromium, or the job reports its failure without failing the workflow (link recorded).

#### T26.12.06 — RISC-V 64 and LoongArch 64

- Status: todo
- Priority: P3
- Estimate: S
- Depends on: T26.12.01
- Spec: FR-NAT-125, FR-NAT-126
- Files: native/xtask/src/rids.rs, .github/workflows/native.yml
- Done when: The weekly workflow cross-builds `riscv64gc-unknown-linux-gnu` and `loongarch64-unknown-linux-gnu` shared objects and runs the unit and ABI tests under QEMU user mode in `continue-on-error` jobs, uploading `native-linux-riscv64` and `native-linux-loongarch64` artifacts when they pass.
- Tests: The weekly run's results for both RIDs (link recorded).

### S26.13 — Parity testing

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S36.07, S26.09
- Spec: RR-NAT-002..003, TR-NAT-004
- Story: As the project owner, I want the native core continuously compared with the managed backend on the parity corpus, so that every divergence is caught, explained and fixed before it reaches users.
- Acceptance criteria:
  1. The parity harness runs the native backend on the conformance scenes and the parity corpus on every change under `/native` and nightly on every native RID that can run in CI.
  2. Each page reports the share of pixels within 2/255, the maximum difference and SSIM, and fails outside the 03 §7 tolerance.
  3. Integer-exact conformance scenes are byte-identical to their golden images.
  4. Every failure is reproducible from its report entry and reducible to the first divergent command.

#### T26.13.01 — Native backend in the parity harness

- Status: done
- Estimate: M
- Depends on: T26.09.07, T26.19.04, S36.07, S25.13
- Spec: RR-NAT-002, RR-NAT-003, RR-DLS-002, RR-DLS-003
- Files: tests/PowerSharp.Rendering.Native.Tests/Parity/NativeParitySuite.cs, native/crates/powersharp-render/Cargo.toml, native/crates/powersharp-render/src/render.rs
- Done when: `NativeParitySuite` registers `NativeRasterBackend` (`NativeMode.Prefer`, any fallback counted as a failure) with the S36.07 harness against the managed reference, renders the S03.12 scenes against the S25.13 golden images (byte-identical for integer-exact scenes) and every parity-corpus page at the corpus DPIs, and applies the 03 §7 tolerance: at least 99.9% of pixels within 2/255 per channel, none beyond 16/255, and SSIM of at least 0.995 per page.
- Tests: The suite itself, plus a negative test with a library built with the test-only `parity-perturb` feature (adds 3/255 to one pixel in 1,000), which must fail.

#### T26.13.02 — Parity job on every native RID

- Status: todo
- Estimate: S
- Depends on: T26.13.01, T02.07.04
- Spec: TR-NAT-004
- Files: .github/workflows/native.yml
- Done when: The `parity` job of S02.07 runs `NativeParitySuite` with the per-RID assets of the S02.07 build matrix on every change under `native/` for the Tier 1 RIDs and nightly for every native RID that can execute in CI (Tier 2 RIDs natively or under emulation), uploads the report and difference images, and fails on any tolerance violation.
- Tests: A dispatched nightly run covers each RID (link recorded); a branch built with `parity-perturb` turns the job red.

#### T26.13.03 — Tolerance reports

- Status: done
- Estimate: S
- Depends on: T26.13.01
- Spec: RR-NAT-002, TR-NAT-004
- Files: tests/PowerSharp.Rendering.Native.Tests/Parity/ParityReport.cs, tests/PowerSharp.Rendering.Native.Tests/Parity/parity-report.schema.json, tests/PowerSharp.Rendering.Native.Tests/Parity/ParityReportTests.cs
- Done when: Each run writes `parity-report.json` (per page: corpus ID, page index, DPI, RID, commit, share of pixels within 2/255, maximum difference, SSIM, first differing pixel, pass or fail) and a Markdown summary sorted by lowest SSIM, plus amplified difference images for failing pages; the JSON validates against the committed schema.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Parity/ParityReportTests.cs (reports for synthetic surfaces with known differences; schema validation; summary ordering).

#### T26.13.04 — Triage workflow and parity reducer

- Status: done
- Estimate: S
- Depends on: T26.13.03
- Spec: RR-NAT-002, RR-NAT-003
- Files: tests/PowerSharp.Rendering.Native.Tests/Parity/ParityReducer.cs, tests/PowerSharp.Rendering.Native.Tests/Parity/ParityReducerTests.cs, docs/native/parity-triage.md, .github/ISSUE_TEMPLATE/native-parity.md, .github/workflows/native.yml, tests/PowerSharp.Eng.Tests/Native/ParityIssuesJobTests.cs
- Done when: `ParityReducer` renders growing command prefixes of a failing page with both backends, finds the first command after which the outputs leave the tolerance, and writes a reduced `.dl.txt` holding that command and its scope chain; the triage guide covers reproducing a report entry locally, reducing it, adding the reduced list as a regression case under `tests/scenes/regressions/`, and deciding whether the managed or the native side is wrong; failing nightly runs open an issue from the template with the report entry.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Parity/ParityReducerTests.cs (a divergence injected through `FakeNativeApi` at command 17 of 40 is located at command 17).

### S26.14 — Fuzzing, sanitizers, Miri and unsafe audit

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S26.02, S26.09
- Spec: TR-NAT-005..006, FR-NAT-032, FR-NAT-004
- Story: As a security reviewer, I want the core fuzzed, run under sanitizers and Miri, and its unsafe code inventoried, so that untrusted display lists and API misuse cannot crash or corrupt the host process.
- Acceptance criteria:
  1. cargo-fuzz targets for the decoder, random command streams, resampling, blur and ABI call sequences run nightly for at least one CPU hour each with no crash, panic, hang or limit violation.
  2. Unit tests and fuzz-corpus replays pass under AddressSanitizer and LeakSanitizer on linux-x64.
  3. Crates with `unsafe` code pass their unit tests under Miri.
  4. Every `unsafe` block is listed with its `SAFETY:` argument, and a release is blocked unless the nightly fuzz runs of its native source commit are clean.

#### T26.14.01 — Decoder and command-stream fuzz targets

- Status: done
- Estimate: M
- Depends on: T26.02.06, T26.09.07, T26.19.03
- Spec: TR-NAT-005, FR-NAT-032, FR-NAT-240
- Files: native/fuzz/Cargo.toml, native/fuzz/fuzz_targets/decode.rs, native/fuzz/fuzz_targets/render_commands.rs, native/fuzz/src/gen.rs, native/fuzz/src/budget_alloc.rs, native/fuzz/seeds/README.md, native/DEPENDENCIES.md
- Done when: `decode` feeds arbitrary bytes to `display_list_load`; `render_commands` builds structurally valid lists from the fuzz input (random paths, paints including sweep gradients, strokes, layers with every blend mode and composite operator, effects, clips and command streams within small limits) and renders them into a 256 × 256 target with recording callbacks; both accept only defined statuses, turn panics into crashes (`panic = "abort"`), run under an allocator that aborts on any allocation beyond `memory_budget_bytes`, and are seeded from `tests/fixtures/psdl/` and the malformed fixtures; `native/DEPENDENCIES.md` says that the targets need no third-party crate, because they have a driver of their own with the coverage counters of the compiler (D-168).
- Tests: `decode -runs=100000` and `render_commands -runs=20000` finish without findings (`native/fuzz/seeds/README.md` has the commands); the nightly job is T26.14.03.

#### T26.14.02 — Resample, blur and ABI call-sequence fuzz targets

- Status: done
- Estimate: S
- Depends on: T26.14.01, T26.08.05
- Spec: TR-NAT-005, FR-NAT-032
- Files: native/fuzz/fuzz_targets/resample.rs, native/fuzz/fuzz_targets/blur.rs, native/fuzz/fuzz_targets/abi_sequence.rs, native/fuzz/src/driver.rs, native/fuzz/src/pixels.rs, native/fuzz/src/sequence.rs, native/fuzz/tests/repeat.rs
- Done when: `resample` and `blur` fuzz sizes, strides, filters and σ values (non-finite included); `abi_sequence` drives random sequences of context, load, render, island, resample, blur, `last_error`, release and destroy calls with valid, null and wrong-kind handles and random struct sizes, never passing dangling pointers; every call returns a defined status.
- Tests: Each target runs 100,000 iterations without findings locally and in the nightly job.

#### T26.14.03 — Nightly fuzz job

- Status: review (first night of the five fuzz jobs, and a branch with a planted panic)
- Estimate: S
- Depends on: T26.14.01
- Spec: TR-NAT-005
- Files: .github/workflows/native.yml, native/xtask/src/fuzz.rs
- Done when: `cargo xtask fuzz --target <name> --seconds <n>` builds and runs the targets of `native/fuzz`; a nightly job runs each target for at least one CPU hour (the driver ends an input after 10 s, and the allocator of the targets limits the memory of each call), keeps a minimized corpus in the cache per target, keeps crash inputs in the private finding store of the runner (FR-TST-500), opens one report per new signature (a draft security advisory when it can be a vulnerability, otherwise a public issue), and records the result per native source commit for the release guard of T26.14.06.
- Tests: A dispatched run completes every target (link recorded); a branch with a planted panic in the decoder produces a finding in the store and a red job.

#### T26.14.04 — AddressSanitizer and LeakSanitizer job

- Status: review (native run 12 is green; missing is a branch that leaks one context and must fail with a report of LeakSanitizer)
- Estimate: S
- Depends on: T26.14.01
- Spec: TR-NAT-006
- Files: .github/workflows/native.yml, native/xtask/src/sanitize.rs, eng/ci/annotate.sh, native/fuzz/src/driver.rs, native/docs/sanitizers.md
- Done when: On linux-x64 with the pinned nightly toolchain, `cargo xtask test --sanitize address` runs every crate's unit tests, the C harness and replays of every fuzz corpus (and 5,000 new inputs of every target, because a target without a finding has no corpus) with `-Zsanitizer=address` and `-Zbuild-std` and with LeakSanitizer enabled (`detect_leaks=1`), extending the S02.07 sanitizer job; any report fails the job.
- Tests: A dispatched run is green; a branch that leaks one context in a test fails with a LeakSanitizer report (link recorded).

#### T26.14.05 — Miri job

- Status: todo
- Estimate: S
- Depends on: T26.14.01
- Spec: TR-NAT-006, FR-NAT-004
- Files: .github/workflows/native.yml, native/xtask/src/miri.rs
- Done when: `cargo xtask test --miri` runs `cargo miri test` with `-Zmiri-strict-provenance` for every crate containing `unsafe` (powersharp-render, ps-raster, and ps-simd with the scalar table forced), skipping only tests that call the C harness, each skip listed with its reason in `miri.rs`.
- Tests: A dispatched run is green; a branch whose test reads one byte past a surface row fails under Miri (link recorded).

#### T26.14.06 — Unsafe inventory and no-panic release guard

- Status: todo
- Estimate: S
- Depends on: T26.14.03, T26.14.05
- Spec: FR-NAT-032, FR-NAT-004
- Files: native/xtask/src/unsafe_report.rs, native/UNSAFE.md, .github/workflows/release.yml
- Done when: `cargo xtask test` regenerates `native/UNSAFE.md` (every `unsafe` block and `unsafe fn` with crate, file, line and its `SAFETY:` text) and fails when the committed file is stale or a block lacks its comment, so each new block is reviewed in its pull request; the release workflow fails unless the nightly fuzz job passed for the release's native source commit (FR-NAT-032).
- Tests: Unit tests in native/xtask/src/unsafe_report.rs over fixture sources (a block with and without a comment, `unsafe` inside a string literal); a dry-run release on a commit without a clean fuzz record fails (link recorded).

#### T26.14.07 — ABI tests under the sanitizers of NFR-NFR-178

- Status: todo
- Estimate: S
- Depends on: T26.14.04, T26.14.05
- Spec: NFR-NFR-178, TR-NAT-006
- Files: .github/workflows/native.yml, native/xtask/src/sanitize.rs, native/docs/sanitizers.md
- Done when: The C ABI tests (the Rust integration tests and the managed binding tests of S26.04) run on linux-x64 under AddressSanitizer, and the undefined-behaviour check is run by Miri for every crate with `unsafe` code (rustc has no UndefinedBehaviorSanitizer runtime), so that `native/docs/sanitizers.md` names the tool that satisfies each half of NFR-NFR-178 and TR-NAT-006 and the release workflow fails when either run is missing for the release commit.
- Tests: A dispatched run is green and its link is recorded; a branch with a planted out-of-bounds read in an ABI test fails the AddressSanitizer job (link recorded); a dry-run release without the sanitizer record fails.

### S26.15 — Enablement gate

- Status: todo
- Milestone: M7
- Priority: P1
- Depends on: T26.13.01, S26.10
- Spec: FR-NAT-190..194, NFR-NAT-001..005, TR-NAT-012
- Story: As the project owner, I want the core enabled by default only on RIDs where it is measured at least 1.5× faster and passes parity, so that `Auto` users get speed without risk and every decision is traceable to evidence.
- Acceptance criteria:
  1. `cargo xtask gate --rid <rid>` produces `native/gate/<rid>.json` with commit, toolchain, runner CPU, per-page times, speedup, parity result and decision.
  2. The binding's gate table is generated from those files at pack time, and `Auto` enables the core only for enabled RIDs at or above the benchmarked CPU level.
  3. A release never enables a RID whose gate result predates its native source commit.
  4. The native performance budgets NFR-NAT-001..005 are measured in the nightly performance suite.

#### T26.15.01 — Gate xtask

- Status: todo
- Estimate: M
- Depends on: T26.10.05, T26.13.01, T35.01.01, T35.01.02, T35.05.01
- Spec: FR-NAT-190, FR-NAT-191
- Files: native/xtask/src/gate.rs, native/xtask/src/stats.rs
- Done when: `cargo xtask gate --rid <rid>` builds the native asset, runs the chapter 35 render benchmark suite with the managed and the native backend on the RID's reference runner (3 warm-ups and 15 timed renders per page at the suite resolution), computes t_m(p) and t_n(p) as medians and the speedup exp(mean over p of ln(t_m(p) ÷ t_n(p))) of spec 26 §6.4, reads the parity result of the same commit and RID from the parity job, and sets the decision to `enabled` only when the speedup is at least 1.5 and parity passed.
- Tests: Unit tests in native/xtask/src/stats.rs (medians of odd and even counts; the geometric mean against hand-computed values; decisions at speedups 1.49, 1.50 and 1.51 and with parity failed).

#### T26.15.02 — Gate results and the generated gate table

- Status: todo
- Estimate: M
- Depends on: T26.15.01, T26.04.06
- Spec: FR-NAT-192, TR-NAT-012
- Files: native/gate/gate.schema.json, native/gate/README.md, native/xtask/src/pack.rs, src/PowerSharp.Rendering.Native/Gate/GateTable.g.cs, src/PowerSharp.Rendering.Native/Gate/GateTable.cs, tests/PowerSharp.Rendering.Native.Tests/Gate/GateTableTests.cs
- Done when: `native/gate/<rid>.json` records schema version, commit, native source commit, toolchain, runner CPU model and feature level, per-page medians, speedup, parity result with its run link, and decision, and validates against `gate.schema.json`; `cargo xtask pack` compiles every gate file into `GateTable.g.cs` (RID, decision, CPU level, speedup, commit) read by `GateTable`; this is the binding's only generated gate table (E35 also plans one, `NativeDefaults.g.cs` with a 1.3 threshold; overlap reported).
- Tests: tests/PowerSharp.Rendering.Native.Tests/Gate/GateTableTests.cs (the table generated from fixture gate files; an invalid file fails pack; a RID without a file is disabled).

#### T26.15.03 — CPU feature level check

- Status: todo
- Estimate: S
- Depends on: T26.15.02, T26.11.01
- Spec: FR-NAT-193
- Files: src/PowerSharp.Rendering.Native/Gate/GateTable.cs, src/PowerSharp.Rendering.Native/NativeRenderCore.cs, tests/PowerSharp.Rendering.Native.Tests/Gate/CpuLevelTests.cs
- Done when: Each gate entry records the CPU feature level benchmarked as `cpu_features()` bits (for example SSE4.1 with AVX2, or NEON); `Auto` enables the core only when the loaded library's `cpu_features()` contain every bit of that level, otherwise it stays managed and reports PS2605 naming the RID, the required level and the detected bits.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Gate/CpuLevelTests.cs (an AVX2 entry with SSE4.1-only and with AVX2 detection; a NEON entry; the PS2605 text).

#### T26.15.04 — Release guard for stale gate results

- Status: todo
- Estimate: S
- Depends on: T26.15.02
- Spec: FR-NAT-194
- Files: native/xtask/src/pack.rs, .github/workflows/release.yml
- Done when: `cargo xtask pack --release` determines the release's native source commit (the last commit touching `native/`) and marks every gate entry whose commit is neither that commit nor a descendant of it (`git merge-base --is-ancestor`) as disabled in the generated table, listing each in the release summary; the release workflow runs pack in this mode.
- Tests: Unit tests in native/xtask/src/pack.rs with a fixture repository (gate commit before, equal to and after the native source commit); a dry-run release with a stale gate file ships that RID disabled (link recorded).

#### T26.15.05 — Native performance budgets

- Status: todo
- Estimate: M
- Depends on: T26.10.05, T35.01.03, T35.05.01
- Spec: NFR-NAT-001, NFR-NAT-002, NFR-NAT-003, NFR-NAT-004, NFR-NAT-005
- Files: benchmarks/PowerSharp.Benchmarks/Native/NativeRenderBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Native/NativeStartupBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Native/NativeCallOverheadBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Native/NativeMemoryBenchmarks.cs
- Done when: Nightly benchmarks on the reference runners measure single-threaded native against managed rendering of the typical slide at 1920 × 1080 (at least 1.5×, target 2.5× on x64 with AVX2), 4-thread against 1-thread native rendering at 3840 × 2160 (at least 2.8×), library load plus first context creation in a fresh process (under 5 ms), per-page call overhead with an empty display list excluding image materialization (under 50 µs), and native peak memory against the managed peak for the same page (not above it); results go to the E35 trend store, a miss of a MUST budget fails the nightly performance job, and a miss of the 2.5× target is reported as a warning.
- Tests: The benchmarks themselves in the nightly performance job (trend entries recorded).

#### T26.15.06 — Gate runs for every native RID

- Status: todo
- Estimate: S
- Depends on: T26.15.04, T26.15.05, T26.13.02
- Spec: TR-NAT-012, FR-NAT-191
- Files: .github/workflows/native.yml, native/gate/README.md
- Done when: A `gate` job, dispatched on release candidates, runs `cargo xtask gate` on the reference runner of each RID that has one and opens a pull request updating `native/gate/<rid>.json`; RIDs without a reference runner have no gate file and stay opt-in (spec 26 open question 8); the README lists each RID's runner and its latest decision.
- Tests: A dispatched run produces gate files for win-x64, linux-x64, linux-arm64 and osx-arm64 (link recorded).

### S26.16 — Supply chain, reproducible builds and packaging

- Status: todo
- Milestone: M7
- Priority: P1
- Depends on: T02.06.02, T02.06.04, T02.06.05, T02.06.06
- Spec: FR-NAT-210..217, TR-NAT-007, TR-NAT-013, NFR-NAT-007
- Story: As a security-conscious adopter, I want the native package built only from approved MIT-compatible crates, reproducible byte for byte, signed, documented by notices and an SBOM, and within its size budget, so that I can audit and trust what I ship.
- Acceptance criteria:
  1. `cargo-deny` and `cargo-about` run on every change under `/native` and fail on a disallowed license, a RustSec advisory, a source other than crates.io or a banned crate.
  2. The release workflow builds every RID it ships twice in clean environments, and the outputs are byte-identical.
  3. `PowerSharp.Rendering.Native` contains the binding, the `runtimes/<rid>/native/` assets, the Apple `buildTransitive` targets, `THIRD-PARTY-NOTICES.txt` and an SBOM, while symbol files are published only as release assets.
  4. Binaries are signed where owner certificates exist, dynamic libraries stay at most 3 MB and static libraries at most 10 MB.

#### T26.16.01 — Banned-crate policy and dependency register

- Status: review (a branch that adds a banned crate and must fail)
- Estimate: S
- Depends on: T26.01.06
- Spec: FR-NAT-210, FR-NAT-211, FR-NAT-212, TR-NAT-013
- Files: native/deny.toml, native/DEPENDENCIES.md, native/xtask/src/deps.rs, .github/workflows/native.yml
- Done when: The S02.07 `deny.toml` (licenses MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, Zlib, ISC and Unicode-3.0; RustSec advisories denied; crates.io the only source) gains a `[bans]` deny list naming crates that do file or network I/O, spawn threads (for example `rayon`, `tokio`, `async-std`) or bind system libraries, each entry with its reason; `cargo xtask test` fails when a non-workspace crate of the locked graph is missing from `DEPENDENCIES.md`, when a runtime dependency of a core crate has no approval entry, or when any `-sys` crate is in a core crate's runtime graph; `cargo deny check` and `cargo about generate` run on every change under `native/`.
- Tests: Unit tests in native/xtask/src/deps.rs (fixture `cargo metadata` output with an unlisted crate, a `-sys` runtime crate and an approved build-only crate); a branch adding `rayon` to ps-compose fails `cargo deny check bans` (link recorded).

#### T26.16.02 — Notices and native SBOM

- Status: review (first run of `cargo xtask pack` with cargo-about on GitHub)
- Estimate: S
- Depends on: T26.16.01, T02.06.04
- Spec: FR-NAT-214, FR-PLT-037
- Files: native/xtask/src/sbom.rs, native/xtask/src/pack.rs, src/PowerSharp.Rendering.Native/PowerSharp.Rendering.Native.csproj
- Done when: `cargo xtask pack` regenerates `THIRD-PARTY-NOTICES.txt` from the locked graph with the S02.07 cargo-about templates, fails when it differs from the committed file, copies it into the package staging directory, and writes an SPDX JSON SBOM of the native binaries' crate graph (name, version, license, checksum, crates.io download location) that the S02.06 package SBOM step includes; the packed `PowerSharp.Rendering.Native` contains both files.
- Tests: Unit tests in native/xtask/src/sbom.rs (the SBOM of a fixture graph validates against the SPDX JSON schema); the S02.06 package verifier finds both files in a packed fixture package.

#### T26.16.03 — Reproducibility double build for every RID

- Status: todo
- Estimate: M
- Depends on: T26.12.02, T26.12.03, T26.12.04
- Spec: FR-NAT-213, TR-NAT-007, FR-PLT-033
- Files: native/xtask/src/repro.rs, .github/workflows/release.yml
- Done when: `cargo xtask repro-check --rid <rid>` builds twice in two fresh directories at different absolute paths with separate `CARGO_TARGET_DIR` and `CARGO_HOME`, `--locked`, the pinned toolchain, `--remap-path-prefix` for the workspace, cargo home and rustup home, `SOURCE_DATE_EPOCH` from the commit time and deterministic static archives (`ZERO_AR_DATE=1` and deterministic `ar` mode on Apple), then compares the SHA-256 of every output and prints the first differing byte offset on mismatch; the release workflow runs it for every RID it ships, before signing, extending the four-RID S02.07 double-build job.
- Tests: Unit tests in native/xtask/src/repro.rs for the comparison and its report; a dry-run release passes for every RID; a branch embedding an unremapped `file!()` path fails (links recorded).

#### T26.16.04 — Package layout and symbol publication

- Status: todo
- Estimate: M
- Depends on: T26.16.02, T26.15.02
- Spec: FR-NAT-214, FR-NAT-215, FR-PLT-047
- Files: native/xtask/src/pack.rs, src/PowerSharp.Rendering.Native/PowerSharp.Rendering.Native.csproj, src/PowerSharp.Rendering.Native/buildTransitive/PowerSharp.Rendering.Native.targets, eng/package-layouts.json, .github/workflows/release.yml
- Done when: `cargo xtask pack --artifacts <dir> --out <dir>` lays out `runtimes/<rid>/native/` for every downloaded asset, the Apple static libraries for the `buildTransitive` targets, the generated gate table, the notices and the SBOM, and refuses an asset whose RID is unknown or whose symbol file is missing; symbol files (PDB, packed DWARF, dSYM) are published as release assets named with RID and build ID and never placed in the package; `eng/package-layouts.json` lists every RID the release builds, so the S02.06 verifier rejects a missing or unexpected asset.
- Tests: Unit tests in native/xtask/src/pack.rs with fixture artifact folders (complete, a missing RID, an unexpected file, a missing symbol file); the package of a dry-run release matches the expected layout (link recorded).

#### T26.16.05 — Signing native binaries

- Status: todo
- Estimate: S
- Depends on: T26.16.03
- Spec: FR-NAT-216, FR-PLT-073
- Files: .github/workflows/release.yml
- Done when: Windows DLLs are Authenticode-signed with an RFC 3161 timestamp and macOS dylibs are codesigned with the owner certificates (spec 26 open question 5, decision D-005) after the reproducibility check and before packing; static libraries and Linux and Android objects stay unsigned; `signtool verify /pa` and `codesign --verify --strict` run on the packed assets; without certificates nothing is signed and the release notes state that the native assets are unsigned.
- Tests: A dry run without secrets reports unsigned assets and passes; a run in a fork with test certificates passes both verifications (links recorded).

#### T26.16.06 — Binary size budget

- Status: review (first run of the size check of the other platforms)
- Estimate: S
- Depends on: T26.12.01
- Spec: FR-NAT-217, NFR-NAT-007
- Files: native/xtask/src/size.rs, native/xtask/src/build.rs, native/size-budget.json
- Done when: `cargo xtask build` records the stripped size of each asset in `size-report.json` and fails when a dynamic library exceeds 3 MB (3,145,728 bytes) or a static library 10 MB (10,485,760 bytes), both limits read from `native/size-budget.json`; the report is uploaded per RID and fed to the E35 size trend.
- Tests: Unit tests in native/xtask/src/size.rs (sizes at and one byte over each budget); the dispatched build matrix reports every RID within budget (link recorded).

### S26.17 — ABI conformance and smoke tests

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S26.04
- Spec: TR-NAT-001..003, TR-NAT-008..011, FR-NAT-022
- Story: As a release manager, I want the ABI, the fallback paths and real package installs tested on every platform, so that a release proves the core loads, renders and degrades gracefully wherever PowerSharp runs.
- Acceptance criteria:
  1. Every table function is called with valid, null and invalid arguments from Rust and from the C harness built with each platform's C compiler.
  2. Header, Rust and C# layouts agree with one committed baseline, and ABI changes follow the minor and major rule.
  3. A missing library, a wrong ABI, a context failure, an unsupported feature and a cancellation each produce their documented fallback.
  4. The package renders a slide with the core on Windows, Linux glibc and musl, macOS, an Android emulator, the iOS simulator and Mac Catalyst.
  5. Forced SIMD paths and 1, 2, 3 and 8 threads give byte-identical output through the binding.

#### T26.17.01 — Layout assertions and ABI evolution check

- Status: done
- Estimate: M
- Depends on: T26.01.05, T26.11.05
- Spec: TR-NAT-002, FR-NAT-022
- Files: native/crates/ps-abi-tests/build.rs, native/tests/c-harness/layout_asserts.c, native/crates/ps-abi-tests/baseline/layout-ptr64.txt, native/crates/ps-abi-tests/baseline/layout-ptr32.txt, native/crates/ps-abi-tests/baseline/released/layout-ptr64.txt, native/crates/ps-abi-tests/baseline/released/layout-ptr32.txt, native/crates/ps-abi-tests/tests/evolution.rs
- Done when: `build.rs` turns the baseline for the target's pointer width into `_Static_assert`s on `sizeof`, `_Alignof` and `offsetof` of every field, compiled into the C harness, so the header, the Rust definitions (T26.01.05) and the C# structs (T26.04.01) are all checked against one file; `baseline/released/` holds the layouts and table entries of the last released ABI (a copy of the current baseline until the first release freezes it), and `evolution.rs` requires a major bump for any changed or removed field or table entry, a minor bump for appended struct fields or table entries, and an unchanged version for identical layouts.
- Tests: native/crates/ps-abi-tests/tests/evolution.rs (fixture baselines: an appended field without a minor bump fails, a reordered field without a major bump fails, a compliant change passes); the C harness builds on linux-x64 (gcc), osx-arm64 (clang), win-x64 and win-x86 (MSVC) and linux-arm (gcc cross) in the `native` workflow.

#### T26.17.02 — Function-level conformance suite

- Status: done
- Estimate: M
- Depends on: T26.17.01, T26.10.01, T26.08.05
- Spec: TR-NAT-001, FR-NAT-023, FR-NAT-024
- Files: native/crates/ps-abi-tests/tests/conformance.rs, native/tests/c-harness/conformance.c, native/tests/c-harness/cases.h
- Done when: A case table shared by the Rust tests and the C harness calls every table function with valid, null and invalid arguments (null `out`, options or callbacks; zero and undersized `size` fields; oversized structs with non-zero trailing bytes; wrong-kind handles; zero-length and null data; strides below `width × 4`; an unknown filter; negative, NaN and infinite σ; `last_error` at capacities 0, 1 and exact) and asserts the status and, for every error, a non-empty `last_error`; version negotiation covers every (major, minor) pair from (0, 0) to (2, 2).
- Tests: native/crates/ps-abi-tests/tests/conformance.rs and the C harness on every RID that runs tests in the `native` workflow.

#### T26.17.03 — Decoder conformance through the ABI

- Status: done
- Estimate: S
- Depends on: T26.17.02, T26.02.06
- Spec: TR-NAT-003, SR-NAT-005
- Files: native/tests/c-harness/decode.c, native/crates/ps-abi-tests/tests/decode_files.rs
- Done when: The C harness and a Rust test load every golden `.psdl` file (expecting `PS_OK`) and every malformed fixture (expecting the status listed in `expected.txt`) through `display_list_load`, reading the files from paths passed by the test runner, on every platform that runs tests.
- Tests: Both suites in the `native` workflow on every RID that runs tests.

#### T26.17.04 — Fallback tests

- Status: done
- Estimate: M
- Depends on: T26.04.07, T26.09.06
- Spec: TR-NAT-009, FR-NAT-093, FR-NAT-094
- Files: tests/PowerSharp.Rendering.Native.Tests/Fallback/FallbackTests.cs, native/crates/powersharp-render/Cargo.toml
- Done when: Integration tests against real native builds show that a missing library (empty base directory and a nonexistent `LibraryPath`) gives PS2601 listing every probed path; a library built with the test-only `test-abi-major-2` feature gives PS2602 with both versions; options the core refuses (`max_threads` 65) give PS2603; a blurred page rendered by a library built with the test-only `test-disable-blur` feature of T26.09.06 gives PS2604 at info severity; a cancelled render throws `OperationCanceledException` within 10 ms of cancellation; and in every case that renders a page the output equals the managed backend's bytes.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Fallback/FallbackTests.cs on win-x64, linux-x64, linux-arm64 and osx-arm64.

#### T26.17.05 — Platform smoke tests

- Status: todo
- Estimate: M
- Depends on: T26.17.04, T02.04.03, T02.05.04, T02.05.05, T02.07.06, T26.12.02, T26.12.03, T26.12.04
- Spec: TR-NAT-008, FR-PLT-015, TR-PLT-006
- Files: tests/PowerSharp.Rendering.Native.Smoke/PowerSharp.Rendering.Native.Smoke.csproj, tests/PowerSharp.Rendering.Native.Smoke/Program.cs, .github/workflows/native.yml
- Done when: A smoke app restores `PowerSharp.Rendering.Native` from the locally packed package (S02.07 layout), calls `NativeRenderCore.Enable(new NativeBackendOptions(NativeMode.Prefer))`, renders a slide of the smoke deck, checks that the core rendered it (no PS2601–PS2605) and that the PNG matches the managed render within the 03 §7 tolerance, and prints `SMOKE native-render PASS <ms>` lines; it runs on win-x64, linux-x64 (glibc), linux-musl-x64 (Alpine), osx-arm64, the android-x64 emulator, the iOS simulator and Mac Catalyst, the mobile ones inside the platform hosts of the shared smoke scenario (FR-PLT-015).
- Tests: The smoke jobs in the `native` and `weekly` workflows (links recorded).

#### T26.17.06 — SIMD and thread-count equivalence through the binding

- Status: todo
- Estimate: S
- Depends on: T26.17.04, T26.11.05, T26.10.05
- Spec: TR-NAT-010, TR-NAT-011, RR-NAT-004
- Files: tests/PowerSharp.Rendering.Native.Tests/Equivalence/SimdEquivalenceTests.cs, tests/PowerSharp.Rendering.Native.Tests/Equivalence/ThreadEquivalenceTests.cs, .github/workflows/native.yml
- Done when: Through `NativeRasterBackend`, every S03.12 scene and 20 parity-corpus pages render byte-identically under each SIMD path the runner supports (forced with `AllowForcedSimd` and `PS_NATIVE_FORCE_SIMD`) and with `MaxThreads` 1, 2, 3 and 8; surface hashes are also compared across linux-x64, win-x64, osx-arm64 and linux-arm64 (RR-NAT-004); the jobs run on x64 runners with AVX2, on an AVX-512 runner where one is available, and on arm64 runners.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Equivalence/SimdEquivalenceTests.cs and ThreadEquivalenceTests.cs in the `native` workflow; the cross-RID hash comparison job (link recorded).

### S26.18 — Agent-facing behaviour and docs

- Status: todo
- Milestone: M7
- Priority: P2
- Depends on: T26.04.05
- Spec: FR-NAT-260..261, NFR-NAT-006
- Story: As an agent developer, I want tool results to state which backend rendered each image and why the core was not used, and users and contributors to have guides, so that slower renders are explainable and the core is easy to operate and extend.
- Acceptance criteria:
  1. Vision renders, `render_slide` and `export_presentation` produce results within the parity tolerance with and without the core and report the backend per page.
  2. PS2601–PS2605 appear in tool results' warnings.
  3. Pixel surfaces are shared without copies in either direction.
  4. A user guide with a sample and a contributor guide for the core are published.

#### T26.18.01 — Backend reporting in tool results

- Status: todo
- Estimate: S
- Depends on: S25.18, S39.01, T26.04.05
- Spec: FR-NAT-260
- Files: src/PowerSharp.Rendering.Native/NativeRasterBackend.cs, tests/PowerSharp.Rendering.Native.Tests/Agent/BackendReportingTests.cs
- Done when: Each page rendered through the selection point records the backend that produced it (`native`, or `managed` with the fallback code when the core declined or failed) in the render-result metadata that tool results report under FR-RAS-403; vision renders, `render_slide` and `export_presentation` with `NativeMode.Prefer` and with `NativeMode.Disabled` produce images within the 03 §7 tolerance of each other.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Agent/BackendReportingTests.cs (calls through the S39.01 tool functions report `native` for a supported page and `managed` with PS2604 for a forced fallback; the outputs of both modes are within tolerance).

#### T26.18.02 — Native diagnostics in tool warnings

- Status: todo
- Estimate: S
- Depends on: T26.18.01
- Spec: FR-NAT-261
- Files: src/PowerSharp.Rendering.Native/Diagnostics/NativeDiagnosticCodes.cs, src/PowerSharp.Rendering.Native/NativeRenderCore.cs, tests/PowerSharp.Rendering.Native.Tests/Agent/DiagnosticsSurfacingTests.cs
- Done when: PS2601–PS2605 raised during a tool call reach the tool result's warnings with code, severity and message, deduplicated per (code, RID) within the call, and the process's load-time PS2601 or PS2602 also appears in the first tool result after the load attempt.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Agent/DiagnosticsSurfacingTests.cs (a missing library, an ABI mismatch and a gate-disabled RID each surface exactly once per call).

#### T26.18.03 — Zero-copy verification

- Status: done
- Estimate: S
- Depends on: T26.04.04
- Spec: NFR-NAT-006
- Files: tests/PowerSharp.Rendering.Native.Tests/Rendering/ZeroCopyTests.cs, benchmarks/PowerSharp.Benchmarks/Native/NativeCopyBenchmarks.cs
- Done when: A test shows that `render_page` writes into the very pooled array the binding passed (bytes of that array change from a sentinel fill, and no other array of surface size is allocated during the call), that the `PsImageDesc.pixels` pointer returned by `get_image` is the address of the materializer's pinned buffer, and that managed allocations stay below 1 KB per page excluding pools; the benchmark reports allocated bytes per page.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Rendering/ZeroCopyTests.cs; benchmarks/PowerSharp.Benchmarks/Native/NativeCopyBenchmarks.cs in the nightly performance job.

#### T26.18.04 — Native core user guide and sample

- Status: todo
- Estimate: S
- Depends on: T26.15.06, T26.04.06
- Spec: FR-NAT-098, FR-NAT-099, FR-NAT-260
- Files: docs/guides/native-core.md, samples/NativeRendering/NativeRendering.csproj, samples/NativeRendering/Program.cs
- Done when: The guide explains when the core helps, installing `PowerSharp.Rendering.Native`, `NativeRenderCore.Enable`, `NativeMode` and its precedence with `RasterOptions.Backend`, `MaxThreads` and `MemoryBudgetBytes`, the RIDs and the gate table generated from `native/gate/*.json`, every diagnostic PS2601–PS2605 with its remedy, NativeAOT and mobile notes (static linking, `__Internal`), and how to compare backends; the sample renders a deck with both backends and prints `NativeRenderCore.Status`.
- Tests: The sample builds and runs in CI on linux-x64; the documentation link check passes; manual review recorded in the PR.

#### T26.18.05 — Native contributor guide

- Status: todo
- Estimate: S
- Depends on: T26.14.06, T26.17.01
- Spec: FR-NAT-004, FR-NAT-006, FR-NAT-022
- Files: docs/dev/native.md
- Done when: The guide documents the crate map and dependency rules, the lint and `SAFETY:` policy and `UNSAFE.md`, the deterministic-math and no-FMA rules, adding an ABI function or field (baseline update, minor or major bump, header, C# structs, C harness), kernel fixtures and `--bless`, every `cargo xtask` command, running fuzzers, sanitizers and Miri locally, the parity triage procedure, and gate runs.
- Tests: Manual review by a second maintainer recorded in the PR; the commands quoted in the guide run once on linux-x64 with the log attached to the PR.

### S26.19 — Sweep gradients and composite operators

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S26.07, S26.09, S25.21, T03.14.05, T03.14.06
- Spec: FR-DLS-038, FR-DLS-047, FR-DLS-048, FR-DLS-079, RR-DLS-003, TR-DLS-008, FR-NAT-064, FR-NAT-066, FR-NAT-074
- Story: As a user of `COLR` v1 colour fonts, I want the native core to render sweep gradients and Porter-Duff composite operators with the same semantics as the managed rasterizer, so that slides with colour glyphs render natively instead of falling back to the managed backend page by page.
- Acceptance criteria:
  1. Sweep-gradient pixels equal the managed sweep-gradient shader (S25.21) bit for bit and lie within one 8-bit step of the T03.14.01 reference evaluator, for every extend mode, full and partial angle ranges, equal angles and transformed paints, identically across thread counts, SIMD paths and RIDs.
  2. Every composite operator, alone and after each blend mode, equals the managed compositor bit for bit on premultiplied colour pairs, including the backdrop pixels inside the layer bounds that the layer does not cover.
  3. The T03.14.06 conformance scenes pass the parity check against the managed rasterizer and its S25.21 goldens without fallback.
  4. Pages with sweep gradients or non-default composite operators no longer report PS2604.

#### T26.19.01 — Sweep-gradient evaluation

- Status: done
- Estimate: M
- Depends on: T26.02.07, T26.07.02, T26.05.01
- Spec: FR-DLS-038, RR-DLS-003, FR-NAT-064
- Files: native/crates/ps-paint/src/sweep.rs, native/crates/ps-paint/src/extend.rs, native/crates/ps-paint/src/lib.rs, native/tests/fixtures/kernels/sweep.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs, native/crates/ps-paint/tests/sweep.rs
- Done when: `SweepGradientPaint` is evaluated as the managed sweep-gradient shader of S25.21 does it: each pixel centre is mapped into paint space (paint transform × current transform), its angle θ about the center comes from `ps-geom::math::atan2` (the port of the managed deterministic `Atan2`, T26.05.01) normalized to [0, 2π) and measured from the positive x axis toward the positive y axis, the centre pixel itself takes θ = 0, and t = (θ − start) ÷ (end − start) follows the wrap-around and equal-angle rules of `PaintSweepGradient` in OpenType 1.9.1 as FR-DLS-038 states, then goes through the shared pad, repeat and reflect mapping and indexes the 1,024-entry table of T26.07.01, without dithering; the paint uses the scalar path in every kernel table, so SIMD equivalence holds by construction; `sweep.txt` lists the managed shader's t values and pixels and the T03.14.01 reference values for every T03.14.06 sweep scene plus 10,000 random points per paint, including a start angle above the end angle.
- Tests: native/crates/ps-paint/tests/sweep.rs (every `sweep.txt` case bit-exact against the managed values and within one 8-bit step of the reference values: angles of 0, 90, 180 and 270 degrees, stop boundaries, each extend region, a 45–135 degree range, equal start and end angles, start above end, a non-uniform transform and the centre pixel; identical bytes with 1 and 4 threads).

#### T26.19.02 — Porter-Duff composite operators

- Status: done
- Estimate: M
- Depends on: T26.02.07, T26.09.02
- Spec: FR-DLS-047, FR-DLS-048, RR-DLS-003, FR-NAT-066
- Files: native/crates/ps-compose/src/operators.rs, native/crates/ps-compose/src/layer.rs, native/crates/ps-compose/src/layer_stack.rs, native/tests/fixtures/kernels/operators.txt, tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs, native/crates/ps-compose/tests/operators.rs
- Done when: `PopLayer` blends the layer result with its `Blend` mode and then composites it onto the parent with its `Composite` operator exactly as the managed compositor of S25.21 does: the W3C general formula c_o = c_s × F_a + c_b × F_b and α_o = α_s × F_a + α_b × F_b on premultiplied colours with the (F_a, F_b) pairs of `Clear`, `Copy`, `Destination`, `SourceOver`, `DestinationOver`, `SourceIn`, `DestinationIn`, `SourceOut`, `DestinationOut`, `SourceAtop`, `DestinationAtop`, `Xor` and `PlusLighter` (results clamped to 1), div255 for unblended integer operators and the float32 path rounded half up for blended layers, without fused multiply-add; operators that change the backdrop where the source is transparent (`Clear`, `Copy`, `SourceIn`, `DestinationIn`, `SourceOut`, `DestinationAtop`) apply over the whole layer bounds within the current clip, so inside the isolated group per colour glyph of FR-DLS-048 they act on the glyph group's own surface; `SourceOver` keeps the existing fast paths; `operators.txt` holds the managed compositor's results and the T03.14.02 reference values.
- Tests: native/crates/ps-compose/tests/operators.rs (every operator alone and after each of the 16 blend modes on 4,096 premultiplied pairs, fully transparent and fully opaque ones included, bit-exact against the managed values of `operators.txt` and within one 8-bit step of the reference values; an unbounded operator changes uncovered pixels inside the layer bounds and nothing outside them; `Multiply` followed by `SourceIn`; `PlusLighter` clamping).

#### T26.19.03 — Native support and capability wiring

- Status: done
- Estimate: S
- Depends on: T26.19.01, T26.19.02, T26.09.06
- Spec: FR-DLS-079, FR-NAT-073, FR-NAT-064, FR-NAT-066
- Files: native/crates/powersharp-render/src/support.rs, src/PowerSharp.Rendering.Native/NativeRasterBackend.cs, tests/PowerSharp.Rendering.Native.Tests/Rendering/UnsupportedFeatureTests.cs
- Done when: The support table of T26.09.06 lists the sweep-gradient paint and all 13 operators as implemented; `NativeRasterBackend` keeps declaring the `SweepGradients` and `CompositeOperators` capabilities (T26.04.05), so the fallback planner leaves those constructs vector for it, and pages using them now render natively without PS2604; a library built with the test-only `test-disable-sweep` or `test-disable-operators` feature still falls back per page with PS2604 at info severity and the managed bytes.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Rendering/UnsupportedFeatureTests.cs (a page with a sweep gradient and a page with a `Xor` layer render natively; each test feature restores the fallback with the managed output).

#### T26.19.04 — Parity on the sweep-gradient and composite-operator scenes

- Status: done
- Estimate: S
- Depends on: T26.19.03, T26.05.07, T03.14.06, S25.21
- Spec: RR-DLS-003, TR-DLS-008, RR-NAT-003
- Files: tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs, tests/PowerSharp.Rendering.Native.Tests/Parity/ReferenceEvaluatorChecks.cs
- Done when: The T03.14.06 scenes (`tests/scenes/paint/sweep-*.dl.txt` and `tests/scenes/composite/operator-*.dl.txt`) pass `SceneParityTests` at 72, 96 and 300 DPI on linux-x64 and win-x64 without fallback: within the 03 §7 tolerance of the managed rasterizer and of the S25.21 golden images, and byte-identical for scenes whose manifest class is integer-exact; `ReferenceEvaluatorChecks` samples each scene at 1,000 points and requires the native pixels to be within one 8-bit step of the T03.14.01 and T03.14.02 reference evaluators; the scenes then join the S26.13 parity suite on every native RID.
- Tests: tests/PowerSharp.Rendering.Native.Tests/Parity/SceneParityTests.cs with the T03.14.06 scenes enabled; tests/PowerSharp.Rendering.Native.Tests/Parity/ReferenceEvaluatorChecks.cs.
