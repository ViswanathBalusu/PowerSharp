# 26. Rust native rendering core

Status: Draft 0.1 · Area code: NAT · Epic: [E26](../backlog/E26-native-core.md) · Depends on: [01](01-architecture.md), [02](02-platform-build-packaging.md), [03](03-display-list.md), [05](05-diagnostics-limits-resources.md), [25](25-raster-backend.md), [35](35-nfr-performance.md), [36](36-testing-conformance.md)

## 1. Scope

The optional Rust core accelerates rasterization behind the same contract as the managed backend (ADR-0003). It is reached through `PowerSharp.Rendering.Native` and never changes what PowerSharp renders beyond the parity tolerance of [03](03-display-list.md) §7.

In scope:

- The Cargo workspace under `/native`, crate layout, toolchain (Rust edition 2024 on the latest stable toolchain, ADR-0008) and build profiles.
- The C ABI: a versioned function table, status codes, opaque handles, buffer ownership, callbacks for image pixels and glyph outlines, cancellation, panic policy and thread safety.
- What the core implements: the display-list binary decoder (03 §8), the rasterizer with the semantics of [25](25-raster-backend.md) §6–7, raster islands, image resampling and blur, internal tile parallelism; image decoding as P2.
- The .NET binding: `LibraryImport` for one entry point, unmanaged function pointers for the table, `DllImportResolver` probing with `NativeLibrary.TryLoad`, `__Internal` static linking on iOS, tvOS and Mac Catalyst, fallback to the managed backend with diagnostics.
- Builds for every RID marked for native support in 02 §3: Windows, Linux glibc and musl, macOS, Android ABIs, iOS/tvOS/Mac Catalyst static libraries, WebAssembly (P3), RISC-V and LoongArch (P3).
- SIMD with runtime CPU detection and bit-identical results.
- Verification: ABI conformance, parity tests, fuzzing, AddressSanitizer, Miri, reproducibility checks.
- The ≥ 1.5× enablement gate of ADR-0003, crate license policy (PowerSharp is MIT-licensed, ADR-0009), reproducible builds, packaging and signing.

Out of scope: text shaping, layout and font parsing (managed only, ADR-0003); scene construction; the managed display-list encoder (S03.10); raster file encoding and post-processing (managed, [25](25-raster-backend.md) FR-RAS-305), so encoded outputs are byte-identical with or without the core.

## 2. Normative references

| Reference | Clauses used |
|---|---|
| [03](03-display-list.md) §6, §7, §8 | raster semantics, parity tolerance, binary encoding |
| [25](25-raster-backend.md) §6, §7 | algorithms and numeric conventions the core reproduces |
| ADR-0003, ADR-0008, ADR-0009 | managed-first rendering and the gate; latest standards; MIT license |
| 02 §2.3, §3, §6, §7 | Rust dependency rules, platform matrix, native build, packaging |
| The Rust Reference; Rust Edition Guide (2024 edition) | `extern "C"`, `#[repr(C)]`, `#[unsafe(no_mangle)]`, `unsafe extern` blocks, `unsafe_op_in_unsafe_fn` |
| The Cargo Book | workspaces, profiles, `--locked`, `rust-toolchain.toml` |
| Platform C ABIs | System V AMD64, AAPCS64, Microsoft x64 and x86, AAPCS32 (armv7), WebAssembly C ABI (Emscripten) |
| .NET interop documentation | `LibraryImportAttribute` source generation, `NativeLibrary`, `DllImportResolver`, function pointers (`delegate* unmanaged`) |
| Android NDK ABIs | arm64-v8a, armeabi-v7a, x86_64, x86; 16 KB page alignment |
| SemVer 2.0.0; SPDX License List | ABI versioning; license identifiers |
| Reproducible Builds `SOURCE_DATE_EPOCH` specification | deterministic timestamps |
| RustSec advisory database; cargo-deny; cargo-about; AddressSanitizer; Miri | supply-chain and verification tooling |

## 3. Concepts and model

### 3.1 Crate layout

| Crate | Kind | Responsibility |
|---|---|---|
| `powersharp-render` | `cdylib` + `staticlib` | C ABI facade: function table, handles, status mapping, panic boundary |
| `ps-dl` | lib | Display-list binary decoder and validator (03 §8) |
| `ps-geom` | lib | Transforms, flattening, stroker, dasher with the semantics of `PathGeometry` (03 §4.2); the memory account of a context and its growing buffers, which the stroker shares with `ps-raster` |
| `ps-raster` | lib | Coverage accumulation, fill rules, clip masks, span compositing |
| `ps-paint` | lib | Solid, gradient, pattern and image paints |
| `ps-image` | lib | Sampling, mip maps, resampling, Gaussian blur, distance transforms; image decoders (P2) |
| `ps-compose` | lib | Command executor, layers, blend modes, soft masks, effects, raster islands; the worker pool of a context |
| `ps-simd` | lib | Runtime CPU feature detection and kernel dispatch |
| `ps-abi-tests` | test | C ABI conformance (Rust tests plus a C harness) |
| `ps-fuzz` | fuzz | Fuzz targets with a driver of their own, without a third-party crate (D-168) |
| `xtask` | bin | Cross builds, packaging, gate evaluation, reproducibility checks |

### 3.2 C ABI sketch (`native/include/powersharp_render.h`, hand-maintained, checked by tests)

