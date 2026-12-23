//! Smaller copies of images (T26.08.02, FR-RAS-173): the `mip` lines of `sampling.txt`.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "../../ps-geom/tests/support/mod.rs"]
mod support;

use ps_image::mip::{Pyramid, level_for};
use ps_raster::{Budget, ImageRef};
use support::{cases, fixture, numbers, sum_pixels, texture};

#[test]
fn every_level_is_bit_exact() {
    let budget = Budget::new(1 << 24);
    let text = fixture("sampling.txt");
    let cases = cases(&text, "mip.");
    assert_eq!(cases.len(), 28);
    for (fields, expected) in cases {
        let numbers = numbers(&fields[1..]);
        let [width, height, x, y, columns, rows, wanted] = numbers.try_into().unwrap();
        let pixels = texture(width, height);
        let image = ImageRef::from_slice(&pixels, width, height).unwrap();
        let range = |first: u32, count: u32| first as i32..=(first + count) as i32 - 1;
        let mut pyramid = Pyramid::new(image, range(x, columns), range(y, rows));
        let level = pyramid.build(wanted, &budget).unwrap();
        let copy = pyramid.level(level).unwrap();
        let rows: Vec<u8> = copy.rows().flatten().copied().collect();
        let actual = format!(
            "{level} {} {} {}",
            copy.width(),
            copy.height(),
            sum_pixels(&rows)
        );
        assert_eq!(actual, expected, "{}", fields[0]);
        pyramid.release(&budget);
    }
    assert_eq!(budget.used(), 0);
}

#[test]
fn the_level_leaves_at_least_as_many_texels_as_pixels() {
    for (scale, level) in [
        (2.0, 0),
        (0.5, 0),
        (0.49, 1),
        (0.26, 1),
        (0.25, 2),
        (0.1, 3),
        (0.0, 0),
        (-0.1, 0),
        (f64::NAN, 0),
        (f64::MIN_POSITIVE, 30),
    ] {
        assert_eq!(level_for(scale), level, "{scale}");
    }
}

#[test]
fn a_refused_level_leaves_nothing_reserved() {
    let budget = Budget::new(1000);
    let pixels = texture(64, 64);
    let image = ImageRef::from_slice(&pixels, 64, 64).unwrap();
    let mut pyramid = Pyramid::new(image, 0..=63, 0..=63);

    assert!(pyramid.build(3, &budget).is_err());

    pyramid.release(&budget);
    assert_eq!(budget.used(), 0);
}
