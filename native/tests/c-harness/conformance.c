/*
 * The function-level conformance suite in C (T26.17.02, TR-NAT-001, FR-NAT-020, FR-NAT-021, FR-NAT-023, FR-NAT-024).
 * MIT licensed.
 *
 * Runs the cases of cases.h through the function table, last_error at each capacity, and the negotiation of every version from
 * (0, 0) to (2, 2). ps-abi-tests/tests/conformance.rs does the same from Rust and calls ps_conformance_run with the bytes of a
 * display list, because the library itself makes none.
 */
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "powersharp_render.h"
#include "tap.h"

int ps_conformance_run(const uint8_t* data, size_t length);

enum { SIDE = 16, STRIDE = SIDE * 4, UNKNOWN = 1 };

typedef struct Case {
    const char* function;
    const char* name;
    PsStatus status;
} Case;

static const Case CASES[] = {
#define PS_CASE(function, name, status) {#function, #name, status},
#include "cases.h"
#undef PS_CASE
};

/* What a call needs when nothing is wrong with it. */
typedef struct Fixture {
    const PsApi* api;
    const uint8_t* data;
    size_t length;
    PsContext* ctx;
    PsDisplayList* list;
} Fixture;

/* A struct and bytes behind it that a 1.0 library must not look at. */
#define LARGER(TYPE)          \
    struct {                  \
        TYPE base;            \
        uint8_t trailing[40]; \
    }

static uint8_t pixels[SIDE * STRIDE];
static uint8_t other_pixels[SIDE * STRIDE];

static int is(const char* actual, const char* expected)
{
    return strcmp(actual, expected) == 0;
}

static PsStatus get_image(void* user, uint32_t id, uint32_t width, uint32_t height, PsImageDesc* out)
{
    (void)user;
    (void)id;
    (void)width;
    (void)height;
    (void)out;
    return PS_ERR_UNSUPPORTED;
}

static void release_image(void* user, uint32_t id, const PsImageDesc* image)
{
    (void)user;
    (void)id;
    (void)image;
}

static PsStatus get_glyph_outline(void* user, uint32_t id, PsPathSink* sink)
{
    (void)user;
    (void)id;
    (void)sink;
    return PS_ERR_UNSUPPORTED;
}

static PsSurfaceDesc surface(uint8_t* bytes)
{
    PsSurfaceDesc desc;
    memset(&desc, 0, sizeof desc);
    desc.pixels = bytes;
    desc.width = SIDE;
    desc.height = SIDE;
    desc.stride = STRIDE;
    desc.format = PS_FORMAT_RGBA8_PREMUL;
    return desc;
}

/* Sets the size of a struct as the end of the case name says, and returns whether the name was one of the four. */
static int set_size(const char* name, const char* prefix, uint32_t* size, size_t full, size_t larger)
{
    size_t length = strlen(prefix);
    if (strncmp(name, prefix, length) != 0) {
        return 0;
    }
    name += length;
    if (is(name, "size_zero")) {
        *size = 0;
    } else if (is(name, "size_short")) {
        *size = (uint32_t)full - 1u;
    } else if (is(name, "size_long")) {
        *size = (uint32_t)larger;
    } else {
        return 0;
    }
    return 1;
}

static PsStatus context_create(const Fixture* fixture, const char* name)
{
    LARGER(PsContextOptions) options;
    const PsContextOptions* passed = &options.base;
    PsContext* ctx = NULL;
    PsContext** out = &ctx;
    PsStatus status;

    memset(&options, 0xAB, sizeof options);
    memset(&options.base, 0, sizeof options.base);
    options.base.size = (uint32_t)sizeof options.base;
    if (is(name, "null_options")) {
        passed = NULL;
    } else if (is(name, "null_out")) {
        out = NULL;
    } else if (is(name, "too_many_threads")) {
        options.base.max_threads = 65;
    } else if (is(name, "negative_radius")) {
        options.base.max_effect_radius_px = -1.0f;
    } else if (is(name, "nan_radius")) {
        options.base.max_effect_radius_px = NAN;
    } else if (is(name, "scalar_kernels")) {
        options.base.simd_override = 1;
    } else if (is(name, "unknown_kernels")) {
        options.base.simd_override = 6;
    } else if (!is(name, "valid")
               && !set_size(name, "", &options.base.size, sizeof options.base, sizeof options)) {
        return UNKNOWN;
    }
    status = fixture->api->context_create(passed, out);
    TAP_OK((status == PS_OK) == (ctx != NULL), "a context exactly when the status is PS_OK");
    fixture->api->context_destroy(ctx);
    return status;
}

