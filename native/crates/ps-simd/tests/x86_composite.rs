//! Every compositing and mask kernel for SSE4.1 and AVX2 gives the bytes of the scalar one (T26.11.02, FR-NAT-151), for each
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
fn compositing() {
    on_x86(support::compositing);
}

#[test]
fn the_shortest_slice_ends_a_row() {
    on_x86(support::the_shortest_slice_ends_a_row);
}

#[test]
fn every_product_of_two_bytes() {
    on_x86(support::every_product_of_two_bytes);
}

#[test]
fn every_place_and_length() {
    on_x86(support::every_place_and_length);
}
