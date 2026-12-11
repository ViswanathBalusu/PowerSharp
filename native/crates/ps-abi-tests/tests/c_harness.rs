//! Runs the C harness (`native/tests/c-harness/harness.c`) against the statically linked library (T26.01.05, TR-NAT-001).
//!
//! The harness is compiled by `build.rs` with the platform C compiler (gcc on linux-x64, clang on osx-arm64, MSVC on
//! win-x64) through the build-only `cc` crate. That crate is still pending approval (`native/DEPENDENCIES.md`), so
//! `build.rs` does not compile the harness yet and does not set the `ps_c_harness` cfg. Until then this file holds an
//! ignored placeholder that fails with an explanation when someone runs it with `--ignored`. After the approval,
//! `build.rs` sets the cfg and the first module below is the test; delete the placeholder module then.
//!
//! The harness returns the number of failed TAP checks from `ps_harness_run`, and the test asserts it is 0. The TAP lines
//! go to the test's standard output (`cargo test -- --nocapture` shows them).

#[cfg(ps_c_harness)]
mod linked {
    use core::ffi::c_int;

    use powersharp_render::ps_get_api;

    // SAFETY: `ps_harness_run` is defined in harness.c, compiled by build.rs with PS_HARNESS_NO_MAIN; it takes no
    // arguments and returns the failure count as a C `int`.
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
}

#[cfg(not(ps_c_harness))]
mod pending {
    #[test]
    #[ignore = "needs the cc build dependency (pending approval)"]
    fn the_c_harness_reports_no_failed_checks() {
        panic!(
            "the C harness is not compiled: the build-only `cc` crate is not approved yet (native/DEPENDENCIES.md, \
             crates/ps-abi-tests/build.rs); until then compile native/tests/c-harness/harness.c by hand as its header says"
        );
    }
}