static PsStatus display_list_load(const Fixture* fixture, const char* name)
{
    PsContext* ctx = fixture->ctx;
    const uint8_t* data = fixture->data;
    size_t length = fixture->length;
    PsDisplayList* list = NULL;
    PsDisplayList** out = &list;
    PsStatus status;

    if (is(name, "null_context")) {
        ctx = NULL;
    } else if (is(name, "wrong_kind")) {
        ctx = (PsContext*)(void*)fixture->list;
    } else if (is(name, "null_data")) {
        data = NULL;
    } else if (is(name, "null_out")) {
        out = NULL;
    } else if (is(name, "no_bytes")) {
        length = 0;
    } else if (is(name, "half_the_bytes")) {
        length /= 2;
    } else if (!is(name, "valid")) {
        return UNKNOWN;
    }
    status = fixture->api->display_list_load(ctx, data, length, out);
    TAP_OK((status == PS_OK) == (list != NULL), "a list exactly when the status is PS_OK");
    fixture->api->display_list_release(list);
    return status;
}

/* render_page and render_island take the same things but for their parameters. */
static PsStatus render(const Fixture* fixture, const char* name, int is_island)
{
    LARGER(PsRenderParams) page;
    LARGER(PsIslandParams) island;
    LARGER(PsCallbacks) callbacks;
    LARGER(PsRenderResult) result;
    PsSurfaceDesc target = surface(pixels);
    PsContext* ctx = fixture->ctx;
    const PsDisplayList* list = fixture->list;
    int has_params = 1;
    int has_callbacks = 1;
    int has_target = 1;
    int has_result = 1;

    memset(&page, 0xAB, sizeof page);
    memset(&page.base, 0, sizeof page.base);
    page.base.size = (uint32_t)sizeof page.base;
    page.base.device_transform[0] = 1.0f;
    page.base.device_transform[3] = 1.0f;
    memset(&island, 0xAB, sizeof island);
    memset(&island.base, 0, sizeof island.base);
    island.base.size = (uint32_t)sizeof island.base;
    island.base.layer_command_index = -1;
    island.base.device_transform[0] = 1.0f;
    island.base.device_transform[3] = 1.0f;
    memset(&callbacks, 0xAB, sizeof callbacks);
    memset(&callbacks.base, 0, sizeof callbacks.base);
    callbacks.base.size = (uint32_t)sizeof callbacks.base;
    callbacks.base.get_image = get_image;
    callbacks.base.release_image = release_image;
    callbacks.base.get_glyph_outline = get_glyph_outline;
    memset(&result, 0xAB, sizeof result);
    result.base.size = (uint32_t)sizeof result.base;

    if (is(name, "null_context")) {
        ctx = NULL;
    } else if (is(name, "wrong_kind_context")) {
        ctx = (PsContext*)(void*)fixture->list;
    } else if (is(name, "null_list")) {
        list = NULL;
    } else if (is(name, "wrong_kind_list")) {
        list = (const PsDisplayList*)(const void*)fixture->ctx;
    } else if (is(name, "null_params")) {
        has_params = 0;
    } else if (is(name, "null_callbacks")) {
        has_callbacks = 0;
    } else if (is(name, "null_target")) {
        has_target = 0;
    } else if (is(name, "null_pixels")) {
        target.pixels = NULL;
    } else if (is(name, "stride_short")) {
        target.stride = STRIDE - 1;
    } else if (is(name, "unknown_format")) {
        target.format = 99;
    } else if (is(name, "null_result")) {
        has_result = 0;
    } else if (is_island && is(name, "no_such_layer")) {
        island.base.layer_command_index = INT32_MAX;
    } else if (!is(name, "valid")
               && !(is_island
                        ? set_size(name, "params_", &island.base.size, sizeof island.base, sizeof island)
                        : set_size(name, "params_", &page.base.size, sizeof page.base, sizeof page))
               && !set_size(name, "callbacks_", &callbacks.base.size, sizeof callbacks.base, sizeof callbacks)
               && !set_size(name, "result_", &result.base.size, sizeof result.base, sizeof result)) {
        return UNKNOWN;
    }
    return is_island ? fixture->api->render_island(ctx, list, has_params ? &island.base : NULL,
                                                   has_callbacks ? &callbacks.base : NULL, has_target ? &target : NULL,
                                                   has_result ? &result.base : NULL)
                     : fixture->api->render_page(ctx, list, has_params ? &page.base : NULL,
                                                 has_callbacks ? &callbacks.base : NULL, has_target ? &target : NULL,
                                                 has_result ? &result.base : NULL);
}

