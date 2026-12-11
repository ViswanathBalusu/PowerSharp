// C++17 check of native/include/powersharp_render.h (T26.01.05). MIT licensed.
//
// The file is compiled, never run: it proves that the header is valid C++17 under -Wall -Wextra -Werror (gcc and
// clang) and /W4 /WX (MSVC), that `extern "C"` linkage works, and that the layout baselines of layout_checks.h hold
// for C++ as well as for C (the checks are static_asserts).
#include "layout_checks.h"
#include "powersharp_render.h"

namespace {

// Touches every constant and type so that a rename or removal breaks this file.
[[maybe_unused]] int touch_header(const PsApi** table)
{
    static_assert(PS_ABI_MAJOR == 1 && PS_ABI_MINOR == 0, "ABI 1.0");
    static_assert(PS_OK == 0 && PS_ERR_INTERNAL == -10, "status codes");
    static_assert(PS_FORMAT_RGBA8_PREMUL == 1u, "format");
    static_assert(PS_RENDER_ANTIALIAS != PS_RENDER_TRANSPARENT_BACKGROUND, "render flags");
    static_assert(PS_ISLAND_INCLUDE_BACKDROP == 1u, "island flags");
    static_assert(PS_DEGRADED_EFFECT_RADIUS == 4u, "degraded flags");
    static_assert(PS_CPU_SIMD128 == (UINT64_C(1) << 24), "cpu bits");
    static_assert(PS_CPU_NEON > PS_CPU_AVX512, "cpu bits");

    PsContextOptions options{};
    options.size = static_cast<uint32_t>(sizeof options);
    PsRenderParams render{};
    PsIslandParams island{};
    PsRenderResult result{};
    PsCallbacks callbacks{};
    PsSurfaceDesc surface{};
    PsImageDesc image{};
    const PsStatus status = ps_get_api(PS_ABI_MAJOR, PS_ABI_MINOR, table);
    return static_cast<int>(options.size + render.size + island.size + result.size + callbacks.size + surface.width
                            + image.width) + status;
}

}  // namespace
