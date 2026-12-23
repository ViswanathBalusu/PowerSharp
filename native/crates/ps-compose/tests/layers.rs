//! Layers (T26.09.01, FR-NAT-068): the pages of `layers.txt`, with nested groups that are isolated or not, under opacities, blend
//! modes, operators, clips and bounds, have the pixels of the managed rasterizer.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "page/fixture.rs"]
mod fixture;
#[path = "../../ps-geom/tests/support/mod.rs"]
mod kernels;
mod page;

use fixture::check;

#[test]
fn nested_groups_have_the_managed_pixels() {
    assert_eq!(check("layers.txt", "layer."), 32);
}

/// `page::draw` also checks that all memory is given back.
#[test]
fn a_layer_outside_the_page_changes_nothing_and_leaves_the_state_as_it_was() {
    assert_eq!(check("layers.txt", "empty."), 3);
}
