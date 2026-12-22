/*
 * Compile-time layout assertions for powersharp_render.h (TR-NAT-002). MIT licensed.
 *
 * Each PS_FIELD line records `offset` and `size` of one field and each PS_STRUCT line records `sizeof` and `alignof` of
 * one struct, for a 64-bit and a 32-bit pointer target (the first number of each pair is the 64-bit one). The numbers are
 * the ones of native/crates/ps-abi-tests/baseline/layout-ptr64.txt and layout-ptr32.txt; the Rust side checks the same
 * baselines against the Rust definitions (tests/layout.rs), so header, baseline and Rust cannot drift apart unnoticed.
 *
 * The file is valid C11 and C++17. Alignment is asserted per struct only, because C has no portable way to ask for the
 * alignment of a field; the Rust test checks every field. A uint64_t is 8-byte aligned on every target except 32-bit
 * x86 System V (Linux, Android), where it is 4; the expected alignment of the one struct with a uint64_t field follows
 * that through PS_ALIGN_U64.
 */
#ifndef POWERSHARP_LAYOUT_CHECKS_H
#define POWERSHARP_LAYOUT_CHECKS_H

#include <stddef.h>
#include <stdint.h>

#include "powersharp_render.h"

#ifdef __cplusplus
#define PS_STATIC_ASSERT(condition, message) static_assert(condition, message)
#define PS_ALIGNOF(type) alignof(type)
#else
#define PS_STATIC_ASSERT(condition, message) _Static_assert(condition, message)
#define PS_ALIGNOF(type) _Alignof(type)
#endif

/* Selects the 64-bit or the 32-bit pointer value as a size_t constant expression. */
#define PS_PTRSZ(v64, v32) (sizeof(void*) == 8 ? (size_t)(v64) : (size_t)(v32))

/* Alignment of a uint64_t on this target (8, or 4 on 32-bit x86 System V). */
#define PS_ALIGN_U64 PS_ALIGNOF(uint64_t)

