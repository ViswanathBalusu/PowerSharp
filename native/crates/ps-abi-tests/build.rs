//! Build script of the ABI conformance tests (T26.01.05, TR-NAT-001, TR-NAT-002).
//!
//! # Status: pending approval of the `cc` build dependency
//!
//! The task asks this script to compile the C harness (`native/tests/c-harness/harness.c`) and the C++ header check
//! (`header_check.cpp`) with the platform C compiler through the build-only `cc` crate. A new crate needs an approved entry
//! in `native/DEPENDENCIES.md` first, and the entry for `cc` is still "pending approval". Until it is approved this script
//! only declares the `ps_c_harness` cfg that `tests/c_harness.rs` uses, and never sets it, so the C harness test is an
//! ignored placeholder and the crate builds with no dependency beyond `powersharp-render`.
//!
//! # What to do once `cc` is approved
//!
//! 1. Add `[build-dependencies] cc = "<pinned version>"` to `Cargo.toml`, record the approver in `DEPENDENCIES.md` and let
//!    `Cargo.lock` take the new entry (`cargo deny check` and `cargo about generate` must stay green).
//! 2. Replace `main` below by the drop-in version in the block comment: it compiles the two files, defines `PS_STATIC`
//!    (the Rust test binary links the library statically, so the header must not use `dllimport`) and
//!    `PS_HARNESS_NO_MAIN` (the Rust test calls `ps_harness_run`), turns on the warnings that the Done-when of T26.01.05
//!    names (`-Wall -Wextra -Werror` for gcc and clang, `/W4 /WX` for MSVC), and sets the cfg.
//! 3. Remove the `#[ignore]` placeholder branch of `tests/c_harness.rs` (the `cfg(not(ps_c_harness))` half).
//!
//! ```ignore
//! fn main() {
//!     println!("cargo::rerun-if-changed=build.rs");
//!     println!("cargo::rerun-if-changed=../../tests/c-harness");
//!     println!("cargo::rerun-if-changed=../../include/powersharp_render.h");
//!     println!("cargo::rustc-check-cfg=cfg(ps_c_harness)");
//!
//!     let harness = std::path::Path::new("../../tests/c-harness");
//!     let include = std::path::Path::new("../../include");
//!
//!     let mut c = cc::Build::new();
//!     c.file(harness.join("harness.c"))
//!         .include(include)
//!         .include(harness)
//!         .define("PS_STATIC", None)
//!         .define("PS_HARNESS_NO_MAIN", None)
//!         .warnings(false) // set the flags below explicitly instead of cc's defaults
//!         .std("c11");
//!     let tool = c.get_compiler();
//!     if tool.is_like_msvc() {
//!         c.flag("/W4").flag("/WX");
//!     } else {
//!         c.flag("-Wall").flag("-Wextra").flag("-Werror");
//!     }
//!     c.compile("ps_c_harness");
//!
//!     let mut cpp = cc::Build::new();
//!     cpp.cpp(true)
//!         .file(harness.join("header_check.cpp"))
//!         .include(include)
//!         .include(harness)
//!         .std("c++17");
//!     if cpp.get_compiler().is_like_msvc() {
//!         cpp.flag("/W4").flag("/WX");
//!     } else {
//!         cpp.flag("-Wall").flag("-Wextra").flag("-Werror");
//!     }
//!     cpp.compile("ps_header_check");
//!
//!     println!("cargo::rustc-cfg=ps_c_harness");
//! }
//! ```

fn main() {
    println!("cargo::rerun-if-changed=build.rs");
    // `ps_c_harness` is set only when the harness is compiled and linked (after the `cc` approval); see the module comment.
    println!("cargo::rustc-check-cfg=cfg(ps_c_harness)");
}
