/*
 * Minimal TAP (Test Anything Protocol, version 13) output for the C harness of the ABI tests (TR-NAT-001).
 * MIT licensed.
 *
 * Usage: call TAP_OK / TAP_EQ_INT / TAP_EQ_STR for each check, then `return tap_finish();` which prints the plan line and
 * returns the number of failed checks. State is per translation unit (static), so include this header from one .c file.
 * Everything is `static inline` so that no compiler warns about an unused helper.
 */
#ifndef POWERSHARP_TAP_H
#define POWERSHARP_TAP_H

#include <stdio.h>
#include <string.h>

static int tap_total = 0;
static int tap_failed = 0;

/* A comment line ("# text") that TAP consumers show but do not count. */
static inline void tap_diag(const char* text)
{
    printf("# %s\n", text);
}

/* One check: "ok N - description" or "not ok N - description" followed by the source position of a failure. */
static inline void tap_ok(int condition, const char* description, const char* file, int line)
{
    tap_total += 1;
    if (condition) {
        printf("ok %d - %s\n", tap_total, description);
    } else {
        tap_failed += 1;
        printf("not ok %d - %s\n", tap_total, description);
        printf("# at %s:%d\n", file, line);
    }
    fflush(stdout);
}

/* A check that two integers are equal; a failure prints both values. */
static inline void tap_eq_int(long long actual, long long expected, const char* description, const char* file, int line)
{
    tap_ok(actual == expected, description, file, line);
    if (actual != expected) {
        printf("# got %lld, expected %lld\n", actual, expected);
        fflush(stdout);
    }
}

/* A check that two strings are equal; a failure prints both values. NULL compares equal only to NULL. */
static inline void tap_eq_str(const char* actual, const char* expected, const char* description, const char* file,
                              int line)
{
    int equal = (actual == NULL || expected == NULL) ? (actual == expected) : (strcmp(actual, expected) == 0);
    tap_ok(equal, description, file, line);
    if (!equal) {
        printf("# got \"%s\", expected \"%s\"\n", actual == NULL ? "(null)" : actual,
               expected == NULL ? "(null)" : expected);
        fflush(stdout);
    }
}

/* Prints the plan ("1..N") and returns the number of failed checks, which the harness returns as its exit code. */
static inline int tap_finish(void)
{
    printf("1..%d\n", tap_total);
    fflush(stdout);
    return tap_failed;
}

#define TAP_OK(condition, description) tap_ok((condition) ? 1 : 0, (description), __FILE__, __LINE__)
#define TAP_EQ_INT(actual, expected, description) \
    tap_eq_int((long long)(actual), (long long)(expected), (description), __FILE__, __LINE__)
#define TAP_EQ_STR(actual, expected, description) tap_eq_str((actual), (expected), (description), __FILE__, __LINE__)

#endif /* POWERSHARP_TAP_H */
