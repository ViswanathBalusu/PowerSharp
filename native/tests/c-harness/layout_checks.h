/*
 * Compile-time layout assertions for powersharp_render.h (TR-NAT-002). MIT licensed.
 *
 * Each PS_FIELD line checks the offset and the size of one field and each PS_STRUCT line sizeof and alignof of one struct.
 * The lines are in layout_baseline.h, which native/crates/ps-abi-tests/build.rs writes from its baseline/layout-ptr64.txt
 * or layout-ptr32.txt. The Rust definitions (tests/layout.rs) and the C# structs (StructLayoutTests) are checked against
 * the same files, so the four cannot drift apart unnoticed.
 *
 * The file is valid C11 and C++17. Alignment is asserted per struct only, because C has no portable way to ask for the
 * alignment of a field; the Rust test checks every field.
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

/* The numbers: one line for each struct and field, written by ps-abi-tests/build.rs from the baseline of the pointer width. */
#include "layout_baseline.h"

#endif /* POWERSHARP_LAYOUT_CHECKS_H */
