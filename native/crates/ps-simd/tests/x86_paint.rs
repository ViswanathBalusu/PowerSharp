//! Every gradient, sampling, blend and blur kernel for SSE4.1 and AVX2 gives the bytes of the scalar one (T26.11.03, FR-NAT-151), for each
//! level that the CPU has.
#![cfg(target_arch = "x86_64")]
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]
#![allow(dead_code, reason = "the other test file uses the rest")]

mod support;

use support::on_x86;

#[test]
fn linear_gradients() {
    on_x86(support::linear_gradients);
}

#[test]
fn sampling() {
    on_x86(support::sampling);
}

#[test]
fn every_phase_at_the_extremes_of_the_texels() {
    on_x86(support::every_phase_at_the_extremes_of_the_texels);
}

#[test]
fn weighted_sums() {
    on_x86(support::weighted_sums);
}

#[test]
fn means() {
    on_x86(support::means);
}

#[test]
fn the_largest_boxes() {
    on_x86(support::the_largest_boxes);
}

#[test]
fn blending() {
    on_x86(support::blending);
}
