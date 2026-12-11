//! Runs the C harness (`native/tests/c-harness/harness.c`) against the statically linked library (T26.01.05, TR-NAT-001).
//!
//! `build.rs` compiles the harness with the platform C compiler (gcc on linux-x64, clang on osx-arm64, MSVC on win-x64)
//! through the build-only `cc` crate, with warnings as errors; the test binary links the static library `ps_c_harness` next
//! to the rlib of `powersharp-render`.
//!
//! The harness returns the number of failed TAP checks from `ps_harness_run`, and the test asserts it is 0. The TAP lines
//! go to the test's standard output (`cargo test -- --nocapture` shows them).

use core::ffi::c_int;

use powersharp_render::ps_get_api;

// SAFETY: `ps_harness_run` is defined in harness.c, compiled by build.rs with PS_HARNESS_NO_MAIN; it takes no
// arguments and returns the failure count as a C `int`. The archive is the one that build.rs compiled; cargo passes its
// search path to this test, but passes `-l` only to the library target, so the link kind is stated here.
#[link(name = "ps_c_harness", kind = "static")]
unsafe extern "C" {
    fn ps_harness_run() -> c_int;
}

#[test]
fn the_c_harness_reports_no_failed_checks() {
    // The static library is linked into the test binary only when something references its objects: keep
    // `ps_get_api` alive, because the C harness calls it through the platform linker, not through Rust.
    assert!(!std::hint::black_box(ps_get_api as *const ()).is_null());

    // SAFETY: the harness is single-threaded, keeps its state in statics of its own translation unit and is called
    // once, from this test only.
    let failures = unsafe { ps_harness_run() };
    assert_eq!(
        failures, 0,
        "the C harness reported {failures} failed check(s); run with --nocapture for the TAP output"
    );
}
