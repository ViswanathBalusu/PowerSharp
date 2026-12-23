//! Bilinear sampling with 8-bit weights (FR-RAS-172), as the managed `Samplers.Bilinear`.

use crate::sample::{Pixel, Texels, split};

pub(crate) fn sample(texels: &Texels<'_>, x: f64, y: f64) -> Pixel {
    let ((column, fx), (row, fy)) = (split(x), split(y));
    let [top_left, top_right] = [column, column + 1].map(|column| texels.at(column, row));
    let [low_left, low_right] = [column, column + 1].map(|column| texels.at(column, row + 1));
    mix([top_left, top_right, low_left, low_right], fx, fy)
}

/// The mean of four texels (top left, top right, bottom left, bottom right) with weights of the right and the bottom ones in
/// 1/256, 0 to 256.
#[must_use]
pub fn mix([top_left, top_right, low_left, low_right]: [Pixel; 4], fx: i32, fy: i32) -> Pixel {
    let across = |left: Pixel, right: Pixel| {
        let [r, g, b, a] = left.map(|value| i32::from(value) * (256 - fx));
        let [r1, g1, b1, a1] = right.map(|value| i32::from(value) * fx);
        [r + r1, g + g1, b + b1, a + a1]
    };
    let [r, g, b, a] = across(top_left, top_right).map(|value| value * (256 - fy));
    let [r1, g1, b1, a1] = across(low_left, low_right).map(|value| value * fy);
    // A mean of bytes is a byte.
    [r + r1, g + g1, b + b1, a + a1].map(|sum| ((sum + 32_768) >> 16) as u8)
}
