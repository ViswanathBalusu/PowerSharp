//! The NEON kernels (T26.11.04). NEON is part of the baseline of every `AArch64` target of this library.
//!
//! Rows are cut into whole vectors with `as_chunks`, and the pixels that are left over go to the scalar kernel, so no kernel
//! reads or writes outside its slices. Only the loads and the stores of this file need `unsafe`; the other intrinsics are safe
//! in a function with the feature.

mod blend;
mod blur;
mod composite;
mod gradient;
mod mask;
mod sample;

use core::arch::aarch64::*;

use crate::Level;
use crate::kernels::Kernels;

/// Wraps a function that needs NEON in one that does not say so.
macro_rules! neon {
    ($name:ident = $inner:path, ($($argument:ident: $type:ty),*)) => {
        fn $name($($argument: $type),*) {
            // SAFETY: the function needs NEON. The table with this wrapper is private to the crate, and `Kernels::of` gives it
            // only after `detect::features` found NEON on this CPU.
            unsafe { $inner($($argument),*) }
        }
    };
}

use crate::kernels::{LinearRow, Pixel, Separable};

neon!(color_over = composite::color_over, (pixels: &mut [Pixel], color: Pixel));
neon!(colors_over = composite::colors_over, (pixels: &mut [Pixel], colors: &[Pixel], coverage: u8));
neon!(layer_over = composite::layer_over, (pixels: &mut [Pixel], layer: &[Pixel], opacity: u8, coverage: Option<&[u8]>));
neon!(mask_row = mask::mask, (target: &mut [u8], outer: &[u8], coverage: u8));
neon!(linear = gradient::linear, (row: &LinearRow<'_>, pixels: &mut [Pixel]));
neon!(bilinear = sample::bilinear, (texels: &[[Pixel; 4]], weights: &[[u16; 2]], pixels: &mut [Pixel]));
neon!(bicubic = sample::bicubic, (texels: &[[Pixel; 16]], phases: &[[u8; 2]], pixels: &mut [Pixel]));
neon!(convolve = blur::convolve, (output: &mut [u16], samples: &[u16], stride: usize, weights: &[u32], start: u32));
neon!(halve = blur::halve, (output: &mut [u16], taps: [&[u16]; 5]));
neon!(double_even = blur::double_even, (output: &mut [u16], taps: [&[u16]; 3]));
neon!(double_odd = blur::double_odd, (output: &mut [u16], taps: [&[u16]; 2]));
neon!(blend_row = blend::blend, (mode: Separable, pixels: &mut [Pixel], alphas: &[u8], colors: &[Pixel]));

pub(crate) static KERNELS: Kernels = Kernels {
    level: Level::Neon,
    color_over,
    colors_over,
    layer_over,
    mask: mask_row,
    linear,
    bilinear,
    bicubic,
    convolve,
    halve,
    double_even,
    double_odd,
    blend: blend_row,
};

/// Loads and stores between arrays and registers.
macro_rules! memory {
    ($load:ident, $store:ident, [$item:ty; $count:literal], $register:ty, $from:ident, $to:ident) => {
        #[inline]
        #[target_feature(enable = "neon")]
        fn $load(values: &[$item; $count]) -> $register {
            // SAFETY: the reference is valid for reads of the whole array, which is as long as the register, and the
            // instruction needs the alignment of an item only.
            unsafe { $from(values.as_ptr()) }
        }

        #[inline]
        #[target_feature(enable = "neon")]
        fn $store(values: &mut [$item; $count], register: $register) {
            // SAFETY: as for the load; the reference is valid for writes and exclusive.
            unsafe { $to(values.as_mut_ptr(), register) }
        }
    };
}

memory!(
    load_u8x16,
    store_u8x16,
    [u8; 16],
    uint8x16_t,
    vld1q_u8,
    vst1q_u8
);
memory!(
    load_u32x4,
    store_u32x4,
    [u32; 4],
    uint32x4_t,
    vld1q_u32,
    vst1q_u32
);

/// Four pixels as bytes.
#[inline]
#[target_feature(enable = "neon")]
fn load_pixels(pixels: &[Pixel; 4]) -> uint8x16_t {
    let mut bytes = [0; 16];
    for (byte, &value) in bytes.iter_mut().zip(pixels.as_flattened()) {
        *byte = value;
    }
    load_u8x16(&bytes)
}

#[inline]
#[target_feature(enable = "neon")]
fn store_pixels(pixels: &mut [Pixel; 4], register: uint8x16_t) {
    let mut bytes = [0; 16];
    store_u8x16(&mut bytes, register);
    for (value, &byte) in pixels.as_flattened_mut().iter_mut().zip(&bytes) {
        *value = byte;
    }
}

/// The products of bytes / 255, rounded to the nearest: with x the product, (x + 128 + ((x + 128) >> 8)) >> 8, whose sum stays
/// below 2^16.
#[inline]
#[target_feature(enable = "neon")]
fn multiply(a: uint8x16_t, b: uint8x16_t) -> uint8x16_t {
    let low = vmull_u8(vget_low_u8(a), vget_low_u8(b));
    let high = vmull_high_u8(a, b);
    let half = vdupq_n_u16(128);
    let divide = |x: uint16x8_t| {
        let y = vaddq_u16(x, half);
        vaddhn_u16(y, vshrq_n_u16::<8>(y))
    };
    vcombine_u8(divide(low), divide(high))
}

/// 255 less the alpha of each pixel, for each of its channels.
#[inline]
#[target_feature(enable = "neon")]
fn rest_of(colors: uint8x16_t) -> uint8x16_t {
    const ALPHAS: [u8; 16] = [3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15];
    vmvnq_u8(vqtbl1q_u8(colors, load_u8x16(&ALPHAS)))
}
