# Supported platforms

PowerSharp's managed code runs on every runtime identifier (RID) that .NET 10 supports. The table lists each RID with its support tier. The tiers say how much CI checks each RID. The source is [spec 02 section 3](spec/02-platform-build-packaging.md#3-platform-matrix).

**Native core status:** the optional Rust rendering core (`native/`) does not exist yet. The "Native core" column gives the planned priority and milestone. Until a native build exists for a RID, PowerSharp uses the managed backend there.

| RID | Tier | Managed | Native core (planned) | CI coverage | Known limitations |
|---|---|---|---|---|---|
| `win-x64` | 1 | Yes | P0 (M7) | Every PR: build, unit, integration, AOT smoke | None listed in the spec |
| `linux-x64` (glibc 2.17 or later) | 1 | Yes | P0 | Every PR, plus visual regression nightly | glibc 2.17 or later |
| `linux-arm64` | 1 | Yes | P0 | Every PR | None listed in the spec |
| `osx-arm64` | 1 | Yes | P0 | Every PR | None listed in the spec |
| `win-x86` | 2 | Yes | P1 | Nightly | None listed in the spec |
| `win-arm64` | 2 | Yes | P1 | Nightly | None listed in the spec |
| `linux-musl-x64` | 2 | Yes | P1 | Nightly, in an Alpine container | Native build is statically linked |
| `linux-musl-arm64` | 2 | Yes | P1 | Nightly | Native build is statically linked |
| `linux-arm` | 2 | Yes | P1 | Nightly, emulated | Tested under emulation |
| `osx-x64` | 2 | Yes | P1 | Nightly | None listed in the spec |
| `android-arm64`, `android-x64`, `android-arm`, `android-x86` | 3 | Yes | P2 (static `.so` per ABI) | Weekly build and emulator smoke | Native core ships as a static `.so` per ABI |
| `ios-arm64`, `iossimulator-arm64`, `iossimulator-x64`, `tvos-*`, `maccatalyst-*` | 3 | Yes | P2 (static library, `DllImport("__Internal")`) | Weekly build and simulator smoke | Native core is linked as a static library |
| `browser-wasm` | 3 | Yes | P3 (Emscripten static library) | Weekly build and headless browser smoke | Threads are not assumed; library code runs sequentially where threads are missing |
| `wasi-wasm` | 3 | Best effort | No | Weekly build | No native core |
| `linux-riscv64`, `linux-loongarch64` | 3 | Best effort | P3 | Weekly build, emulated | Tested under emulation |

## Managed fallback

Every RID runs the managed backend. The managed backend is the reference implementation and the default everywhere ([ADR-0003](spec/adr/0003-managed-first-rendering.md)). A RID without a native asset uses the managed backend (FR-PLT-047).

## Platform rules that apply to every RID

- Library code does not branch on the OS, except for font discovery defaults and temporary-directory defaults. Both can be overridden.
- Library code does not assume threads. Parallel APIs fall back to sequential code where threads are missing (`browser-wasm`).
- In a browser a program has no fonts of the system, so it has to bring them. `samples/PowerSharp.Samples.BrowserWasm` opens a deck, draws its slides and saves a PDF in a page, without a server.
- File paths use `Path` APIs only. Nothing assumes `\` or a drive letter.