static PsStatus resample(const Fixture* fixture, const char* name)
{
    PsImageDesc source;
    PsSurfaceDesc target = surface(pixels);
    PsContext* ctx = fixture->ctx;
    uint32_t filter = 0;
    int has_source = 1;
    int has_target = 1;

    memset(&source, 0, sizeof source);
    source.pixels = other_pixels;
    source.width = SIDE;
    source.height = SIDE;
    source.stride = STRIDE;
    source.format = PS_FORMAT_RGBA8_PREMUL;
    if (is(name, "null_context")) {
        ctx = NULL;
    } else if (is(name, "wrong_kind")) {
        ctx = (PsContext*)(void*)fixture->list;
    } else if (is(name, "null_source")) {
        has_source = 0;
    } else if (is(name, "null_source_pixels")) {
        source.pixels = NULL;
    } else if (is(name, "source_stride_short")) {
        source.stride = STRIDE - 1;
    } else if (is(name, "null_target")) {
        has_target = 0;
    } else if (is(name, "null_target_pixels")) {
        target.pixels = NULL;
    } else if (is(name, "target_stride_short")) {
        target.stride = STRIDE - 1;
    } else if (is(name, "unknown_filter")) {
        filter = 99;
    } else if (!is(name, "valid")) {
        return UNKNOWN;
    }
    return fixture->api->resample(ctx, has_source ? &source : NULL, has_target ? &target : NULL, filter);
}

static PsStatus blur(const Fixture* fixture, const char* name)
{
    PsSurfaceDesc image = surface(pixels);
    PsContext* ctx = fixture->ctx;
    float sigma = 1.5f;
    int has_image = 1;

    if (is(name, "null_context")) {
        ctx = NULL;
    } else if (is(name, "wrong_kind")) {
        ctx = (PsContext*)(void*)fixture->list;
    } else if (is(name, "null_image")) {
        has_image = 0;
    } else if (is(name, "null_pixels")) {
        image.pixels = NULL;
    } else if (is(name, "stride_short")) {
        image.stride = STRIDE - 1;
    } else if (is(name, "negative_sigma")) {
        sigma = -1.0f;
    } else if (is(name, "nan_sigma")) {
        sigma = NAN;
    } else if (is(name, "infinite_sigma")) {
        sigma = INFINITY;
    } else if (!is(name, "valid")) {
        return UNKNOWN;
    }
    return fixture->api->blur(ctx, has_image ? &image : NULL, sigma, 1.5f);
}

/* The functions without a status: they have to return. */
static PsStatus without_status(const Fixture* fixture, const char* function, const char* name)
{
    int is_null = is(name, "null");
    if (!is_null && !is(name, "wrong_kind")) {
        return UNKNOWN;
    }
    if (is(function, "context_destroy")) {
        fixture->api->context_destroy(is_null ? NULL : (PsContext*)(void*)fixture->list);
    } else if (is(function, "display_list_release")) {
        fixture->api->display_list_release(is_null ? NULL : (PsDisplayList*)(void*)fixture->ctx);
    } else if (is(function, "path_sink")) {
        PsPathSink* sink = is_null ? NULL : (PsPathSink*)(void*)fixture->ctx;
        fixture->api->path_sink_move_to(sink, 1.0f, 2.0f);
        fixture->api->path_sink_line_to(sink, 1.0f, 2.0f);
        fixture->api->path_sink_quad_to(sink, 1.0f, 2.0f, 3.0f, 4.0f);
        fixture->api->path_sink_cubic_to(sink, 1.0f, 2.0f, 3.0f, 4.0f, 5.0f, 6.0f);
        fixture->api->path_sink_close(sink);
    } else {
        return UNKNOWN;
    }
    return PS_OK;
}

static PsStatus run(const Fixture* fixture, const Case* item)
{
    if (is(item->function, "context_create")) {
        return context_create(fixture, item->name);
    }
    if (is(item->function, "display_list_load")) {
        return display_list_load(fixture, item->name);
    }
    if (is(item->function, "render_page") || is(item->function, "render_island")) {
        return render(fixture, item->name, is(item->function, "render_island"));
    }
    if (is(item->function, "resample")) {
        return resample(fixture, item->name);
    }
    if (is(item->function, "blur")) {
        return blur(fixture, item->name);
    }
    return without_status(fixture, item->function, item->name);
}