```c
#define PS_ABI_MAJOR 1
#define PS_ABI_MINOR 0

typedef int32_t PsStatus;            /* PS_OK = 0; errors are negative (section 6.2) */
typedef struct PsContext PsContext;  /* opaque, single-threaded */
typedef struct PsDisplayList PsDisplayList; /* opaque, immutable, shareable */

typedef struct PsSurfaceDesc {       /* caller-owned pixels, premultiplied RGBA8 */
    uint8_t* pixels; uint32_t width; uint32_t height; size_t stride; uint32_t format;
} PsSurfaceDesc;

typedef struct PsImageDesc {         /* borrowed pixels returned by get_image */
    const uint8_t* pixels; uint32_t width; uint32_t height; size_t stride; uint32_t format;
} PsImageDesc;

typedef struct PsPathSink PsPathSink; /* native-owned; filled through the sink functions */

typedef struct PsCallbacks {
    uint32_t size;                   /* sizeof(PsCallbacks) as compiled by the caller */
    void* user;
    PsStatus (*get_image)(void* user, uint32_t image_id, uint32_t target_w, uint32_t target_h, PsImageDesc* out);
    void     (*release_image)(void* user, uint32_t image_id, const PsImageDesc* image);
    PsStatus (*get_glyph_outline)(void* user, uint32_t outline_id, PsPathSink* sink);
    const volatile int32_t* cancel_flag; /* non-zero requests cancellation; the only pointer that may be null besides user */
} PsCallbacks;

typedef struct PsContextOptions {
    uint32_t size; uint32_t max_threads; uint64_t max_pixels; uint32_t max_layer_depth;
    uint64_t max_layer_pixels; uint64_t max_island_pixels; uint64_t memory_budget_bytes;
    float max_effect_radius_px;      /* MaxEffectRadiusPoints converted by the binding */
    uint32_t simd_override;          /* 0 auto, 1 scalar, 2 sse41, 3 avx2, 4 avx512, 5 neon (tests only, FR-NAT-152) */
    uint32_t max_display_list_commands; uint32_t max_display_list_path_points;  /* limits of display_list_load */
    uint32_t max_display_list_resources_per_kind; uint32_t max_sub_list_depth;
} PsContextOptions;                  /* a limit of 0 selects the default */

typedef struct PsRenderParams {      /* one page; background, sizing and post-processing stay managed */
    uint32_t size;
    uint32_t flags;                  /* PS_RENDER_ANTIALIAS, PS_RENDER_TRANSPARENT_BACKGROUND */
    float device_transform[6];       /* page points → device pixels, row-vector Matrix3x2 order */
    uint32_t interpolation_override; /* 0 = none, else 1 + ImageInterpolation */
} PsRenderParams;

typedef struct PsIslandParams {
    uint32_t size;
    uint32_t flags;                  /* PS_ISLAND_INCLUDE_BACKDROP */
    int32_t layer_command_index;     /* -1 = whole page (FR-RAS-265) */
    float device_transform[6];       /* island grid: page points → island pixels */
} PsIslandParams;

typedef struct PsRenderResult {      /* written by render_page and render_island when non-null (trailing argument, ABI 1.0) */
    uint32_t size; uint32_t degraded_flags; /* PS_DEGRADED_LAYER_DEPTH, _LAYER_PIXELS, _EFFECT_RADIUS: reported as PS2502 */
} PsRenderResult;

/* cpu_features() bits */
#define PS_CPU_SSE2    (1u << 0)
#define PS_CPU_SSE41   (1u << 1)
#define PS_CPU_AVX2    (1u << 2)
#define PS_CPU_AVX512  (1u << 3)     /* AVX-512 F and BW */
#define PS_CPU_NEON    (1u << 16)
#define PS_CPU_SIMD128 (1u << 24)    /* WebAssembly */

typedef struct PsApi {
    uint32_t size; uint16_t abi_major; uint16_t abi_minor;
    uint16_t display_list_major; uint16_t display_list_max_minor;   /* highest 03 §8 minor fully supported */
    const char* (*version)(void);                       /* static UTF-8 string */
    uint64_t (*cpu_features)(void);
    PsStatus (*context_create)(const PsContextOptions* options, PsContext** out);
    void     (*context_destroy)(PsContext* ctx);
    PsStatus (*display_list_load)(PsContext* ctx, const uint8_t* data, size_t length, PsDisplayList** out);
    void     (*display_list_release)(PsDisplayList* list);
    PsStatus (*render_page)(PsContext* ctx, const PsDisplayList* list, const PsRenderParams* params, const PsCallbacks* callbacks, PsSurfaceDesc* target, PsRenderResult* result);
    PsStatus (*render_island)(PsContext* ctx, const PsDisplayList* list, const PsIslandParams* params, const PsCallbacks* callbacks, PsSurfaceDesc* target, PsRenderResult* result);
    PsStatus (*resample)(PsContext* ctx, const PsImageDesc* source, PsSurfaceDesc* target, uint32_t filter);
    PsStatus (*blur)(PsContext* ctx, PsSurfaceDesc* image, float sigma_x, float sigma_y);
    size_t   (*last_error)(const PsContext* ctx, char* buffer, size_t capacity);
    void     (*path_sink_move_to)(PsPathSink* sink, float x, float y);   /* used by get_glyph_outline */
    void     (*path_sink_line_to)(PsPathSink* sink, float x, float y);
    void     (*path_sink_quad_to)(PsPathSink* sink, float x1, float y1, float x, float y);
    void     (*path_sink_cubic_to)(PsPathSink* sink, float x1, float y1, float x2, float y2, float x, float y);
    void     (*path_sink_close)(PsPathSink* sink);
} PsApi;

PS_EXPORT PsStatus ps_get_api(uint16_t major, uint16_t min_minor, const PsApi** out);
```

### 3.3 .NET binding (`PowerSharp.Rendering.Native`)

```csharp
namespace PowerSharp.Rendering.Native;

public static class NativeRenderCore
{
    public static IRasterBackendFactory CreateFactory(NativeBackendOptions? options = null);   // pass in RasterOptions.BackendOptions (chapter 25)
    public static NativeCoreStatus Status { get; }                 // loaded, version, CPU features, gate decision, diagnostics
    public static bool IsAvailable { get; }
}

public sealed record NativeBackendOptions(
    NativeMode Mode = NativeMode.Auto,                            // Auto (gate decides), Prefer (ignore gate), Disabled
    string? LibraryPath = null,                                   // explicit file to load first
    int? MaxThreads = null,                                       // internal tile parallelism; null = 1 on WASM, else min(4, cores)
    long? MemoryBudgetBytes = null);

public sealed record NativeCoreStatus(bool Loaded, string? Version, int AbiMajor, int AbiMinor,
    ulong CpuFeatures, bool EnabledByGate, IReadOnlyList<Diagnostic> Diagnostics);

internal sealed class NativeRasterBackend : IRasterEngine { /* uses the table; IRasterEngine is the hook of spec 25 (S25.12) and includes IRasterIslandRenderer */ }
```

