//! C ABI conformance tests: Rust tests plus a C harness (spec 26 section 3.1, TR-NAT-001, TR-NAT-002).
//!
//! This crate is test-only and is never shipped. T26.01.05 adds `build.rs`, the C harness and the layout baselines.
//! It links the `rlib` target of `powersharp-render` (added by T26.01.02), so that the Rust tests call the same code
//! that `ps_get_api` exposes.

// Edge of the crate graph; T26.01.05 replaces this line with the layout checks that use the ABI types.
use powersharp_render as _;
