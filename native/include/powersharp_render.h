/*
 * PowerSharp native rendering core: C ABI (spec 26 section 3.2, ABI 1.0). MIT licensed.
 *
 * This header is maintained by hand and is the contract between the Rust library (native/crates/powersharp-render,
 * src/abi_types.rs, src/status.rs, src/version.rs) and its callers (the .NET binding and the C harness). Three checks
 * keep the sides in step: the layout baselines of native/crates/ps-abi-tests (Rust definitions against the recorded
 * offsets), the _Static_assert block of native/tests/c-harness/harness.c (this header against the same baselines,
 * compiled by the platform C compiler, TR-NAT-002) and the constant checks of ps-abi-tests/tests/layout.rs.
 *
 * Linking. The dynamic library exports exactly one symbol, ps_get_api; everything else is reached through the PsApi
 * function table it returns (FR-NAT-003). Define PS_STATIC when linking the static library on Windows.
 *
 * Versioning (FR-NAT-022). Additive changes (a function appended to PsApi, a field appended to a struct that begins
 * with `size`) raise PS_ABI_MINOR; every other change raises PS_ABI_MAJOR. A caller asks ps_get_api for (major,
 * min_minor) and uses only the table entries and struct fields that this header declares for the version it asked for.
 *
 * Structs (FR-NAT-021). Every input struct and the PsApi table begin with a `size` field. A caller sets `size` to
 * sizeof of the struct as compiled; the library accepts a struct that is at least as large as the 1.0 version and reads
 * only the 1.0 fields.
 *
 * Buffers (FR-NAT-025). Every pointer passed to the library is borrowed for the duration of the call only.
 *
 * Threads (FR-NAT-031). A PsContext is used by one thread at a time. A PsDisplayList is immutable and may be used from
 * several contexts at once.
 */
#ifndef POWERSHARP_RENDER_H
#define POWERSHARP_RENDER_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* ABI version of this header (spec 26 section 3.2). */
#define PS_ABI_MAJOR 1
#define PS_ABI_MINOR 0

/*
 * PS_EXPORT marks the one exported function. On Windows a caller imports it from the DLL (__declspec(dllimport))
 * unless PS_STATIC is defined for the static library; elsewhere the symbol has default visibility.
 */
#if defined(_WIN32) || defined(__CYGWIN__)
#if defined(PS_STATIC)
#define PS_EXPORT
#else
#define PS_EXPORT __declspec(dllimport)
#endif
#elif defined(__GNUC__) || defined(__clang__)
#define PS_EXPORT __attribute__((visibility("default")))
#else
#define PS_EXPORT
#endif

/* Status codes (spec 26 section 6.2). PS_OK is 0 and every error is negative. */
typedef int32_t PsStatus;

#define PS_OK 0
#define PS_ERR_INVALID_ARGUMENT (-1) /* a pointer or struct argument was null or invalid */
#define PS_ERR_ABI_MISMATCH (-2)     /* the requested ABI major or minor is not provided */
#define PS_ERR_DECODE (-3)           /* the display-list bytes are malformed */
#define PS_ERR_UNSUPPORTED_VERSION (-4) /* the display list has a major version this library does not read */
#define PS_ERR_LIMIT (-5)            /* a size computation overflowed or a configured limit was exceeded */
#define PS_ERR_OUT_OF_MEMORY (-6)    /* an allocation failed */
#define PS_ERR_CANCELLED (-7)        /* the cancel flag was set */
#define PS_ERR_CALLBACK (-8)         /* a callback reported a failure */
#define PS_ERR_UNSUPPORTED (-9)      /* the command or feature is not implemented */
#define PS_ERR_INTERNAL (-10)        /* a bug in the library */

/* Pixel formats of PsSurfaceDesc and PsImageDesc. */
#define PS_FORMAT_RGBA8_PREMUL 1u /* premultiplied RGBA, 8 bits per channel: the only 1.0 format */

/* PsRenderParams.flags */
#define PS_RENDER_ANTIALIAS (1u << 0)
#define PS_RENDER_TRANSPARENT_BACKGROUND (1u << 1) /* start from a transparent target, not the page background */

