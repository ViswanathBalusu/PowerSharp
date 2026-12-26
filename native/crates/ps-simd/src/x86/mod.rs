//! The SSE4.1 and AVX2 kernels (T26.11.02, T26.11.03).
//!
//! Both levels run the same steps, on registers of 16 or of 32 bytes. So each kernel is written once, in a macro that makes its
//! function for an instruction set from the operations of [`sse41`] or [`avx2`], which have the same names in both. An AVX2
//! operation that works within the halves of its register does with each half what the SSE4.1 one does.
//!
//! Rows are cut into whole vectors with `as_chunks`, and the pixels that are left over go to the scalar kernel, so no kernel
//! reads or writes outside its slices. Only the loads and the stores need `unsafe`; the other intrinsics are safe in a function
//! with the feature.

/// Loads and stores between arrays and registers.
macro_rules! memory {
    ($feature:literal: $load:ident, $store:ident, [$item:ty; $count:literal], $register:ty, $from:ident, $to:ident) => {
        #[inline]
        #[target_feature(enable = $feature)]
        pub(super) fn $load(values: &[$item; $count]) -> $register {
            // SAFETY: the reference is valid for reads of the whole array, which is as long as what the instruction reads, and
            // the instruction needs no alignment.
            unsafe { $from(values.as_ptr().cast()) }
        }

        #[inline]
        #[target_feature(enable = $feature)]
        pub(super) fn $store(values: &mut [$item; $count], register: $register) {
            // SAFETY: as for the load; the reference is valid for writes and exclusive.
            unsafe { $to(values.as_mut_ptr().cast(), register) }
        }
    };
}

/// Wraps a function that needs an instruction set in one that does not say so.
macro_rules! wrap {
    ($name:ident = $inner:path, ($($argument:ident: $type:ty),*)) => {
        fn $name($($argument: $type),*) {
            // SAFETY: the function needs the instruction set of this module. The table with this wrapper is private to the crate,
            // and `Kernels::of` gives it only after `detect::features` found that instruction set on this CPU.
            unsafe { $inner($($argument),*) }
        }
    };
}

/// The table of a level, whose kernels are in the modules of the module that uses this.
macro_rules! table {
    ($level:expr) => {
        use crate::kernels::{Kernels, LinearRow, Pixel, Separable};

        wrap!(color_over = composite::color_over, (pixels: &mut [Pixel], color: Pixel));
        wrap!(colors_over = composite::colors_over, (pixels: &mut [Pixel], colors: &[Pixel], coverage: u8));
        wrap!(layer_over = composite::layer_over, (pixels: &mut [Pixel], layer: &[Pixel], opacity: u8, coverage: Option<&[u8]>));
        wrap!(mask_row = mask::mask, (target: &mut [u8], outer: &[u8], coverage: u8));
        wrap!(linear = gradient::linear, (row: &LinearRow<'_>, pixels: &mut [Pixel]));
        wrap!(bilinear = sample::bilinear, (texels: &[[Pixel; 4]], weights: &[[u16; 2]], pixels: &mut [Pixel]));
        wrap!(bicubic = sample::bicubic, (texels: &[[Pixel; 16]], phases: &[[u8; 2]], pixels: &mut [Pixel]));
        wrap!(convolve = blur::convolve, (output: &mut [u16], samples: &[u16], stride: usize, weights: &[u32], start: u32));
        wrap!(halve = blur::halve, (output: &mut [u16], taps: [&[u16]; 5]));
        wrap!(double_even = blur::double_even, (output: &mut [u16], taps: [&[u16]; 3]));
        wrap!(double_odd = blur::double_odd, (output: &mut [u16], taps: [&[u16]; 2]));
        wrap!(blend_row = blend::blend, (mode: Separable, pixels: &mut [Pixel], alphas: &[u8], colors: &[Pixel]));

        pub(crate) static KERNELS: Kernels = Kernels {
            level: $level,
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
    };
}

#[macro_use]
mod blend;
#[macro_use]
mod blur;
#[macro_use]
mod composite;
#[macro_use]
mod gradient;
#[macro_use]
mod mask;
#[macro_use]
mod sample;

pub(crate) mod avx2;
pub(crate) mod sse41;
