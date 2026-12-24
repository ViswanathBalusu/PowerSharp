/*
 * C harness of the ABI conformance tests (TR-NAT-001, TR-NAT-002; story S26.01). MIT licensed.
 *
 * It includes only native/include/powersharp_render.h, negotiates the ABI through ps_get_api, creates and destroys a
 * context, and prints one TAP line per check. It returns the number of failed checks: 0 means every check passed.
 *
 * Two ways to run it:
 *   - inside `cargo test -p ps-abi-tests`: build.rs compiles this file with the platform C compiler, defining
 *     PS_STATIC (the Rust test binary links the library statically) and PS_HARNESS_NO_MAIN (the Rust test calls
 *     ps_harness_run and asserts that it returns 0);
 *   - by hand against the dynamic library, for example with MSVC:
 *         cl /std:c11 /W4 /WX /I native\include /I <layouts> native\tests\c-harness\harness.c powersharp_render.dll.lib
 *     or with gcc and clang:
 *         cc -std=c11 -Wall -Wextra -Werror -I native/include -I <layouts> native/tests/c-harness/harness.c -L<dir> -lpowersharp_render
 *     where <layouts> is the folder with layout_baseline.h: OUT_DIR of ps-abi-tests, below target/<profile>/build.
 *     The process exit code is the number of failed checks.
 *
 * The layout assertions of layout_checks.h are compile-time checks: a header that disagrees with the baselines does not
 * compile. The checks below assume only what ABI 1.0 promises, so later stories (which make render_page and the other
 * entries do real work) must not need to change them; checks on rendering belong in the later conformance stories.
 */
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "layout_checks.h"
#include "tap.h"

/* The sentinel that `out` must still hold after a refused ps_get_api call. */
#define SENTINEL_TABLE ((const PsApi*)(uintptr_t)0x1000u)

static void check_header_constants(void)
{
    TAP_EQ_INT(PS_ABI_MAJOR, 1, "PS_ABI_MAJOR is 1");
    TAP_EQ_INT(PS_ABI_MINOR, 0, "PS_ABI_MINOR is 0");
    TAP_EQ_INT(PS_OK, 0, "PS_OK is 0");
    TAP_EQ_INT(PS_ERR_INVALID_ARGUMENT, -1, "PS_ERR_INVALID_ARGUMENT is -1");
    TAP_EQ_INT(PS_ERR_ABI_MISMATCH, -2, "PS_ERR_ABI_MISMATCH is -2");
    TAP_EQ_INT(PS_ERR_DECODE, -3, "PS_ERR_DECODE is -3");
    TAP_EQ_INT(PS_ERR_UNSUPPORTED_VERSION, -4, "PS_ERR_UNSUPPORTED_VERSION is -4");
    TAP_EQ_INT(PS_ERR_LIMIT, -5, "PS_ERR_LIMIT is -5");
    TAP_EQ_INT(PS_ERR_OUT_OF_MEMORY, -6, "PS_ERR_OUT_OF_MEMORY is -6");
    TAP_EQ_INT(PS_ERR_CANCELLED, -7, "PS_ERR_CANCELLED is -7");
    TAP_EQ_INT(PS_ERR_CALLBACK, -8, "PS_ERR_CALLBACK is -8");
    TAP_EQ_INT(PS_ERR_UNSUPPORTED, -9, "PS_ERR_UNSUPPORTED is -9");
    TAP_EQ_INT(PS_ERR_INTERNAL, -10, "PS_ERR_INTERNAL is -10");
    TAP_EQ_INT(PS_FORMAT_RGBA8_PREMUL, 1, "PS_FORMAT_RGBA8_PREMUL is 1");
}