/* PsIslandParams.flags */
#define PS_ISLAND_INCLUDE_BACKDROP (1u << 0) /* first draw the page content that precedes the island layer */

/* PsRenderResult.degraded_flags (reported by the binding as PS2502) */
#define PS_DEGRADED_LAYER_DEPTH (1u << 0)  /* the layer-depth limit was reached and deeper layers were flattened */
#define PS_DEGRADED_LAYER_PIXELS (1u << 1) /* the layer-pixel limit was reached */
#define PS_DEGRADED_EFFECT_RADIUS (1u << 2) /* an effect radius was clamped to the limit */

/* cpu_features() bits */
#define PS_CPU_SSE2 (UINT64_C(1) << 0)
#define PS_CPU_SSE41 (UINT64_C(1) << 1)
#define PS_CPU_AVX2 (UINT64_C(1) << 2)
#define PS_CPU_AVX512 (UINT64_C(1) << 3) /* AVX-512 F, BW and VL */
#define PS_CPU_NEON (UINT64_C(1) << 16)
#define PS_CPU_SIMD128 (UINT64_C(1) << 24) /* WebAssembly SIMD128 */

/* Opaque handles. Only the library creates and destroys them; destroy and release functions accept NULL. */
typedef struct PsContext PsContext;         /* opaque, single-threaded */
typedef struct PsDisplayList PsDisplayList; /* opaque, immutable, shareable */
typedef struct PsPathSink PsPathSink;       /* native-owned; filled through the path_sink_* functions */

/* Caller-owned target pixels, premultiplied RGBA8 (FR-NAT-026). */
typedef struct PsSurfaceDesc {
    uint8_t* pixels;
    uint32_t width;
    uint32_t height;
    size_t stride; /* bytes from the start of one row to the next */
    uint32_t format;
} PsSurfaceDesc;

/* Borrowed pixels that get_image returns (FR-NAT-027). */
typedef struct PsImageDesc {
    const uint8_t* pixels;
    uint32_t width;
    uint32_t height;
    size_t stride;
    uint32_t format;
} PsImageDesc;

/*
 * Callbacks and the cancellation flag of one render call (FR-NAT-027..030). render_page and render_island refuse a null
 * PsCallbacks pointer and a null function pointer with PS_ERR_INVALID_ARGUMENT; only cancel_flag may be null, and then the
 * call cannot be cancelled. `user` is passed back unchanged and may hold any value.
 */
typedef struct PsCallbacks {
    uint32_t size; /* sizeof(PsCallbacks) as compiled by the caller */
    void* user;
    PsStatus (*get_image)(void* user, uint32_t image_id, uint32_t target_w, uint32_t target_h, PsImageDesc* out);
    void (*release_image)(void* user, uint32_t image_id, const PsImageDesc* image);
    PsStatus (*get_glyph_outline)(void* user, uint32_t outline_id, PsPathSink* sink);
    const volatile int32_t* cancel_flag; /* non-zero requests cancellation; may be null */
} PsCallbacks;

/* Limits and options of a context (FR-NAT-072, FR-NAT-152). A limit of 0 selects the default of the library. */
typedef struct PsContextOptions {
    uint32_t size;
    uint32_t max_threads;
    uint64_t max_pixels;
    uint32_t max_layer_depth;
    uint64_t max_layer_pixels;
    uint64_t max_island_pixels;
    uint64_t memory_budget_bytes;
    float max_effect_radius_px; /* MaxEffectRadiusPoints converted to pixels by the binding */
    uint32_t simd_override;     /* 0 auto, 1 scalar, 2 sse41, 3 avx2, 4 avx512, 5 neon (tests only, FR-NAT-152) */
    /* Limits of display_list_load, named after MaxDisplayListCommands and so on of chapter 05. */
    uint32_t max_display_list_commands;           /* commands of the page and of each sub-list */
    uint32_t max_display_list_path_points;        /* points of all paths and glyph outlines */
    uint32_t max_display_list_resources_per_kind; /* entries of each resource table */
    uint32_t max_sub_list_depth; /* levels; a list deeper than 64 is PS_ERR_UNSUPPORTED whatever the limit */
} PsContextOptions;

