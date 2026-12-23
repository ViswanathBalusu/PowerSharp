//! Catmull-Rom sampling on 4 x 4 texels with 14-bit weights (FR-RAS-172), as the managed `BicubicSampler`.

use crate::sample::{Pixel, Texels, split};

/// 1 as a weight.
const ONE: i32 = 1 << 14;
/// The bits that a sum over a row loses, so that the sum over the columns fits `i32`.
const ROW_SHIFT: u32 = 7;
const COLUMN_SHIFT: u32 = 14 + 14 - ROW_SHIFT;

/// The weights of the four texels for a place that is `phase` / 256 after the second. They add up to [`ONE`]: the largest,
/// the first one of several, takes the rounding error.
fn weights(phase: i32) -> [i32; 4] {
    let t = i64::from(phase);
    let t2 = t * t;
    let t3 = t2 * t;
    // Each numerator is the weight times 2 x 256^3, exactly, and 2^14 / (2 x 256^3) is 1 / 2,048.
    let mut weights = [
        -t3 + (2 * 256 * t2) - (65_536 * t),
        (3 * t3) - (5 * 256 * t2) + (2 * 16_777_216),
        (-3 * t3) + (4 * 256 * t2) + (65_536 * t),
        t3 - (256 * t2),
    ]
    .map(|numerator| ((numerator + 1024) >> 11) as i32);
    let error = ONE - weights.iter().sum::<i32>();
    let [_, second, third, _] = &mut weights;
    // The outer weights are never above 0.
    *(if *third > *second { third } else { second }) += error;
    weights
}

pub(crate) fn sample(texels: &Texels<'_>, x: f64, y: f64) -> Pixel {
    let ((column, fx), (row, fy)) = (split(x), split(y));
    let (weights_x, weights_y) = (weights(fx), weights(fy));
    let mut sums = [0_i32; 4];
    for (weight_y, row) in weights_y.into_iter().zip(row - 1..) {
        let mut across = [0_i32; 4];
        for (weight_x, column) in weights_x.into_iter().zip(column - 1..) {
            for (sum, value) in across.iter_mut().zip(texels.at(column, row)) {
                *sum += i32::from(value) * weight_x;
            }
        }
        for (sum, across) in sums.iter_mut().zip(across) {
            *sum += ((across + (1 << (ROW_SHIFT - 1))) >> ROW_SHIFT) * weight_y;
        }
    }
    let [red, green, blue, alpha] =
        sums.map(|sum| (sum + (1 << (COLUMN_SHIFT - 1))) >> COLUMN_SHIFT);
    let alpha = alpha.clamp(0, 255);
    [red, green, blue, alpha].map(|value| value.clamp(0, alpha) as u8)
}
