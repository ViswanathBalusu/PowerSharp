//! Catmull-Rom sampling on 4 x 4 texels with 14-bit weights (FR-RAS-172), as the managed `BicubicSampler`.

use crate::sample::{Pixel, Texels, split};

/// The four rows of four texels around a place, and how far it is after the second column and row in 1/256.
pub(crate) fn gather(texels: &Texels<'_>, [x, y]: [f64; 2]) -> ([Pixel; 16], [u8; 2]) {
    let ((column, fx), (row, fy)) = (split(x), split(y));
    let block: [[Pixel; 4]; 4] = texels.block(column - 1, row - 1);
    let mut pixels = [[0; 4]; 16];
    for (pixel, &texel) in pixels.iter_mut().zip(block.as_flattened()) {
        *pixel = texel;
    }
    (pixels, [fx, fy])
}
