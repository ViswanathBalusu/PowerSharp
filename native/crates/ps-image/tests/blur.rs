//! The blur (T26.08.05, FR-NAT-070): `blur.txt` has the pixels of the managed blur on both axes and on one.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "../../ps-geom/tests/support/mod.rs"]
mod support;

use core::sync::atomic::AtomicI32;

use ps_image::blur::blur;
use ps_raster::{Alone, Budget, Cancel, RasterError, SurfaceMut};
use support::{cases, fixture, floats, numbers, sum_pixels, texture};

fn run(pixels: &mut [u8], size: (u32, u32), sigma: (f32, f32), budget: &Budget) {
    let mut image = SurfaceMut::from_slice(pixels, size.0, size.1).unwrap();
    let (x, y) = (f64::from(sigma.0), f64::from(sigma.1));
    blur(&mut image, x, y, budget, &Alone, Cancel::NEVER).unwrap();
}

/// The columns as rows.
fn transposed(pixels: &[u8], width: usize) -> Vec<u8> {
    let pixels = pixels.as_chunks::<4>().0;
    (0..width)
        .flat_map(|x| pixels.iter().skip(x).step_by(width))
        .flatten()
        .copied()
        .collect()
}

#[test]
fn every_blur_is_bit_exact() {
    let budget = Budget::new(1 << 26);
    let text = fixture("blur.txt");
    let cases = cases(&text, "blur.");
    assert_eq!(cases.len(), 60);
    for (fields, expected) in cases {
        let size = numbers(&fields[1..3]);
        let sigma = floats(&fields[3..4])[0];
        let mut pixels = texture(size[0], size[1]);
        run(&mut pixels, (size[0], size[1]), (sigma, sigma), &budget);
        assert_eq!(sum_pixels(&pixels), expected, "{} {sigma}", fields[0]);
    }
    assert_eq!(budget.used(), 0);
}

#[test]
fn each_axis_alone_is_bit_exact() {
    let budget = Budget::new(1 << 26);
    let text = fixture("blur.txt");
    let cases = cases(&text, "axis.");
    assert_eq!(cases.len(), 15);
    for (fields, expected) in cases {
        let width = numbers(&fields[1..3])[0];
        let sigma = floats(&fields[3..4])[0];
        // A row along x, and the same pixels as a column along y.
        for (size, sigmas) in [((width, 1), (sigma, 0.0)), ((1, width), (0.0, sigma))] {
            let mut pixels = texture(width, 1);
            run(&mut pixels, size, sigmas, &budget);
            assert_eq!(sum_pixels(&pixels), expected, "{} {sigmas:?}", fields[0]);
        }
    }
}

#[test]
fn the_axes_have_the_same_filters() {
    let budget = Budget::new(1 << 26);
    for (x, y) in [(3.0, 11.0), (8.0, 0.7), (0.0, 25.0)] {
        let mut pixels = texture(21, 34);
        let mut other = transposed(&pixels, 21);
        // One axis at a time, so that the order of the passes does not count.
        run(&mut pixels, (21, 34), (x, 0.0), &budget);
        run(&mut other, (34, 21), (0.0, x), &budget);
        assert_eq!(transposed(&pixels, 21), other, "{x}");
        run(&mut pixels, (21, 34), (0.0, y), &budget);
        run(&mut other, (34, 21), (y, 0.0), &budget);
        assert_eq!(transposed(&pixels, 21), other, "{y}");
    }
}

#[test]
fn a_deviation_of_zero_changes_nothing() {
    let budget = Budget::new(0);
    let mut pixels = texture(9, 9);

    run(&mut pixels, (9, 9), (0.0, 0.0), &budget);

    assert_eq!(pixels, texture(9, 9));
}

#[test]
fn an_ended_blur_leaves_the_image_and_reserves_nothing() {
    let flag = AtomicI32::new(1);
    for (limit, cancel) in [(10_000, Cancel::NEVER), (1 << 26, Cancel::new(&flag))] {
        let budget = Budget::new(limit);
        let mut pixels = texture(60, 60);
        let mut image = SurfaceMut::from_slice(&mut pixels, 60, 60).unwrap();
        let result = blur(&mut image, 2.0, 20.0, &budget, &Alone, cancel);
        let is_cancelled = result == Err(RasterError::Cancelled);
        assert_eq!(is_cancelled, cancel.is_set());
        assert!(result.is_err());
        assert_eq!(pixels, texture(60, 60));
        assert_eq!(budget.used(), 0);
    }
}
