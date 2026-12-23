//! Shadows, reflections, fill overlays and stacks of effects (T26.09.05, FR-NAT-070): the `stack` pages of `effects.txt` have the
//! pixels of the managed rasterizer.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "page/fixture.rs"]
mod fixture;
#[path = "../../ps-geom/tests/support/mod.rs"]
mod kernels;
mod page;

use fixture::check;

#[test]
fn shadows_have_the_managed_pixels() {
    assert_eq!(check("effects.txt", "stack.outer"), 7);
    assert_eq!(check("effects.txt", "stack.inner"), 7);
}

#[test]
fn reflections_have_the_managed_pixels() {
    assert_eq!(check("effects.txt", "stack.mirror"), 7);
}

#[test]
fn effects_with_extreme_parameters_have_the_managed_pixels() {
    assert_eq!(check("effects.txt", "stack.extreme"), 14);
}

#[test]
fn a_fill_overlay_of_each_mode_has_the_managed_pixels() {
    assert_eq!(check("effects.txt", "stack.overlay"), 16);
}

#[test]
fn full_stacks_have_the_managed_pixels() {
    assert_eq!(check("effects.txt", "stack.full"), 12);
}
