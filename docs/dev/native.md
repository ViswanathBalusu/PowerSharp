# Working on the native core

The optional Rust rendering core is in [`native/`](../../native/README.md). The managed rasterizer is the reference and the fallback ([ADR-0003](../spec/adr/0003-managed-first-rendering.md)), so a change here never changes what a page looks like. The requirements are in [spec 26](../spec/26-native-core.md).

## Setting up

Install Rust with rustup. `native/rust-toolchain.toml` pins one exact stable version and lists the targets of every system, and rustup installs all of them on the first `cargo` command, several GB. To have your own system only, install the version yourself and select it:

```bash
rustup toolchain install 1.100.1 --profile minimal -c rustfmt -c clippy
export RUSTUP_TOOLCHAIN=1.100.1
```

```bash
cd native
cargo build --release --locked
cargo test --workspace --locked
cargo clippy --workspace --all-targets --locked -- -D warnings
cargo fmt --all --check
```

The tests of the .NET binding use `native/target/release`, so build the release library first; without it they are inconclusive.

```bash
dotnet test --project tests/PowerSharp.Rendering.Native.Tests -c Release
```

## The crates

| Crate | What | Depends on |
|---|---|---|
| `ps-geom` | Points, matrices, curves, strokes, deterministic math, the memory budget | nothing |
| `ps-simd` | Pixel kernels: the scalar reference and the NEON, SSE4.1 and AVX2 paths | nothing |
| `ps-dl` | The decoder of display lists | `ps-geom` |
| `ps-raster` | Coverage, clips, surfaces, bands of rows for the threads | `ps-geom`, `ps-simd` |
| `ps-image` | Sampling, resampling and blur of images | `ps-geom`, `ps-raster`, `ps-simd` |
| `ps-paint` | Paints | `ps-geom`, `ps-image`, `ps-raster` |
| `ps-compose` | Layers, blend modes, effects, the threads of a context | all of the above |
| `powersharp-render` | The C ABI; the only library that ships | all but `ps-simd`, which it reaches through `ps-raster` |
| `ps-abi-tests` | Tests of the ABI from Rust and from C | `powersharp-render` |
| `xtask` | The build tool | nothing |
| `fuzz` | The fuzz targets, a workspace of its own | the crates |

Rules, which tests in `tests/PowerSharp.Eng.Tests/Native` and `cargo xtask test` check:

- The graph has no cycle, and a crate depends only on those below it.
- What ships has no crate of others (FR-NAT-212). One needs an approved ADR and an entry in the register, [`native/DEPENDENCIES.md`](../../native/DEPENDENCIES.md). Crates that read files, open connections or link system libraries are banned in `native/deny.toml` for good.
- The core does not use files, the network, processes, the environment or the clock (FR-NAT-005). `native/clippy.toml` has the list.

## Lints and unsafe code

- All warnings are errors. `unwrap`, `expect`, `panic!`, `unreachable!` and indexing are denied outside of tests: the release library aborts on a panic, which would end the process of the caller (FR-NAT-032). Return an `Error` instead.
- Every `unsafe` block has a `// SAFETY:` comment that says why the block is sound, and every `unsafe fn` a `# Safety` section that says what its caller has to guarantee. Do not write what the code does; write why it cannot go wrong.
- `cargo xtask test` writes [`native/UNSAFE.md`](../../native/UNSAFE.md), the list of all of them. It fails when the file changed, so commit the new one. A reviewer reads its new lines as closely as the code.
- Unsafe code belongs into `powersharp-render` (pointers of the caller) and `ps-simd` (instruction sets). A crate that gets its first `unsafe` has to be added to the list of `native/xtask/src/miri.rs`.

## The same pixels everywhere

A page has the same bytes on every system, processor and number of threads (RR-NAT-004). For that:

- Take `exp`, `ln`, `pow`, `sin`, `cos`, `tan` and `atan2` from `ps_geom`, never from `f32` or `f64`: those call the library of the system, whose last digits differ. Addition, multiplication, division and `sqrt` are exact by IEEE 754 and allowed.
- No fused multiply-add, and no approximate reciprocals: `mul_add`, `vfmaq_f32`, `_mm_rcp_ps` and their relatives round differently. `native/xtask/src/simd_scan.rs` refuses them in `ps-simd`.
- Compute in the order of the scalar kernel. `(a + b) + c` is not `a + (b + c)`.
- A kernel for an instruction set comes with a test that compares it with the scalar one on rows of every length.
- A step that is cut into bands gives the same bytes for one thread and for many.

## Changing the ABI

`native/include/powersharp_render.h` is the contract, and each change needs all of these in one commit:

1. **The version.** A function at the end of `PsApi`, or a field at the end of a struct that begins with `size`, raises `ABI_MINOR`. Everything else raises `ABI_MAJOR`: another order, type or meaning, or something removed (FR-NAT-022). The constants are in `crates/powersharp-render/src/version.rs` and in the header. Between two releases one step is enough.
2. **Rust.** `abi_types.rs` has the struct, `api.rs` the function and its entry in `API_TABLE`. The body of a function runs in `ffi::entry`, which makes a status of an error and keeps its message.
3. **The header**, with a comment that says what each argument may be.
4. **The baselines.** Add the field to the list in `crates/ps-abi-tests/tests/layout.rs` and to `baseline/layout-ptr64.txt` and `layout-ptr32.txt`. `baseline/released/` stays as it is: it has the layouts of the last release, and `tests/evolution.rs` compares the version step with them.
5. **C.** The harness in `native/tests/c-harness` calls the function. Its assertions come from the baselines.
6. **C#.** The struct and the function pointer are in `src/PowerSharp.Rendering.Native/Interop`. `StructLayoutTests` compares them with the same baselines.
7. **The fuzz target** `abi_sequence` (`native/fuzz/src/sequence.rs`) calls it too.

```bash
cd native
cargo test --locked -p ps-abi-tests
```

## Fixtures

- The kernels are pinned to the managed ones by the files of [`native/tests/fixtures/kernels`](../../native/tests/fixtures/kernels/README.md). Their only generator is the managed code, in `tests/PowerSharp.Rendering.Tests/NativeFixtures`. When one of these tests fails after a change in Rust, the change is wrong and not the file.
- Snapshots of the Rust tests are written anew by `cargo xtask test --bless`: the descriptions of the golden display lists, the malformed lists and the SBOM of the fixture graph. Look at the difference before you commit it.

## `cargo xtask`

Run it anywhere in `native/`. It downloads and installs nothing; when something is missing it says what.

| Command | What |
|---|---|
| `cargo xtask test` | The policy checks, all tests and the exported symbols of the release library. Run it before each commit |
| `cargo xtask test --rid <rid>` | The same for another system. linux-arm needs `qemu-arm` and the cross compiler, Android an emulator that `adb` sees (with the repository below `/data/local/tmp`), and a simulator of iOS or tvOS has to be booted |
| `cargo xtask test --bless` | Writes the snapshots anew |
| `cargo xtask test --sanitize address` | The tests under AddressSanitizer and LeakSanitizer, on linux-x64 |
| `cargo xtask test --miri` | The crates with unsafe code under Miri |
| `cargo xtask fuzz --target <name> --seconds <n>` | A fuzz target for n seconds of the processor |
| `cargo xtask build --rid <rid>` | The library that ships, its symbol file and its size in `target/dist/<rid>`. It checks the exports, what the library needs from the system and the size budget of `size-budget.json` |
| `cargo xtask pack --artifacts <dir> --out <dir>` | The files of the package: the libraries, the notices and the SBOM. `dotnet pack -p:PowerSharpNativeAssets=<dir>` takes them |
| `cargo xtask gate --rid <rid>` | Not implemented yet (S26.15) |
| `cargo xtask repro-check --rid <rid>` | Not implemented yet. `powersharp-eng native-double-build --rid <rid>` compares two builds |

What `build` needs:

| System | Needs |
|---|---|
| Windows | The C++ build tools of Visual Studio |
| Linux, with glibc 2.17 or musl | `cargo-zigbuild` and Zig, in the versions of `.github/workflows/native.yml` |
| Android | The NDK of `native/xtask/src/android.rs`, found with `ANDROID_NDK_HOME` or in `ANDROID_HOME` |
| macOS, Mac Catalyst | The command line tools of Xcode |
| iOS, tvOS | The same. Xcode with the SDK is needed for the test that links a program |

## Fuzzers, sanitizers and Miri

- **Fuzzing.** The targets are `decode`, `render_commands`, `resample`, `blur` and `abi_sequence` ([what each checks](../../native/fuzz/seeds/README.md)). A minute after a change of the decoder or of the ABI finds most mistakes:

  ```bash
  cd native
  cargo xtask fuzz --target decode --seconds 60
  ```

  A finding is in `target/fuzz/findings/native-<target>/<signature>`: the input, the smaller input, and the output. Fix the cause, add a test to the crate that has it and the smaller input to `fuzz/seeds/<target>`. A finding that an attacker could use is reported as [SECURITY.md](../../SECURITY.md) says, and its input is not pushed before the fix. The workflow runs each target for an hour every night.
- **Sanitizers and Miri.** [`native/docs/sanitizers.md`](../../native/docs/sanitizers.md) has the commands, the nightly toolchain they need, and what each of them does not see.

## Parity and the gate

- `NativeParitySuite` draws the conformance scenes and the pages of the corpus with both rasterizers. When a page differs, follow [the triage](../native/parity-triage.md).
- The mode `Auto` uses the core only on systems where a gate run measured that it is at least 1.5 times faster and has parity (FR-NAT-190 to FR-NAT-194). The command for it is not there yet (S26.15), so `Auto` draws with the managed rasterizer everywhere and reports PS2605. Set `NativeMode.Prefer` to try the core.
- A release needs the jobs that `.github/workflows/_native-gate.yml` lists, among them the fuzz targets, to have passed for the same content of `native/`.
