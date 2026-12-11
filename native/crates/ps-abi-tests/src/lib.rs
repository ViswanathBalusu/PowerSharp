//! C ABI conformance tests: Rust tests plus a C harness (spec 26 section 3.1, TR-NAT-001, TR-NAT-002).
//!
//! This crate is test-only and is never shipped. T26.01.05 adds `build.rs`, the C harness and the layout baselines.
//! It does not depend on `powersharp-render` yet: that crate has no `rlib` target until T26.01.02.
