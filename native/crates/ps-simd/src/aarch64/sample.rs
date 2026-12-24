//! Bilinear and Catmull-Rom sampling, one pixel at a time with its four channels in a register.

use core::arch::aarch64::*;

use super::{load_pixels, load_u8x16};
use crate::kernels::Pixel;
use crate::scalar;

/// The four channels, each below 256.
#[inline]
#[target_feature(enable = "neon")]
fn store_channels(pixel: &mut Pixel, channels: uint16x4_t) {
    let bytes = vmovn_u16(vcombine_u16(channels, channels));
    *pixel = vget_lane_u32::<0>(vreinterpret_u32_u8(bytes)).to_le_bytes();
}

#[target_feature(enable = "neon")]
pub(super) fn bilinear(texels: &[[Pixel; 4]], weights: &[[u16; 2]], pixels: &mut [Pixel]) {
    for ((pixel, texels), &[fx, fy]) in pixels.iter_mut().zip(texels).zip(weights) {
        let texels = load_pixels(texels);
        let across = vcombine_u16(vdup_n_u16(256 - fx), vdup_n_u16(fx));
        // Means of bytes in 1/256, which stay below 2^16.
        let top = vmulq_u16(vmovl_u8(vget_low_u8(texels)), across);
        let low = vmulq_u16(vmovl_high_u8(texels), across);
        let top = vadd_u16(vget_low_u16(top), vget_high_u16(top));
        let low = vadd_u16(vget_low_u16(low), vget_high_u16(low));
        let sum = vmlal_n_u16(vmull_n_u16(top, 256 - fy), low, fy);
        store_channels(pixel, vrshrn_n_u32::<16>(sum));
    }
}

/// The sum of four texels times their weights.
#[inline]
#[target_feature(enable = "neon")]
fn across(texels: uint8x16_t, [first, second, third, fourth]: [i16; 4]) -> int32x4_t {
    let left = vreinterpretq_s16_u16(vmovl_u8(vget_low_u8(texels)));
    let right = vreinterpretq_s16_u16(vmovl_high_u8(texels));
    let sum = vmull_n_s16(vget_low_s16(left), first);
    let sum = vmlal_n_s16(sum, vget_high_s16(left), second);
    let sum = vmlal_n_s16(sum, vget_low_s16(right), third);
    vmlal_n_s16(sum, vget_high_s16(right), fourth)
}

#[target_feature(enable = "neon")]
pub(super) fn bicubic(texels: &[[Pixel; 16]], phases: &[[u8; 2]], pixels: &mut [Pixel]) {
    const ALPHA: [u8; 16] = [
        12, 13, 14, 15, 12, 13, 14, 15, 12, 13, 14, 15, 12, 13, 14, 15,
    ];
    let alpha_of = load_u8x16(&ALPHA);
    let zero = vdupq_n_s32(0);
    for ((pixel, texels), &[phase_x, phase_y]) in pixels.iter_mut().zip(texels).zip(phases) {
        let weights_x = scalar::weights_of(phase_x);
        let (rows, _) = texels.as_chunks::<4>();
        let mut sum = zero;
        for (row, weight) in rows.iter().zip(scalar::weights_of(phase_y)) {
            let row = across(load_pixels(row), weights_x);
            let row = vrshrq_n_s32::<{ scalar::ROW_SHIFT }>(row);
            sum = vmlaq_n_s32(sum, row, i32::from(weight));
        }
        let sum = vrshrq_n_s32::<{ scalar::COLUMN_SHIFT }>(sum);
        let sum = vminq_s32(vmaxq_s32(sum, zero), vdupq_n_s32(255));
        let alpha = vqtbl1q_u8(vreinterpretq_u8_s32(sum), alpha_of);
        let sum = vminq_s32(sum, vreinterpretq_s32_u8(alpha));
        store_channels(pixel, vmovn_u32(vreinterpretq_u32_s32(sum)));
    }
}
