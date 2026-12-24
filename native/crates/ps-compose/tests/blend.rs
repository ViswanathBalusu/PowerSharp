//! The blend modes (T26.09.02, FR-NAT-069): 4,096 pairs of pixels per mode, alphas of 0 and 255 and colors as large as their alpha
//! among them, have the managed results.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "../../ps-geom/tests/support/mod.rs"]
mod kernels;
mod pairs;

use kernels::{cases, fixture, numbers, sum_pixels};
use pairs::{MODES, PAIRS, Sequence};
use ps_compose::blend::{blend_row, has_function};
use ps_dl::BlendMode;
use ps_raster::simd::{Kernels, scalar};

#[test]
fn every_mode_has_the_managed_results() {
    let text = fixture("blend.txt");
    for &mode in &MODES[1..] {
        assert!(has_function(mode));
        let mut sequence = Sequence(mode as u64 + 2500);
        let blocks = cases(&text, &format!("blend.{}.", mode as u8));
        let mut count = 0;
        for (fields, expected) in blocks {
            assert_eq!(numbers(&fields[1..]), [mode as u32]);
            let mut results = Vec::new();
            for _ in 0..256 {
                let (source, pixel, alpha) = sequence.pair(true);
                let [reference, best] = [&scalar::KERNELS, Kernels::best()].map(|kernels| {
                    let mut row = [pixel];
                    blend_row(kernels, mode, &mut row, &[alpha], &[source]);
                    row
                });
                assert_eq!(best, reference, "{mode:?}");
                results.extend(reference.as_flattened());
                count += 1;
            }
            assert_eq!(sum_pixels(&results), expected, "{mode:?}");
        }
        assert_eq!(count, PAIRS);
    }
    // Normal, the sixteenth, is the source-over of its own.
    assert!(!has_function(BlendMode::Normal));
}