/* Version negotiation (FR-NAT-020): (1, 0) succeeds; anything else is refused and leaves `out` unchanged. */
static const PsApi* check_negotiation(void)
{
    const PsApi* api = SENTINEL_TABLE;
    PsStatus status = ps_get_api(PS_ABI_MAJOR, PS_ABI_MINOR, &api);
    TAP_EQ_INT(status, PS_OK, "ps_get_api(1, 0) returns PS_OK");
    TAP_OK(api != NULL && api != SENTINEL_TABLE, "ps_get_api(1, 0) writes the table pointer");

    {
        const PsApi* out = SENTINEL_TABLE;
        status = ps_get_api(0, 0, &out);
        TAP_EQ_INT(status, PS_ERR_ABI_MISMATCH, "major 0 is PS_ERR_ABI_MISMATCH");
        TAP_OK(out == SENTINEL_TABLE, "major 0 leaves out unchanged");
    }
    {
        const PsApi* out = SENTINEL_TABLE;
        status = ps_get_api(PS_ABI_MAJOR + 1, 0, &out);
        TAP_EQ_INT(status, PS_ERR_ABI_MISMATCH, "major 2 is PS_ERR_ABI_MISMATCH");
        TAP_OK(out == SENTINEL_TABLE, "major 2 leaves out unchanged");
    }
    {
        const PsApi* out = SENTINEL_TABLE;
        status = ps_get_api(PS_ABI_MAJOR, PS_ABI_MINOR + 1, &out);
        TAP_EQ_INT(status, PS_ERR_ABI_MISMATCH, "a minimum minor above the library's is PS_ERR_ABI_MISMATCH");
        TAP_OK(out == SENTINEL_TABLE, "a minimum minor above the library's leaves out unchanged");
    }
    status = ps_get_api(PS_ABI_MAJOR, PS_ABI_MINOR, NULL);
    TAP_EQ_INT(status, PS_ERR_INVALID_ARGUMENT, "a null out is PS_ERR_INVALID_ARGUMENT");
    return api;
}

/* The table describes itself and every entry of ABI 1.0 is present (FR-NAT-021). */
static void check_table(const PsApi* api)
{
    char expected[64];
    const char* version;

    TAP_EQ_INT(api->size, sizeof(PsApi), "table size is sizeof(PsApi)");
    TAP_EQ_INT(api->abi_major, PS_ABI_MAJOR, "table abi_major matches the header");
    TAP_EQ_INT(api->abi_minor, PS_ABI_MINOR, "table abi_minor matches the header");
    TAP_OK(api->display_list_major >= 1, "table reports a display-list major version");

    TAP_OK(api->version != NULL, "version is present");
    TAP_OK(api->cpu_features != NULL, "cpu_features is present");
    TAP_OK(api->context_create != NULL, "context_create is present");
    TAP_OK(api->context_destroy != NULL, "context_destroy is present");
    TAP_OK(api->display_list_load != NULL, "display_list_load is present");
    TAP_OK(api->display_list_release != NULL, "display_list_release is present");
    TAP_OK(api->render_page != NULL, "render_page is present");
    TAP_OK(api->render_island != NULL, "render_island is present");
    TAP_OK(api->resample != NULL, "resample is present");
    TAP_OK(api->blur != NULL, "blur is present");
    TAP_OK(api->last_error != NULL, "last_error is present");
    TAP_OK(api->path_sink_move_to != NULL, "path_sink_move_to is present");
    TAP_OK(api->path_sink_line_to != NULL, "path_sink_line_to is present");
    TAP_OK(api->path_sink_quad_to != NULL, "path_sink_quad_to is present");
    TAP_OK(api->path_sink_cubic_to != NULL, "path_sink_cubic_to is present");
    TAP_OK(api->path_sink_close != NULL, "path_sink_close is present");

    version = api->version();
    TAP_OK(version != NULL, "version() returns a string");
    (void)snprintf(expected, sizeof expected, "+abi.%d.%d", PS_ABI_MAJOR, PS_ABI_MINOR);
    TAP_OK(version != NULL && strstr(version, expected) != NULL, "version() names the ABI version");
    if (version != NULL) {
        tap_diag(version);
    }

    /* Whatever the CPU offers, only bits of the header can be set. */
    {
        const uint64_t known = PS_CPU_SSE2 | PS_CPU_SSE41 | PS_CPU_AVX2 | PS_CPU_AVX512 | PS_CPU_NEON | PS_CPU_SIMD128;
        TAP_OK((api->cpu_features() & ~known) == 0, "cpu_features sets only declared bits");
    }
}