/* Parameters of one page render, never null; background, sizing and post-processing stay managed. */
typedef struct PsRenderParams {
    uint32_t size;
    uint32_t flags;                  /* PS_RENDER_ANTIALIAS, PS_RENDER_TRANSPARENT_BACKGROUND */
    float device_transform[6];       /* page points to device pixels, row-vector Matrix3x2 order */
    uint32_t interpolation_override; /* 0 = none, else 1 + ImageInterpolation */
} PsRenderParams;

/* Parameters of one raster-island render, never null. */
typedef struct PsIslandParams {
    uint32_t size;
    uint32_t flags;              /* PS_ISLAND_INCLUDE_BACKDROP */
    int32_t layer_command_index; /* -1 = whole page (FR-RAS-265) */
    float device_transform[6];   /* island grid: page points to island pixels */
} PsIslandParams;

/* Out-parameter of render_page and render_island (trailing argument since ABI 1.0). */
typedef struct PsRenderResult {
    uint32_t size;
    uint32_t degraded_flags; /* PS_DEGRADED_* bits */
} PsRenderResult;

/* The function table that ps_get_api returns (spec 26 section 3.2). */
typedef struct PsApi {
    uint32_t size; /* sizeof(PsApi) of the library */
    uint16_t abi_major;
    uint16_t abi_minor;
    uint16_t display_list_major;
    uint16_t display_list_max_minor; /* highest 03 section 8 display-list minor that is fully supported */
    const char* (*version)(void);    /* static UTF-8 string "<crate version>+abi.<major>.<minor>" */
    uint64_t (*cpu_features)(void);  /* PS_CPU_* bits */
    PsStatus (*context_create)(const PsContextOptions* options, PsContext** out);
    void (*context_destroy)(PsContext* ctx); /* accepts NULL */
    PsStatus (*display_list_load)(PsContext* ctx, const uint8_t* data, size_t length, PsDisplayList** out);
    void (*display_list_release)(PsDisplayList* list); /* accepts NULL */
    PsStatus (*render_page)(PsContext* ctx, const PsDisplayList* list, const PsRenderParams* params,
                            const PsCallbacks* callbacks, PsSurfaceDesc* target, PsRenderResult* result);
    PsStatus (*render_island)(PsContext* ctx, const PsDisplayList* list, const PsIslandParams* params,
                              const PsCallbacks* callbacks, PsSurfaceDesc* target, PsRenderResult* result);
    PsStatus (*resample)(PsContext* ctx, const PsImageDesc* source, PsSurfaceDesc* target, uint32_t filter);
    PsStatus (*blur)(PsContext* ctx, PsSurfaceDesc* image, float sigma_x, float sigma_y);
    /* Copies the latest error message of ctx (UTF-8, NUL-terminated, cut at a character boundary) and returns its
       length in bytes; a NULL ctx reports "no context". */
    size_t (*last_error)(const PsContext* ctx, char* buffer, size_t capacity);
    void (*path_sink_move_to)(PsPathSink* sink, float x, float y); /* used by get_glyph_outline */
    void (*path_sink_line_to)(PsPathSink* sink, float x, float y);
    void (*path_sink_quad_to)(PsPathSink* sink, float x1, float y1, float x, float y);
    void (*path_sink_cubic_to)(PsPathSink* sink, float x1, float y1, float x2, float y2, float x, float y);
    void (*path_sink_close)(PsPathSink* sink);
} PsApi;

/*
 * Negotiates the ABI. Returns PS_OK and stores the static, immutable table in *out when `major` equals PS_ABI_MAJOR of
 * the library and `min_minor` is at most its minor version; returns PS_ERR_ABI_MISMATCH otherwise and
 * PS_ERR_INVALID_ARGUMENT when `out` is NULL, and leaves *out untouched in both cases. The caller must not free or
 * write to the table.
 */
PS_EXPORT PsStatus ps_get_api(uint16_t major, uint16_t min_minor, const PsApi** out);

#ifdef __cplusplus
} /* extern "C" */
#endif

#endif /* POWERSHARP_RENDER_H */
