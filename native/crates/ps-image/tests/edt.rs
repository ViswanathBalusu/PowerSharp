//! The exact distance transform (T26.07.04), against `edt.txt` and a search over all sources.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "../../ps-geom/tests/support/mod.rs"]
mod support;

use core::sync::atomic::AtomicI32;

use ps_image::edt::{DistanceTransform, INFINITY};
use ps_raster::{Alone, Budget, Cancel, RasterError};
use support::{FNV_OFFSET, cases, fixture, sum_values};

const VALUE: fn(bool) -> i64 = |is_source| if is_source { 0 } else { INFINITY };

#[test]
fn every_transform_is_that_of_the_managed_code() {
    let budget = Budget::new(1 << 20);
    let mut transform = DistanceTransform::new();
    let text = fixture("edt.txt");
    let cases = cases(&text, "edt.");
    assert_eq!(cases.len(), 40);
    for (fields, expected) in cases {
        let mut grid: Vec<i64> = (0..256)
            .map(|cell| {
                let start = cell / 16 * 4;
                let row = u32::from_str_radix(&fields[1][start..start + 4], 16).unwrap();
                VALUE(row >> (cell % 16) & 1 == 1)
            })
            .collect();
        transform
            .grid(&mut grid, 16, &budget, &Alone, Cancel::NEVER)
            .unwrap();
        let sum = sum_values(FNV_OFFSET, grid.iter().map(|&value| value as u64));
        assert_eq!(format!("{} {sum:016x}", grid[0]), expected, "{}", fields[0]);
    }
    transform.release(&budget);
    assert_eq!(budget.used(), 0);
}

#[test]
fn random_masks_have_the_distance_to_the_nearest_source() {
    const SIDE: i64 = 64;
    let budget = Budget::new(1 << 24);
    let mut transform = DistanceTransform::new();
    // SplitMix64.
    let mut state = 71_u64;
    let mut next = || {
        state = state.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mixed = (state ^ (state >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        let mixed = (mixed ^ (mixed >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        mixed ^ (mixed >> 31)
    };
    for case in 0..500 {
        let count = 1 + next() % 40;
        let sources: Vec<(i64, i64)> = (0..count)
            .map(|_| ((next() % 64) as i64, (next() % 64) as i64))
            .collect();
        let mut grid = vec![INFINITY; (SIDE * SIDE) as usize];
        for (x, y) in &sources {
            grid[(y * SIDE + x) as usize] = 0;
        }
        transform
            .grid(&mut grid, SIDE as usize, &budget, &Alone, Cancel::NEVER)
            .unwrap();
        for (cell, &distance) in (0..).zip(&grid) {
            let (x, y) = (cell % SIDE, cell / SIDE);
            let squared = |&(sx, sy): &(i64, i64)| (sx - x).pow(2) + (sy - y).pow(2);
            let expected = sources.iter().map(squared).min().unwrap();
            assert_eq!(distance, expected, "{case} ({x}, {y})");
        }
    }
}

#[test]
fn a_set_flag_ends_the_transform() {
    let budget = Budget::new(1 << 20);
    let flag = AtomicI32::new(1);
    let mut transform = DistanceTransform::new();

    let result = transform.grid(&mut [0; 16], 4, &budget, &Alone, Cancel::new(&flag));

    assert_eq!(result, Err(RasterError::Cancelled));
}
