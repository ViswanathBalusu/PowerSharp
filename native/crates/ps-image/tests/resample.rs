//! Resampling (T26.08.04, FR-NAT-070): `resample.txt` has the pixels of the managed `Resampler`.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "../../ps-geom/tests/support/mod.rs"]
mod support;

use core::sync::atomic::AtomicI32;

use ps_image::resample::{Filter, resample};
use ps_raster::{Budget, Cancel, ImageRef, RasterError, SurfaceMut};
use support::{cases, fixture, numbers, sum_pixels, texture};

fn run(
    from: (u32, u32),
    to: (u32, u32),
    filter: Filter,
    budget: &Budget,
    cancel: Cancel<'_>,
) -> Result<Vec<u8>, RasterError> {
    let source = texture(from.0, from.1);
    let source = ImageRef::from_slice(&source, from.0, from.1).unwrap();
    let mut pixels = vec![0x5A; (to.0 * to.1 * 4) as usize];
    let mut target = SurfaceMut::from_slice(&mut pixels, to.0, to.1).unwrap();
    resample(&source, &mut target, filter, budget, cancel).map(|()| pixels)
}

#[test]
fn every_case_is_bit_exact() {
    let budget = Budget::new(1 << 26);
    let text = fixture("resample.txt");
    let cases = cases(&text, "resample.");
    // 20 images by 6 filters larger and smaller, to one pixel and to the same size.
    assert_eq!(cases.len(), 20 * 14);
    for (fields, expected) in cases {
        let [width, height, filter, to_width, to_height] =
            numbers(&fields[1..]).try_into().unwrap();
        let filter = Filter::from_abi(filter).unwrap();
        let pixels = run(
            (width, height),
            (to_width, to_height),
            filter,
            &budget,
            Cancel::NEVER,
        );
        assert_eq!(sum_pixels(&pixels.unwrap()), expected, "{}", fields[0]);
    }
    assert_eq!(budget.used(), 0);
}

#[test]
fn only_six_filters_exist() {
    assert_eq!(Filter::from_abi(0), Some(Filter::Nearest));
    assert_eq!(Filter::from_abi(5), Some(Filter::Lanczos3));
    for value in [6, u32::MAX] {
        assert_eq!(Filter::from_abi(value), None);
    }
}

#[test]
fn a_refused_buffer_and_a_set_flag_leave_nothing_reserved() {
    let (budget, larger) = (Budget::new(10_000), Budget::new(1 << 20));
    let flag = AtomicI32::new(1);

    let refused = run(
        (90, 90),
        (200, 200),
        Filter::Lanczos3,
        &budget,
        Cancel::NEVER,
    );
    let cancelled = run((3, 3), (5, 5), Filter::Box, &larger, Cancel::new(&flag));

    assert!(matches!(refused, Err(RasterError::Budget(_))));
    assert_eq!(cancelled, Err(RasterError::Cancelled));
    assert_eq!((budget.used(), larger.used()), (0, 0));
}