/* Context lifecycle and last_error (FR-NAT-021, FR-NAT-023, FR-NAT-024). */
static void check_context(const PsApi* api)
{
    PsContextOptions options;
    PsContext* ctx = NULL;
    PsStatus status;
    char buffer[64];
    size_t length;

    memset(&options, 0, sizeof options);
    options.size = (uint32_t)sizeof(PsContextOptions);
    options.max_threads = 1;

    status = api->context_create(&options, &ctx);
    TAP_EQ_INT(status, PS_OK, "context_create with valid options returns PS_OK");
    TAP_OK(ctx != NULL, "context_create returns a context");

    /* last_error: a fresh context holds no message; the length query writes nothing. */
    length = api->last_error(ctx, NULL, 0);
    TAP_EQ_INT(length, 0, "a fresh context has an empty error message");
    memset(buffer, 'x', sizeof buffer);
    length = api->last_error(ctx, buffer, sizeof buffer);
    TAP_EQ_INT(length, 0, "last_error on a fresh context returns length 0");
    TAP_EQ_INT(buffer[0], 0, "last_error writes the NUL terminator");

    /* A failure with a live context stores a message that last_error returns. */
    status = api->resample(ctx, NULL, NULL, 0);
    TAP_OK(status < 0, "resample with null arguments fails");
    length = api->last_error(ctx, buffer, sizeof buffer);
    TAP_OK(length > 0, "a failure stores a message");
    TAP_EQ_INT(strlen(buffer), length < sizeof buffer ? length : sizeof buffer - 1,
               "last_error copies the message and a NUL");

    /* A zero capacity writes nothing and still reports the length. */
    memset(buffer, 'x', sizeof buffer);
    TAP_EQ_INT(api->last_error(ctx, buffer, 0), length, "capacity 0 reports the length");
    TAP_EQ_INT(buffer[0], 'x', "capacity 0 writes nothing");

    api->context_destroy(ctx);
    api->context_destroy(NULL);
    api->display_list_release(NULL);
    TAP_OK(1, "context_destroy(NULL) and display_list_release(NULL) are accepted");

    /* Invalid arguments of context_create (FR-NAT-021, FR-NAT-024). */
    ctx = (PsContext*)(uintptr_t)0x1000u;
    status = api->context_create(NULL, &ctx);
    TAP_EQ_INT(status, PS_ERR_INVALID_ARGUMENT, "context_create(NULL options) is PS_ERR_INVALID_ARGUMENT");
    TAP_OK(ctx == NULL, "context_create clears out on failure");
    status = api->context_create(&options, NULL);
    TAP_EQ_INT(status, PS_ERR_INVALID_ARGUMENT, "context_create(NULL out) is PS_ERR_INVALID_ARGUMENT");

    options.size = (uint32_t)sizeof(PsContextOptions) - 1u;
    ctx = NULL;
    status = api->context_create(&options, &ctx);
    TAP_EQ_INT(status, PS_ERR_INVALID_ARGUMENT, "options smaller than the 1.0 struct are rejected");
    TAP_OK(ctx == NULL, "a rejected context_create returns no context");

    /* A larger struct is accepted and only the 1.0 fields are read (FR-NAT-021). */
    {
        struct {
            PsContextOptions base;
            uint8_t trailing[64];
        } larger;

        memset(&larger, 0xAB, sizeof larger);
        memset(&larger.base, 0, sizeof larger.base);
        larger.base.size = (uint32_t)sizeof larger;
        larger.base.max_threads = 1;
        ctx = NULL;
        status = api->context_create(&larger.base, &ctx);
        TAP_EQ_INT(status, PS_OK, "options larger than the 1.0 struct are accepted");
        TAP_OK(ctx != NULL, "a larger options struct returns a context");
        api->context_destroy(ctx);
    }

    /* last_error without a context always has text (FR-NAT-023). */
    length = api->last_error(NULL, buffer, sizeof buffer);
    TAP_EQ_STR(buffer, "no context", "last_error(NULL) reports \"no context\"");
    TAP_EQ_INT(length, 10, "last_error(NULL) returns the length of \"no context\"");
}

/* Runs every check and returns the number of failures. The tests of the Rust crate call this when the harness is linked. */
int ps_harness_run(void)
{
    const PsApi* api;

    check_header_constants();
    api = check_negotiation();
    if (api == NULL || api == SENTINEL_TABLE) {
        TAP_OK(0, "no table to continue with");
        return tap_finish();
    }
    check_table(api);
    check_context(api);
    return tap_finish();
}

#ifndef PS_HARNESS_NO_MAIN
int main(void)
{
    return ps_harness_run();
}
#endif