/* Whether the call of a case had the context of the fixture, which then holds the message. */
static int has_context(const Case* item)
{
    return !is(item->function, "context_create") && !is(item->name, "null_context") && !is(item->name, "wrong_kind")
           && !is(item->name, "wrong_kind_context");
}

/* last_error at the capacities 0, 1 and exact, after a call that failed (FR-NAT-023). */
static void check_last_error(const Fixture* fixture)
{
    char buffer[512];
    char again[512];
    size_t length;

    (void)fixture->api->blur(fixture->ctx, NULL, 1.0f, 1.0f);
    length = fixture->api->last_error(fixture->ctx, NULL, 0);
    TAP_OK(length > 0 && length < sizeof buffer, "capacity 0 gives the length");
    if (length >= sizeof buffer) {
        return;
    }
    memset(buffer, 'x', sizeof buffer);
    TAP_EQ_INT(fixture->api->last_error(fixture->ctx, buffer, 1), length, "capacity 1 gives the length");
    TAP_OK(buffer[0] == '\0' && buffer[1] == 'x', "capacity 1 holds the terminator only");
    memset(buffer, 'x', sizeof buffer);
    TAP_EQ_INT(fixture->api->last_error(fixture->ctx, buffer, length + 1), length, "the exact capacity gives the length");
    TAP_OK(strlen(buffer) == length && buffer[length + 1] == 'x', "the exact capacity holds the whole message");
    memset(again, 'x', sizeof again);
    TAP_EQ_INT(fixture->api->last_error(fixture->ctx, again, length), length, "one byte less gives the length");
    TAP_OK(strlen(again) < length && strncmp(again, buffer, strlen(again)) == 0, "one byte less cuts the message");
}

/* Every version from (0, 0) to (2, 2) (FR-NAT-020). */
static void check_versions(void)
{
    uint16_t major;
    uint16_t minor;
    for (major = 0; major <= 2; major++) {
        for (minor = 0; minor <= 2; minor++) {
            const PsApi* api = NULL;
            int is_offered = major == PS_ABI_MAJOR && minor <= PS_ABI_MINOR;
            char text[64];
            (void)snprintf(text, sizeof text, "ps_get_api(%d, %d)", (int)major, (int)minor);
            TAP_EQ_INT(ps_get_api(major, minor, &api), is_offered ? PS_OK : PS_ERR_ABI_MISMATCH, text);
            TAP_OK((api != NULL) == is_offered, "a table exactly when the version is offered");
        }
    }
    TAP_EQ_INT(ps_get_api(PS_ABI_MAJOR, 0, NULL), PS_ERR_INVALID_ARGUMENT, "ps_get_api with a null out");
}

/* Runs everything with a valid display list and returns the number of failed checks. */
int ps_conformance_run(const uint8_t* data, size_t length)
{
    Fixture fixture;
    PsContextOptions options;
    size_t i;

    check_versions();
    memset(&fixture, 0, sizeof fixture);
    memset(&options, 0, sizeof options);
    options.size = (uint32_t)sizeof options;
    fixture.data = data;
    fixture.length = length;
    if (ps_get_api(PS_ABI_MAJOR, PS_ABI_MINOR, &fixture.api) != PS_OK
        || fixture.api->context_create(&options, &fixture.ctx) != PS_OK
        || fixture.api->display_list_load(fixture.ctx, data, length, &fixture.list) != PS_OK) {
        TAP_OK(0, "the fixture");
        return tap_finish();
    }
    for (i = 0; i < sizeof CASES / sizeof CASES[0]; i++) {
        const Case* item = &CASES[i];
        PsStatus status = run(&fixture, item);
        char text[128];
        (void)snprintf(text, sizeof text, "%s: %s", item->function, item->name);
        TAP_EQ_INT(status, item->status, text);
        if (status < 0) {
            TAP_OK(fixture.api->last_error(has_context(item) ? fixture.ctx : NULL, NULL, 0) > 0, "the error has a message");
        }
    }
    check_last_error(&fixture);
    /* The cases with a handle of the wrong kind left both alive. */
    TAP_EQ_INT(fixture.api->blur(fixture.ctx, NULL, 1.0f, 1.0f), PS_ERR_INVALID_ARGUMENT, "the context is still one");
    TAP_EQ_INT(blur(&fixture, "valid"), PS_OK, "the context still works");
    TAP_EQ_INT(render(&fixture, "valid", 0), PS_OK, "the display list still draws");
    fixture.api->display_list_release(fixture.list);
    fixture.api->context_destroy(fixture.ctx);
    return tap_finish();
}
