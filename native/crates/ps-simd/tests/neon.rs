//! Every NEON kernel gives the bytes of the scalar one (T26.11.04, FR-NAT-151).
#![cfg(all(target_arch = "aarch64", target_endian = "little"))]
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]

mod support;

use ps_simd::Level;

#[test]
fn compositing() {
    support::compositing(Level::Neon);
}

#[test]
fn the_shortest_slice_ends_a_row() {
    support::the_shortest_slice_ends_a_row(Level::Neon);
}

#[test]
fn every_product_of_two_bytes() {
    support::every_product_of_two_bytes(Level::Neon);
}

#[test]
fn linear_gradients() {
    support::linear_gradients(Level::Neon);
}

#[test]
fn sampling() {
    support::sampling(Level::Neon);
}

#[test]
fn every_phase_at_the_extremes_of_the_texels() {
    support::every_phase_at_the_extremes_of_the_texels(Level::Neon);
}

#[test]
fn weighted_sums() {
    support::weighted_sums(Level::Neon);
}

#[test]
fn means() {
    support::means(Level::Neon);
}

#[test]
fn the_largest_boxes() {
    support::the_largest_boxes(Level::Neon);
}

#[test]
fn blending() {
    support::blending(Level::Neon);
}

#[test]
fn every_place_and_length() {
    support::every_place_and_length(Level::Neon);
}
