//! Bilinear sampling with 8-bit weights (FR-RAS-172), as the managed `Samplers.Bilinear`.

use ps_simd::scalar::bilinear_pixel;

use crate::sample::{Pixel, Texels, split};

/// The four texels around a place (top left, top right, bottom left, bottom right) and the weights of the right and of the
/// bottom ones in 1/256.
pub(crate) fn gather(texels: &Texels<'_>, [x, y]: [f64; 2]) -> ([Pixel; 4], [u16; 2]) {
    let ((column, fx), (row, fy)) = (split(x), split(y));
    let [[top_left, top_right], [low_left, low_right]] = texels.block(column, row);
    let corners = [top_left, top_right, low_left, low_right];
    (corners, [fx, fy].map(u16::from))
}

/// The mean of four texels (top left, top right, bottom left, bottom right) with weights of the right and the bottom ones in
/// 1/256, 0 to 256.
#[must_use]
pub fn mix(corners: [Pixel; 4], fx: i32, fy: i32) -> Pixel {
    bilinear_pixel(corners, [fx, fy].map(|weight| weight.clamp(0, 256) as u16))
}
