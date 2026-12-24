/*
 * The layout of every struct of powersharp_render.h as the platform C compiler sees it (T26.17.01, TR-NAT-002). MIT licensed.
 *
 * The file has no code: it does not compile when the header disagrees with the baseline of the pointer width, which
 * ps-abi-tests/build.rs turns into the assertions of layout_baseline.h.
 */
#include "layout_checks.h"

/* ISO C asks for a declaration; the assertions are ones, but a compiler may want an external name in the object. */
extern const int ps_layout_asserts_compiled;
const int ps_layout_asserts_compiled = 1;