## 4. Functional requirements

### 4.1 Workspace and toolchain

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NAT-001 | `/native` MUST be a Cargo workspace with the crates of section 3.1, Rust edition 2024, and `rust-toolchain.toml` pinning the latest stable toolchain at each release (updated at least once per PowerSharp minor release). | P1 | M3 | C |
| FR-NAT-002 | The release profile MUST set `panic = "abort"`, `lto = "fat"`, `codegen-units = 1`, `opt-level = 3` and `strip = "symbols"`, with debug information split into separate symbol files (02 §6). | P1 | M3 | C |
| FR-NAT-003 | `powersharp-render` MUST build as both `cdylib` and `staticlib` and export only `ps_get_api`. | P1 | M3 | U |
| FR-NAT-004 | Core crates MUST deny `clippy::unwrap_used`, `clippy::expect_used`, `clippy::panic`, `clippy::indexing_slicing` and `clippy::undocumented_unsafe_blocks`, and forbid `unsafe_op_in_unsafe_fn`; every `unsafe` block MUST carry a `SAFETY:` comment stating its bounds argument. | P1 | M3 | C |
| FR-NAT-005 | Core crates MUST use `std` only for allocation, slices and threads, with `std::fs`, `std::net`, `std::process` and `std::env` banned through `clippy::disallowed_methods` and `disallowed_types`. | P1 | M3 | C |
| FR-NAT-006 | `cargo xtask` MUST provide `build --rid <rid>`, `test`, `pack`, `gate` and `repro-check` commands used by the `native` CI workflow (02 §8). | P1 | M3 | C |

### 4.2 C ABI

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NAT-020 | `ps_get_api(major, min_minor, out)` MUST return the function table when `major` equals the library's ABI major and `min_minor` is at most its minor, and `PS_ERR_ABI_MISMATCH` otherwise without touching `out`. | P1 | M3 | U |
| FR-NAT-021 | The table and every input struct MUST begin with a `size` field; the library MUST accept structs at least as large as the version it was built with requires and read only the fields that version defines. `render_page` and `render_island` MUST refuse null `params`, null `callbacks` and a null callback function with `PS_ERR_INVALID_ARGUMENT`; only `cancel_flag`, `user` and `result` MAY be null. | P1 | M3 | U |
| FR-NAT-022 | Additive changes (new functions at the end of the table, new trailing struct fields) MUST increment the minor version; any other change MUST increment the major version. | P1 | M3 | A |
| FR-NAT-023 | Every function MUST return a `PsStatus` from section 6.2 (or nothing for release functions); functions taking a context MUST store a UTF-8 message for every error, retrievable with `last_error(ctx, …)`, while `ps_get_api` and `context_create` report through their status only (`last_error` with a null context reports the fixed message "no context", so a caller always gets text; T26.01.03 settled this, the earlier text said it returns 0). | P1 | M3 | U |
| FR-NAT-024 | Contexts and display lists MUST be opaque handles created and destroyed only by the library; destroy and release functions MUST accept null. Contexts, display lists and path sinks MUST start with a type tag of their own, and every function MUST check it before it writes: a handle of another kind is refused, or ignored by a function without a status. | P1 | M3 | U |
| FR-NAT-025 | All buffers passed in (display-list bytes, target surfaces, callback images) MUST be borrowed for the duration of the call only; the library MUST NOT retain pointers to them after returning. | P1 | M3 | U, A |
| FR-NAT-026 | Target surfaces MUST be caller-allocated premultiplied RGBA8 with the stride given; the library MUST write only inside the described rows and columns. | P1 | M3 | U |
| FR-NAT-027 | `get_image` MUST be called at most once per (image ID, size) per render call and paired with `release_image`; pixels it returns MUST stay valid until `release_image`. | P1 | M3 | U |
| FR-NAT-028 | Glyph outlines MUST be taken from the display list's path section when the encoder embedded them (03 §8), and otherwise requested by outline ID through `get_glyph_outline`, which delivers them (in the units the display list records) through the path-sink functions; requested outlines MUST be cached per context by outline ID. | P1 | M3 | U |
| FR-NAT-029 | Callbacks MUST be invoked only on the thread that called `render_page` or `render_island`, during a prefetch phase before any worker thread gets work of the call; workers that an earlier call of the context started wait during it (FR-NAT-069). | P1 | M3 | U |
| FR-NAT-030 | A non-zero `cancel_flag` MUST stop rendering within 10 ms and return `PS_ERR_CANCELLED`. | P1 | M3 | U |
| FR-NAT-031 | A `PsContext` MUST NOT be used by two threads at once (the binding serializes per context); a `PsDisplayList` MUST be immutable and usable from several contexts concurrently. | P1 | M3 | U |
| FR-NAT-032 | No panic MUST be reachable from an ABI function for any input; allocation of large buffers MUST be fallible (`try_reserve`) and map to `PS_ERR_OUT_OF_MEMORY`. Because release builds abort on panic, fuzzing (TR-NAT-005) MUST show no panics before a release ships. | P1 | M3 | F |
| FR-NAT-033 | The library MUST hold no global mutable state other than the lazily initialized, immutable function table and CPU feature set. | P1 | M3 | A |

