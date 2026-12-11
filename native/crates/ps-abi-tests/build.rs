//! Build script of the ABI conformance tests (T26.01.05, TR-NAT-001, TR-NAT-002).
//!
//! It compiles two files of `native/tests/c-harness/` with the platform C and C++ compiler (gcc on linux-x64, clang on
//! osx-arm64, MSVC on win-x64) through the build-only `cc` crate, which `native/DEPENDENCIES.md` records (decision D-151):
//!
//! - `harness.c` becomes the static library `ps_c_harness`. It is compiled as C11 with `PS_STATIC` (the Rust test binary
//!   links the library statically, so the header must not use `dllimport`) and `PS_HARNESS_NO_MAIN` (the Rust test calls
//!   `ps_harness_run` and asserts that it returns 0). `cc` adds the search path of the archive for every target of this
//!   crate; `tests/c_harness.rs` links it with a `#[link]` attribute, because cargo passes the `-l` flag of a build script
//!   only to the library target, which that test does not use.
//! - `header_check.cpp` becomes `ps_header_check`. It is compiled as C++17 and never called: a header that is not valid
//!   C++17 or that disagrees with the layout baselines fails the build.
//!
//! Warnings are errors for both files: `-Wall -Wextra -Werror` for gcc and clang, `/W4 /WX` for MSVC, as the Done-when of
//! T26.01.05 asks. The flags are the ones that `cc` adds for `warnings(true)`, `extra_warnings(true)` and
//! `warnings_into_errors(true)`. A compile failure fails `cargo build` of this crate, with the compiler's output.

use std::path::Path;

fn main() {
    println!("cargo::rerun-if-changed=build.rs");
    println!("cargo::rerun-if-changed=../../tests/c-harness");
    println!("cargo::rerun-if-changed=../../include/powersharp_render.h");

    let harness = Path::new("../../tests/c-harness");
    let include = Path::new("../../include");

    let mut c = cc::Build::new();
    c.file(harness.join("harness.c"))
        .include(include)
        .include(harness)
        .define("PS_STATIC", None)
        .define("PS_HARNESS_NO_MAIN", None)
        .warnings(true)
        .extra_warnings(true)
        .warnings_into_errors(true)
        .std("c11");
    c.compile("ps_c_harness");

    let mut cpp = cc::Build::new();
    cpp.cpp(true)
        .file(harness.join("header_check.cpp"))
        .include(include)
        .include(harness)
        .define("PS_STATIC", None)
        .warnings(true)
        .extra_warnings(true)
        .warnings_into_errors(true)
        // The object is only compiled: it references nothing from the C++ standard library, so the test binary must not
        // link one (cc would otherwise add `libstdc++` or `libc++` for a C++ build).
        .cpp_link_stdlib(None::<&str>)
        .std("c++17");
    cpp.compile("ps_header_check");
}