#define PS_FIELD(S, F, OFFSET, SIZE)                                                \
    PS_STATIC_ASSERT(offsetof(S, F) == (size_t)(OFFSET), #S "." #F " offset");      \
    PS_STATIC_ASSERT(sizeof(((S*)0)->F) == (size_t)(SIZE), #S "." #F " size")

#define PS_STRUCT(S, SIZE, ALIGN)                                           \
    PS_STATIC_ASSERT(sizeof(S) == (size_t)(SIZE), #S " sizeof");            \
    PS_STATIC_ASSERT(PS_ALIGNOF(S) == (size_t)(ALIGN), #S " alignof")

/* Opaque handles are incomplete types in C: only the pointers are part of the ABI. */
PS_STATIC_ASSERT(sizeof(PsContext*) == sizeof(void*), "PsContext pointer");
PS_STATIC_ASSERT(sizeof(PsDisplayList*) == sizeof(void*), "PsDisplayList pointer");
PS_STATIC_ASSERT(sizeof(PsPathSink*) == sizeof(void*), "PsPathSink pointer");

/* PsSurfaceDesc: 64-bit 32 bytes / 32-bit 20 bytes. */
PS_STRUCT(PsSurfaceDesc, PS_PTRSZ(32, 20), PS_PTRSZ(8, 4));
PS_FIELD(PsSurfaceDesc, pixels, PS_PTRSZ(0, 0), PS_PTRSZ(8, 4));
PS_FIELD(PsSurfaceDesc, width, PS_PTRSZ(8, 4), 4);
PS_FIELD(PsSurfaceDesc, height, PS_PTRSZ(12, 8), 4);
PS_FIELD(PsSurfaceDesc, stride, PS_PTRSZ(16, 12), PS_PTRSZ(8, 4));
PS_FIELD(PsSurfaceDesc, format, PS_PTRSZ(24, 16), 4);

/* PsImageDesc: same shape as PsSurfaceDesc. */
PS_STRUCT(PsImageDesc, PS_PTRSZ(32, 20), PS_PTRSZ(8, 4));
PS_FIELD(PsImageDesc, pixels, PS_PTRSZ(0, 0), PS_PTRSZ(8, 4));
PS_FIELD(PsImageDesc, width, PS_PTRSZ(8, 4), 4);
PS_FIELD(PsImageDesc, height, PS_PTRSZ(12, 8), 4);
PS_FIELD(PsImageDesc, stride, PS_PTRSZ(16, 12), PS_PTRSZ(8, 4));
PS_FIELD(PsImageDesc, format, PS_PTRSZ(24, 16), 4);

/* PsCallbacks: 64-bit 48 bytes / 32-bit 24 bytes. */
PS_STRUCT(PsCallbacks, PS_PTRSZ(48, 24), PS_PTRSZ(8, 4));
PS_FIELD(PsCallbacks, size, 0, 4);
PS_FIELD(PsCallbacks, user, PS_PTRSZ(8, 4), PS_PTRSZ(8, 4));
PS_FIELD(PsCallbacks, get_image, PS_PTRSZ(16, 8), PS_PTRSZ(8, 4));
PS_FIELD(PsCallbacks, release_image, PS_PTRSZ(24, 12), PS_PTRSZ(8, 4));
PS_FIELD(PsCallbacks, get_glyph_outline, PS_PTRSZ(32, 16), PS_PTRSZ(8, 4));
PS_FIELD(PsCallbacks, cancel_flag, PS_PTRSZ(40, 20), PS_PTRSZ(8, 4));

/* PsContextOptions: 72 bytes on both; 8-byte aligned wherever a uint64_t is. */
PS_STRUCT(PsContextOptions, 72, PS_PTRSZ(8, PS_ALIGN_U64));
PS_FIELD(PsContextOptions, size, 0, 4);
PS_FIELD(PsContextOptions, max_threads, 4, 4);
PS_FIELD(PsContextOptions, max_pixels, 8, 8);
PS_FIELD(PsContextOptions, max_layer_depth, 16, 4);
PS_FIELD(PsContextOptions, max_layer_pixels, 24, 8);
PS_FIELD(PsContextOptions, max_island_pixels, 32, 8);
PS_FIELD(PsContextOptions, memory_budget_bytes, 40, 8);
PS_FIELD(PsContextOptions, max_effect_radius_px, 48, 4);
PS_FIELD(PsContextOptions, simd_override, 52, 4);
PS_FIELD(PsContextOptions, max_display_list_commands, 56, 4);
PS_FIELD(PsContextOptions, max_display_list_path_points, 60, 4);
PS_FIELD(PsContextOptions, max_display_list_resources_per_kind, 64, 4);
PS_FIELD(PsContextOptions, max_sub_list_depth, 68, 4);

/* PsRenderParams: 36 bytes on both. */
PS_STRUCT(PsRenderParams, 36, 4);
PS_FIELD(PsRenderParams, size, 0, 4);
PS_FIELD(PsRenderParams, flags, 4, 4);
PS_FIELD(PsRenderParams, device_transform, 8, 24);
PS_FIELD(PsRenderParams, interpolation_override, 32, 4);

/* PsIslandParams: 36 bytes on both. */
PS_STRUCT(PsIslandParams, 36, 4);
PS_FIELD(PsIslandParams, size, 0, 4);
PS_FIELD(PsIslandParams, flags, 4, 4);
PS_FIELD(PsIslandParams, layer_command_index, 8, 4);
PS_FIELD(PsIslandParams, device_transform, 12, 24);

/* PsRenderResult: 8 bytes on both. */
PS_STRUCT(PsRenderResult, 8, 4);
PS_FIELD(PsRenderResult, size, 0, 4);
PS_FIELD(PsRenderResult, degraded_flags, 4, 4);

/* PsApi: 64-bit 144 bytes / 32-bit 76 bytes. The function pointers start at 16 (64-bit, after padding) or 12. */
PS_STRUCT(PsApi, PS_PTRSZ(144, 76), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, size, 0, 4);
PS_FIELD(PsApi, abi_major, 4, 2);
PS_FIELD(PsApi, abi_minor, 6, 2);
PS_FIELD(PsApi, display_list_major, 8, 2);
PS_FIELD(PsApi, display_list_max_minor, 10, 2);
PS_FIELD(PsApi, version, PS_PTRSZ(16, 12), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, cpu_features, PS_PTRSZ(24, 16), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, context_create, PS_PTRSZ(32, 20), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, context_destroy, PS_PTRSZ(40, 24), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, display_list_load, PS_PTRSZ(48, 28), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, display_list_release, PS_PTRSZ(56, 32), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, render_page, PS_PTRSZ(64, 36), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, render_island, PS_PTRSZ(72, 40), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, resample, PS_PTRSZ(80, 44), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, blur, PS_PTRSZ(88, 48), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, last_error, PS_PTRSZ(96, 52), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, path_sink_move_to, PS_PTRSZ(104, 56), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, path_sink_line_to, PS_PTRSZ(112, 60), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, path_sink_quad_to, PS_PTRSZ(120, 64), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, path_sink_cubic_to, PS_PTRSZ(128, 68), PS_PTRSZ(8, 4));
PS_FIELD(PsApi, path_sink_close, PS_PTRSZ(136, 72), PS_PTRSZ(8, 4));

#endif /* POWERSHARP_LAYOUT_CHECKS_H */