### 4.3 Rendering functions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NAT-060 | `display_list_load` MUST decode the 03 §8 binary format with the rules of section 5, validating every offset, length, count and resource reference before rendering. | P1 | M3 | U, F |
| FR-NAT-061 | `render_page` MUST execute every display-list command with the semantics of chapter 25 sections 6–7 and the numeric conventions of chapter 25 §6.4. | P1 | M4 | U, V |
| FR-NAT-062 | The core MUST implement coverage accumulation, fill rules, clip masks and glyph clips exactly as chapter 25 §6.3 and FR-RAS-070..073 specify. | P1 | M4 | U |
| FR-NAT-063 | The core MUST implement hairlines, thin strokes, dashes, joins and caps as FR-RAS-110..114, with a stroker matching `PathGeometry` semantics. The dashes of a subpath of more than 1,024 dashes that cannot reach the drawn pixels are left out before they are outlined, as in the managed backend, which MUST NOT change a pixel. | P1 | M4 | U, V |
| FR-NAT-064 | The core MUST implement all paints of 03 §4.3 as FR-RAS-130..139 specify, including rectangle and shape gradients. | P1 | M4 | U, V |
| FR-NAT-065 | The core MUST implement image sampling as FR-RAS-170..176 specify, receiving pixels through `get_image` at the requested size. | P1 | M5 | U |
| FR-NAT-066 | The core MUST implement layers, the 16 blend modes, isolation, soft masks and all effects as FR-RAS-200..240 specify. | P1 | M5 | U, V |
| FR-NAT-067 | `render_island` MUST implement FR-RAS-260..264. | P1 | M6 | U |
| FR-NAT-068 | With `max_threads` above 1, the core MUST render in parallel by horizontal bands of 64 rows (section 6.3), producing output identical to single-threaded rendering. | P1 | M6 | U, B |
| FR-NAT-069 | Worker threads MUST belong to a pool owned by the context, created lazily, never more than `max_threads − 1`, and joined in `context_destroy`. A `max_threads` of 0 is taken as 1. | P1 | M6 | U |
| FR-NAT-070 | `resample` and `blur` MUST implement the chapter 14 resampling filters and the chapter 25 blur bit-identically to the managed kernels. Both MUST return `PS_ERR_INVALID_ARGUMENT` before the first pixel is written for a null handle or description, `resample` also for an image without pixels, a filter above 5 and a target whose memory overlaps the source, and `blur` for a standard deviation that is negative or not finite; images above `max_pixels` and buffers above the memory budget are `PS_ERR_LIMIT`. ABI 1.0 has no cancel flag for these calls, so each runs to its end; the time of `blur` grows with the number of lines times the standard deviation, whatever the size of the picture, so the caller bounds the deviation, as renders do with the largest effect radius. | P2 | M6 | U |
| FR-NAT-071 | Image decoding (PNG, JPEG) in the core MAY be added behind a minor ABI version; decoded pixels MUST match the managed decoders exactly. | P3 | M7 | U |
| FR-NAT-072 | Pixel and memory limits in `PsContextOptions` MUST be enforced with `PS_ERR_LIMIT` before allocation; the effect-radius limit MUST be clamped inside the core exactly as the managed backend does (FR-RAS-239) and set `PS_DEGRADED_EFFECT_RADIUS` in `PsRenderResult.degraded_flags`; a page whose layers exceed `max_layer_depth` or `max_layer_pixels` MUST be refused by the prefetch pre-scan with `PS_ERR_UNSUPPORTED` before any write, so it renders with the managed backend, which degrades it with PS2502 (FR-RAS-023); the core never sets the layer degradation flags. (Exception recorded by T26.03.05: degrading layers inside the core would duplicate the managed layer policy.) The pre-scan MUST also refuse with `PS_ERR_UNSUPPORTED` a pattern tile of more than `max_layer_pixels`, which the managed backend skips with a diagnostic, and a page that executes more than 4,194,304 commands, where the commands of a sub-list count each time it is drawn and eight points of a clip path count as one command: sub-lists that draw each other twice would otherwise double the work with each level. `DrawList` commands nested deeper than `max_layer_depth` MUST be refused in the same way, because the managed backend skips them with PS2502; the sub-lists of vector images and pattern tiles count as levels too. The pre-scan MUST refuse a pattern tile and the pixels of a shape gradient that are larger than the core draws, because the managed backend draws them reduced or in parts. The core draws images, patterns and shape gradients for a `MaxRenderDimension` of 32,768; `PsContextOptions` has no field for that limit, so the binding MUST draw a page that uses one of them under another value with the managed backend. ABI 1.1 can append `uint32_t max_render_dimension` to `PsContextOptions` (0 for the default, read only when `size` covers it). | P1 | M3 | U |
| FR-NAT-074 | Sweep gradients and composite operators MUST be implemented exactly as FR-RAS-141 and FR-RAS-208 specify. | P1 | M5 | U |
| FR-NAT-075 | The decoder MUST read records longer than it knows up to its known fields, ignore unknown trailing fields whose bytes are all zero (03 §8, encoders write new fields' defaults as zero) and return `PS_ERR_UNSUPPORTED` for a non-zero unknown field, and the binding MUST use the managed backend for display lists whose minor version is above `display_list_max_minor`, so newer semantics are never silently dropped. | P1 | M3 | U |
| FR-NAT-073 | An unsupported command or feature MUST return `PS_ERR_UNSUPPORTED` before writing to the target, so the binding can render that page with the managed backend. | P1 | M4 | U |

### 4.4 .NET binding

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NAT-090 | The binding MUST declare only `ps_get_api` with `[LibraryImport]` and call the table through `delegate* unmanaged[Cdecl]` function pointers with blittable structs, so no runtime marshalling code is generated (NativeAOT). | P1 | M3 | C |
| FR-NAT-091 | The binding MUST register a `DllImportResolver` for its assembly that tries, in order, `NativeBackendOptions.LibraryPath`, the application base directory, `runtimes/<rid>/native/` under the base directory, and default probing, each with `NativeLibrary.TryLoad`. | P1 | M3 | U |
| FR-NAT-092 | On iOS, tvOS and Mac Catalyst the binding MUST resolve the library as `__Internal` (statically linked). | P2 | M6 | U |
| FR-NAT-093 | Load failure MUST report `PS2601` with every probed path; an ABI mismatch MUST report `PS2602` with both versions; context creation failure MUST report `PS2603`; in each case rendering MUST use the managed backend. | P1 | M3 | U |
| FR-NAT-094 | A render error (`PS_ERR_UNSUPPORTED`, `PS_ERR_INTERNAL`, `PS_ERR_DECODE`, `PS_ERR_OUT_OF_MEMORY`) MUST render that page with the managed backend and report `PS2604` with the status and message; `PS_ERR_CANCELLED` MUST become `OperationCanceledException`; `PS_ERR_CALLBACK` MUST rethrow the managed exception the callback captured (it signals a managed failure, not a native one), except when a picture could not be materialized: the managed backend then draws the page with its placeholder and reports the picture (FR-RAS-178), without `PS2604`. | P1 | M3 | U |
| FR-NAT-095 | Display lists MUST be handed over in the 03 §8 binary encoding written by the managed encoder (S03.10), cached per display list for repeated renders. | P1 | M3 | U |
| FR-NAT-096 | Target surfaces MUST be pinned pooled buffers (pinned object heap) passed without copying; callback images MUST be materialized by the managed `IImageMaterializer` and pinned until `release_image`. | P1 | M3 | U, B |
| FR-NAT-097 | Callbacks MUST be `[UnmanagedCallersOnly]` static methods that catch every exception and return `PS_ERR_CALLBACK`. | P1 | M3 | U |
| FR-NAT-098 | `NativeRenderCore.CreateFactory(options)` MUST return the `IRasterBackendFactory` that callers add to `RasterOptions.BackendOptions` (chapter 25 FR-RAS-353); precedence is `RasterOptions.Backend` first (`Managed` never uses the core, `Native` uses it whenever loaded), then for `Auto` the factory's `NativeMode`: `Auto` reports `IsEnabledForCurrentPlatform` from the gate table for the RID and CPU features, `Prefer` reports it true whenever loaded, `Disabled` never loads the library. | P1 | M3 | U |
| FR-NAT-099 | `NativeRenderCore.Status` MUST expose load state, version, ABI, CPU features, gate decision and the diagnostics of the load attempt. | P1 | M3 | U |
| FR-NAT-100 | Contexts MUST be pooled per thread (or created per render on WASM) and destroyed on process exit or binding disposal. | P2 | M6 | U |

### 4.5 Platforms and builds

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NAT-120 | Native assets MUST be built for the Rust targets of section 6.5 for each RID that 02 §3 marks P0 or P1, and for P2 RIDs as P2. | P1 | M6 | C |
| FR-NAT-121 | Linux glibc builds MUST target glibc 2.17 (manylinux2014 container or `cargo-zigbuild`); musl builds MUST link the Rust standard library statically and depend on nothing but the musl C library. | P1 | M6 | C |
| FR-NAT-122 | Android builds MUST produce one `.so` per ABI (arm64-v8a, x86_64, armeabi-v7a, x86) linked with 16 KB page alignment. | P2 | M6 | C |
| FR-NAT-123 | iOS, iOS simulator, tvOS and Mac Catalyst builds MUST produce static libraries added to consuming apps through `buildTransitive` targets with `NativeReference` items. | P2 | M6 | C |
| FR-NAT-124 | A browser-wasm build MAY be produced as an Emscripten static library linked with `NativeFileReference`, single-threaded unless WebAssembly threads are enabled by the app. | P3 | M7 | C |
| FR-NAT-125 | Linux RISC-V 64 and LoongArch 64 builds MAY be produced (P3). | P3 | M7 | C |
| FR-NAT-126 | Each build MUST run the native unit tests on its target (or under emulation) and the ABI conformance tests (02 §6). | P1 | M6 | C |

### 4.6 SIMD

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NAT-150 | Kernels MUST provide a scalar path and SIMD paths for x86-64 (SSE2 baseline, SSE4.1, AVX2; AVX-512 as P2) and AArch64 (NEON baseline), selected once per process with runtime feature detection. | P1 | M6 | U |
| FR-NAT-151 | Every SIMD path MUST produce results bit-identical to the scalar path: integer arithmetic or float operations in the scalar order, without fused multiply-add or approximate reciprocals. | P1 | M6 | U |
| FR-NAT-152 | A test-only environment switch `PS_NATIVE_FORCE_SIMD` (`scalar`, `sse41`, `avx2`, `avx512`, `neon`) MUST force a path, and MUST be ignored in release packages unless the binding passes it explicitly for tests. | P1 | M6 | U |
| FR-NAT-153 | WebAssembly builds MUST use `simd128` when built with it and the scalar path otherwise. | P3 | M7 | U |

### 4.7 Enablement gate

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NAT-190 | `cargo xtask gate --rid <rid>` MUST run the chapter 35 render benchmark suite with both backends on the RID's reference runner and compute the geometric-mean speedup of native over managed (median of 15 runs per page after 3 warm-ups). | P1 | M7 | B |
| FR-NAT-191 | The core MUST be enabled by default on a RID only when the speedup is at least 1.5 and the parity corpus passes the 03 §7 tolerance on that RID (ADR-0003). | P1 | M7 | B, V |
| FR-NAT-192 | Gate results (commit, toolchain, runner CPU, per-page times, speedup, parity result, decision) MUST be written to `native/gate/<rid>.json` and compiled into the binding's gate table at pack time. | P1 | M7 | C |
| FR-NAT-193 | The gate table MUST record the CPU feature level benchmarked; `Auto` MUST stay managed on a CPU below that level. | P1 | M7 | U |
| FR-NAT-194 | A release MUST NOT enable a RID whose gate result is older than the release's native source commit. | P1 | M7 | C |

### 4.8 Supply chain, reproducibility and packaging

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NAT-210 | Dependencies MUST be limited to crates under MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, Zlib, ISC or Unicode-3.0 (all compatible with PowerSharp's MIT license), enforced by `cargo-deny` `licenses` checks that fail CI. | P0 | M7 | C |
| FR-NAT-211 | `cargo-deny` MUST also deny RustSec advisories, non-crates.io sources and crates on the banned list (crates that do file or network I/O, spawn threads outside the context pool, or link system libraries beyond the C runtime). | P0 | M7 | C |
| FR-NAT-212 | The workspace SHOULD have no third-party runtime dependencies; each one added MUST be listed with its purpose and license in `native/DEPENDENCIES.md` and approved in review. | P1 | M3 | A |
| FR-NAT-213 | Builds MUST be reproducible: `--locked`, the pinned toolchain, `--remap-path-prefix` for source and registry paths, `SOURCE_DATE_EPOCH` from the commit time, deterministic archives for static libraries; CI MUST build each RID twice in clean environments and compare the outputs byte for byte. | P1 | M7 | C |
| FR-NAT-214 | The `PowerSharp.Rendering.Native` package MUST contain the binding assembly, `runtimes/<rid>/native/` assets for each built RID, the `buildTransitive` targets for static RIDs, `THIRD-PARTY-NOTICES.txt` generated by `cargo-about`, and an SBOM (02 §7). | P1 | M7 | C |
| FR-NAT-215 | Symbol files MUST be published as CI and release artifacts, not inside the package. | P1 | M7 | C |
| FR-NAT-216 | Native binaries MUST be signed with the owner-provided certificates where the platform supports it (Authenticode on Windows, codesign on Apple platforms). | P1 | M7 | M |
| FR-NAT-217 | Stripped dynamic libraries MUST be at most 3 MB per RID and static libraries at most 10 MB. | P2 | M7 | B |

### 4.9 Security

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NAT-240 | The decoder MUST treat display-list bytes as untrusted and reject malformed input with `PS_ERR_DECODE` without reading outside the buffer. | P1 | M3 | F |
| FR-NAT-241 | All size arithmetic MUST be checked (`checked_mul`, `checked_add`) and fail with `PS_ERR_LIMIT` on overflow. | P1 | M3 | F |
| FR-NAT-242 | Native memory use MUST stay within `memory_budget_bytes`, failing with `PS_ERR_LIMIT` rather than exceeding it. | P1 | M4 | U |
| FR-NAT-243 | The core MUST NOT read environment variables, files or the clock (the SIMD test switch is read by the binding and passed in). | P1 | M3 | A |

## 5. Serialization mapping

The core reads only the 03 §8 display-list binary encoding; there is no document format in scope.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-NAT-001 | The decoder MUST check the `PSDL` magic, reject a different major version with `PS_ERR_UNSUPPORTED_VERSION`, accept any minor version, skip unknown optional sections, and treat unknown trailing fields as FR-NAT-075 states. | P1 | M3 | U |
| SR-NAT-002 | Section offsets and lengths in the header MUST lie within the buffer, not overlap, and be aligned as 03 §8 requires. | P1 | M3 | U, F |
| SR-NAT-003 | Strings MUST be validated as UTF-8; paths MUST have verb counts consistent with their point counts; paints, strokes, images and glyph-run references MUST reference existing entries. | P1 | M3 | U, F |
| SR-NAT-004 | Command streams MUST be validated for balanced scopes and known opcodes before rendering starts. | P1 | M3 | U |
| SR-NAT-005 | The decoder MUST pass the golden byte files shared with the managed encoder tests (TR-DLS-001). | P1 | M3 | U |

## 6. Behaviour and algorithms

### 6.1 Load and render sequence

1. The binding resolves and loads the library (FR-NAT-091), calls `ps_get_api(1, required_minor)`, and checks `size` and versions.
2. Per thread it creates a context with limits and thread count from options and the chapter 05 limits.
3. Per page it encodes the display list (or reuses its encoded bytes), calls `display_list_load`, pins a pooled target surface, and calls `render_page` with callbacks.
4. The core decodes and validates, runs the prefetch phase (requests every image at its needed size and every glyph outline the page uses), then rasterizes (in bands when threaded), and returns.
5. The binding releases callback images, unpins the surface, and hands it to the chapter 25 post-processing and encoders.

### 6.2 Status codes

| Code | Name | Binding behaviour |
|---|---|---|
| 0 | `PS_OK` | success |
| −1 | `PS_ERR_INVALID_ARGUMENT` | bug: managed fallback, `PS2604` |
| −2 | `PS_ERR_ABI_MISMATCH` | disable native, `PS2602` |
| −3 | `PS_ERR_DECODE` | managed fallback, `PS2604` |
| −4 | `PS_ERR_UNSUPPORTED_VERSION` | disable native, `PS2602` |
| −5 | `PS_ERR_LIMIT` | `ResourceLimitExceededException` with the limit name |
| −6 | `PS_ERR_OUT_OF_MEMORY` | managed fallback, `PS2604` |
| −7 | `PS_ERR_CANCELLED` | `OperationCanceledException` |
| −8 | `PS_ERR_CALLBACK` | rethrow the captured managed exception |
| −9 | `PS_ERR_UNSUPPORTED` | managed fallback for the page, `PS2604` (info) |
| −10 | `PS_ERR_INTERNAL` | managed fallback, `PS2604` |

### 6.3 Threading

The commands of a page run one after the other. Each step of a command with many pixels (coverage and compositing of a fill, a clip mask, a layer, a pass of an effect) is split into bands of 64 rows at multiples of 64, which the calling thread and the workers take one by one. A band writes only its rows and has its own scratch memory, which is accounted for the worst case before the step begins. Vertical passes of an effect are split into strips of 16 columns instead. Because every pixel's value depends only on the commands and never on the boundaries, output is identical for any n. (Replaying the commands per band and tiles of 256 × 256 pixels, which this section asked for before, decode and flatten commands several times and repeat the work in the borders of the tiles. The drawback of steps: a page of many small drawings gains nothing from threads.)

### 6.4 Gate evaluation

For each benchmark page p: t_m(p) and t_n(p) are the medians of 15 timed renders after 3 warm-ups for the managed and native backends at the suite's resolution. Speedup = exp(mean over p of ln(t_m(p) ÷ t_n(p))). The decision is `enabled` when speedup ≥ 1.5 and the parity job for the same commit and RID passed.

### 6.5 RIDs and Rust targets

| RID | Rust target | Artifact |
|---|---|---|
| `win-x64`, `win-x86`, `win-arm64` | `x86_64-pc-windows-msvc`, `i686-pc-windows-msvc`, `aarch64-pc-windows-msvc` | `powersharp_render.dll` |
| `linux-x64`, `linux-arm64`, `linux-arm` | `x86_64-unknown-linux-gnu`, `aarch64-unknown-linux-gnu`, `armv7-unknown-linux-gnueabihf` (glibc 2.17) | `libpowersharp_render.so` |
| `linux-musl-x64`, `linux-musl-arm64` | `x86_64-unknown-linux-musl`, `aarch64-unknown-linux-musl` | `libpowersharp_render.so` |
| `osx-x64`, `osx-arm64` | `x86_64-apple-darwin`, `aarch64-apple-darwin` | `libpowersharp_render.dylib` |
| `android-arm64`, `android-x64`, `android-arm`, `android-x86` | `aarch64-linux-android`, `x86_64-linux-android`, `armv7-linux-androideabi`, `i686-linux-android` | `libpowersharp_render.so` |
| `ios-arm64`, `iossimulator-arm64`, `iossimulator-x64` | `aarch64-apple-ios`, `aarch64-apple-ios-sim`, `x86_64-apple-ios` | `libpowersharp_render.a` |
| `tvos-arm64`, `tvossimulator-arm64` | `aarch64-apple-tvos`, `aarch64-apple-tvos-sim` (open question 2) | `libpowersharp_render.a` |
| `maccatalyst-arm64`, `maccatalyst-x64` | `aarch64-apple-ios-macabi`, `x86_64-apple-ios-macabi` | `libpowersharp_render.a` |
| `browser-wasm` | `wasm32-unknown-emscripten` (P3) | `libpowersharp_render.a` |
| `linux-riscv64`, `linux-loongarch64` | `riscv64gc-unknown-linux-gnu`, `loongarch64-unknown-linux-gnu` (P3) | `libpowersharp_render.so` |

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-NAT-001 | The core MUST implement the raster semantics of 03 §6 with the algorithms and numeric conventions of chapter 25 §6.2–6.7, including a port of `DeterministicMath` that reproduces its golden tables bit for bit. | P1 | M5 | U, V |
| RR-NAT-002 | On the parity corpus, at least 99.9% of pixels per page MUST differ from the managed output by at most 2/255 per channel, no pixel by more than 16/255, and SSIM MUST be at least 0.995 (03 §7). | P1 | M7 | V |
| RR-NAT-003 | The S03.12 conformance scenes MUST render within the parity tolerance of their golden images, and exactly for scenes marked integer-exact. | P1 | M5 | U |
| RR-NAT-004 | Output MUST be byte-identical across thread counts and SIMD paths for the same RID, and across RIDs. | P1 | M6 | U |
| RR-NAT-005 | Glyphs MUST be rendered from the outlines delivered by callbacks with the glyph-cache quantization of FR-RAS-093. | P1 | M4 | U |

## 8. Errors, limits and security

| Code | Name | Severity | Meaning |
|---|---|---|---|
| PS2601 | NativeLibraryUnavailable | info | Native library not found or failed to load (probed paths listed); managed backend used |
| PS2602 | NativeVersionMismatch | warning | Native ABI or display-list version mismatch; native disabled |
| PS2603 | NativeContextFailed | warning | Native context creation failed; managed backend used |
| PS2604 | NativeRenderFallback | warning | Native render failed for a page (status and message); page rendered by the managed backend |
| PS2605 | NativeNotEnabledByGate | info | Native core not enabled for this RID or CPU by the gate; managed backend used |

Limits come from the chapter 05 and chapter 25 limits (`Raster.*`) and are passed in `PsContextOptions`; `display_list_load` applies the display-list limits (`MaxDisplayListCommands`, `MaxDisplayListPathPoints`, `MaxDisplayListResourcesPerKind`, `MaxSubListDepth`). The core draws at most 64 levels of sub-lists; a deeper list that the caller's limit allows is `PS_ERR_UNSUPPORTED`. Security rules are FR-NAT-032, FR-NAT-033 and FR-NAT-240..243.

## 9. Non-functional requirements

Measured on the RID's reference runner with the chapter 35 render suite.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NAT-001 | Single-threaded native rendering of the typical slide at 1920 × 1080 SHOULD be at least 2.5× faster than the managed backend on x64 with AVX2, and MUST be at least 1.5× faster for the RID to be enabled. | P1 | M7 | B |
| NFR-NAT-002 | With 4 internal threads, a 3840 × 2160 typical slide MUST render at least 2.8× faster than single-threaded native rendering. | P2 | M7 | B |
| NFR-NAT-003 | Loading the library and creating the first context MUST take under 5 ms. | P1 | M7 | B |
| NFR-NAT-004 | Per-page call overhead (encode reuse, pinning, callbacks prefetch excluding image materialization) MUST be under 50 µs. | P1 | M7 | B |
| NFR-NAT-005 | Native peak memory for a page MUST NOT exceed the managed backend's for the same page. | P1 | M7 | B |
| NFR-NAT-006 | Pixel surfaces MUST be shared without copies in either direction. | P1 | M3 | B |
| NFR-NAT-007 | Binaries MUST stay within the sizes of FR-NAT-217. | P2 | M7 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-NAT-001 | ABI conformance tests MUST call every table function with valid, null and invalid arguments, check version negotiation, struct-size handling, status codes and `last_error`, from Rust and from a C harness compiled with each platform's C compiler. | P1 | M3 | U |
| TR-NAT-002 | The header MUST be checked against the Rust definitions by layout assertions (size, alignment and offset of every field) compiled in the C harness. | P1 | M3 | U |
| TR-NAT-003 | Decoder tests MUST pass the shared golden display-list files and a set of malformed files with expected statuses. | P1 | M3 | U |
| TR-NAT-004 | The parity harness (S36.07) MUST run the parity corpus nightly on every native RID and on every change under `/native`. | P1 | M5 | V |
| TR-NAT-005 | Fuzz targets for the decoder, random command streams, resampling, blur and ABI call sequences MUST run nightly for at least one CPU hour each with no crash, panic, hang or limit violation. | P1 | M6 | F |
| TR-NAT-006 | Unit tests and fuzz-corpus replays MUST run under AddressSanitizer and LeakSanitizer on linux-x64, and crates with `unsafe` code MUST pass their unit tests under Miri. | P1 | M6 | F |
| TR-NAT-007 | The reproducibility check (FR-NAT-213) MUST run for every RID in the release workflow. | P1 | M7 | C |
| TR-NAT-008 | Smoke tests MUST load the package and render a slide on Windows, Linux glibc and musl, macOS, an Android emulator, the iOS simulator and Mac Catalyst. | P1 | M6 | C |
| TR-NAT-009 | Fallback tests MUST cover a missing library, a wrong ABI version, a context failure, an unsupported command and a cancelled render. | P1 | M3 | U |
| TR-NAT-010 | SIMD equivalence tests MUST force each available path and compare outputs byte for byte. | P1 | M6 | U |
| TR-NAT-011 | Thread-count equivalence tests MUST compare outputs for 1, 2, 3 and 8 threads. | P1 | M6 | U |
| TR-NAT-012 | The gate job MUST produce `native/gate/<rid>.json` for every enabled RID before release. | P1 | M7 | B |
| TR-NAT-013 | `cargo-deny` and `cargo-about` MUST run on every change under `/native`. | P0 | M3 | C |

Exit criteria for E26: TR-NAT-001..013 pass on all P0 and P1 RIDs; the gate decision is recorded for each; with the core disabled or missing, every managed test still passes.

## 11. Feature coverage matrix

No inventoried Aspose.Slides type maps to this chapter. The research inventory records Aspose's native GDI+-style engine (501 exported functions, [native-boundary.md](../research/aspose-slides-inspection/native-boundary.md)), but it has no public .NET types; PowerSharp's native core is an internal accelerator without a public API counterpart, so this matrix is empty.

## 12. AI surface

The native core adds no operations, `DeckView` fields, refs or lint rules: it changes how fast pages render, not what agents can do or see.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NAT-260 | Agent-facing renders (vision renders, `render_slide`, `export_presentation`) MUST produce results within the parity tolerance whether or not the native core is used, and MUST report the backend used (FR-RAS-403). | P1 | M7 | V |
| FR-NAT-261 | Native fallback diagnostics (PS2601..PS2605) MUST appear in tool results' warnings so agents and operators can see why a render was slower. | P2 | M7 | U |

## 13. Open questions

1. `panic = "abort"` (02 §6) terminates the host process if a panic slips through. In a shared server (the agent server and the MCP server, threat model gap G-09) one hostile deck could then end every session, and the managed fallback cannot catch an abort. Proposed: keep abort, enforce the no-panic lints and fuzzing, and revisit with `catch_unwind` at the ABI boundary if fuzzing finds panics; before the native gate (NFR-NFR-280) also decide whether server hosts get an optional out-of-process renderer or stay on the managed backend. Lead decides. Tracked as D-118.
2. tvOS targets need a Rust target tier that ships the standard library, or `-Zbuild-std` on a pinned nightly. E26 decides when the tvOS build is set up. Answered: the pinned stable toolchain 1.100.1 ships the standard library of `aarch64-apple-tvos` and `aarch64-apple-tvos-sim` ([tvos-toolchain.md](../native/tvos-toolchain.md)).
3. Whether native image decoding (FR-NAT-071) is worth its complexity. Proposed: no for 1.0. Owner decides with benchmark data. Tracked as D-063.
4. WebAssembly threads and SIMD for the browser build. Proposed: single-threaded `simd128` build at P3. Owner decides. Tracked as D-064.
5. Code-signing certificates for Windows and Apple binaries (02 open question 4). Owner provides. Tracked as D-005.
6. Whether AVX-512 paths pay off given frequency throttling on some CPUs. E26 decides from gate data.
7. One package with all RIDs or per-RID packages for size. Proposed: one package until it exceeds 50 MB. Owner decides. Tracked as D-065.
8. Gate thresholds for Tier 2 and Tier 3 RIDs without dedicated benchmark runners. Proposed: stay opt-in. Lead decides. Tracked as D-119.
9. ~~How `psr_abi_version()` reports `PS_ABI_MAJOR` and `PS_ABI_MINOR`.~~ Resolved by T26.01.02: the placeholder export is removed, and the version is negotiated only through `ps_get_api(major, min_minor, out)`, whose table carries `abi_major` and `abi_minor` as separate `u16` fields. No packed form exists.
10. Native library probing and integrity (threat model gap G-08). FR-NAT-091 probes the caller's path, the application directory, `runtimes/<rid>/native` and the default probing paths, and nothing verifies the library that is loaded, so a planted library in a writable directory could be loaded. Proposed: restrict default probing to the assembly's own directory and the `runtimes/<rid>/native` asset (never the current directory or `PATH`), keep the caller's explicit path first, and optionally check the library's SHA-256 against a value stored in the package. Lead decides. Tracked as D-142.
