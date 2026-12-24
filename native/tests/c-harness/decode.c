/*
 * Loads display-list files through display_list_load (T26.17.03, TR-NAT-003, SR-NAT-005). MIT licensed.
 *
 * ps-abi-tests/tests/decode_files.rs passes the path of each golden and each malformed file with its expected status. By hand,
 * link the file with PS_DECODE_MAIN and call it with pairs of a path and a status number.
 */
#ifndef _CRT_SECURE_NO_WARNINGS
#define _CRT_SECURE_NO_WARNINGS /* fopen is standard C */
#endif
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "powersharp_render.h"

/* What is returned for a file that cannot be read: no status of the library. */
#define PS_DECODE_NO_FILE 1000

PsStatus ps_decode_file(const char* path);

static uint8_t* read_file(const char* path, size_t* length)
{
    uint8_t* bytes = NULL;
    long size;
    FILE* file = fopen(path, "rb");
    *length = 0;
    if (file == NULL) {
        return NULL;
    }
    if (fseek(file, 0, SEEK_END) == 0 && (size = ftell(file)) >= 0 && fseek(file, 0, SEEK_SET) == 0) {
        /* One byte more, so that an empty file has an address too. */
        bytes = (uint8_t*)malloc((size_t)size + 1);
        if (bytes != NULL) {
            *length = fread(bytes, 1, (size_t)size, file);
            if (*length != (size_t)size) {
                free(bytes);
                bytes = NULL;
            }
        }
    }
    (void)fclose(file);
    return bytes;
}

/* The status of display_list_load for a file, with the default limits. */
PsStatus ps_decode_file(const char* path)
{
    const PsApi* api = NULL;
    PsContextOptions options;
    PsContext* ctx = NULL;
    PsDisplayList* list = NULL;
    size_t length;
    PsStatus status;
    uint8_t* bytes = read_file(path, &length);

    if (bytes == NULL) {
        return PS_DECODE_NO_FILE;
    }
    memset(&options, 0, sizeof options);
    options.size = (uint32_t)sizeof options;
    status = ps_get_api(PS_ABI_MAJOR, PS_ABI_MINOR, &api);
    if (status == PS_OK) {
        status = api->context_create(&options, &ctx);
    }
    if (status == PS_OK) {
        status = api->display_list_load(ctx, bytes, length, &list);
        /* The library keeps none of the bytes (FR-NAT-025). */
        memset(bytes, 0xFF, length);
        api->display_list_release(list);
        api->context_destroy(ctx);
    }
    free(bytes);
    return status;
}

#ifdef PS_DECODE_MAIN
int main(int count, char** arguments)
{
    int failed = 0;
    int i;
    for (i = 1; i + 1 < count; i += 2) {
        PsStatus expected = (PsStatus)strtol(arguments[i + 1], NULL, 10);
        PsStatus status = ps_decode_file(arguments[i]);
        if (status != expected) {
            printf("%s: %d and not %d\n", arguments[i], (int)status, (int)expected);
            failed++;
        }
    }
    return failed;
}
#endif
