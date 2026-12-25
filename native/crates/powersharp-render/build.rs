//! Build script of the library: gives it a name without the path of the build on Apple systems.
//!
//! The linker of Apple writes the path of the output into a dynamic library as its install name (`LC_ID_DYLIB`). Two builds at
//! different paths would then differ (FR-PLT-033), and the shipped library would hold a path of the build machine. A flag in
//! `.cargo/config.toml` would reach every program of the workspace, and the linker takes this one for libraries only.

#[expect(
    clippy::disallowed_methods,
    reason = "a build script learns the target from its environment"
)]
fn main() {
    println!("cargo::rerun-if-changed=build.rs");
    if std::env::var("CARGO_CFG_TARGET_VENDOR").as_deref() == Ok("apple") {
        println!(
            "cargo::rustc-cdylib-link-arg=-Wl,-install_name,@rpath/libpowersharp_render.dylib"
        );
    }
}
