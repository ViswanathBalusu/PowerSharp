//! The separable blend modes, one pixel at a time with its channels in a register and the operations of the scalar kernel in its
//! order. The lane of the alpha is computed with integers.

use core::arch::aarch64::*;

use super::{load_u32x4, store_u32x4};
use crate::kernels::{Pixel, Separable};
use crate::scalar::div255;

/// The color channels of a pixel.
#[inline]
#[target_feature(enable = "neon")]
fn channels(pixel: Pixel) -> float32x4_t {
    vcvtq_f32_u32(load_u32x4(&pixel.map(u32::from)))
}

/// Channels without their alpha, at most 1; 0 when the alpha is 0.
#[inline]
#[target_feature(enable = "neon")]
fn straight(channels: float32x4_t, alpha: u8) -> float32x4_t {
    if alpha == 0 {
        vdupq_n_f32(0.0)
    } else {
        let quotient = vdivq_f32(channels, vdupq_n_f32(f32::from(alpha)));
        vminq_f32(quotient, vdupq_n_f32(1.0))
    }
}

#[inline]
#[target_feature(enable = "neon")]
fn screen(backdrop: float32x4_t, source: float32x4_t) -> float32x4_t {
    vsubq_f32(vaddq_f32(backdrop, source), vmulq_f32(backdrop, source))
}

#[inline]
#[target_feature(enable = "neon")]
fn hard_light(backdrop: float32x4_t, source: float32x4_t) -> float32x4_t {
    let doubled = vmulq_n_f32(source, 2.0);
    let low = vmulq_f32(backdrop, doubled);
    let high = screen(backdrop, vsubq_f32(doubled, vdupq_n_f32(1.0)));
    vbslq_f32(vcleq_f32(source, vdupq_n_f32(0.5)), low, high)
}

/// The quotient where it is below 1, else 1.
#[inline]
#[target_feature(enable = "neon")]
fn at_most_one(quotient: float32x4_t) -> float32x4_t {
    let one = vdupq_n_f32(1.0);
    vbslq_f32(vcltq_f32(quotient, one), quotient, one)
}

#[inline]
#[target_feature(enable = "neon")]
fn color_dodge(backdrop: float32x4_t, source: float32x4_t) -> float32x4_t {
    let (zero, one) = (vdupq_n_f32(0.0), vdupq_n_f32(1.0));
    let quotient = at_most_one(vdivq_f32(backdrop, vsubq_f32(one, source)));
    let bright = vbslq_f32(vcgeq_f32(source, one), one, quotient);
    vbslq_f32(vceqq_f32(backdrop, zero), zero, bright)
}

#[inline]
#[target_feature(enable = "neon")]
fn color_burn(backdrop: float32x4_t, source: float32x4_t) -> float32x4_t {
    let (zero, one) = (vdupq_n_f32(0.0), vdupq_n_f32(1.0));
    let quotient = at_most_one(vdivq_f32(vsubq_f32(one, backdrop), source));
    let dark = vbslq_f32(vceqq_f32(source, zero), zero, vsubq_f32(one, quotient));
    vbslq_f32(vcgeq_f32(backdrop, one), one, dark)
}

#[inline]
#[target_feature(enable = "neon")]
fn soft_light(backdrop: float32x4_t, source: float32x4_t) -> float32x4_t {
    let one = vdupq_n_f32(1.0);
    let doubled = vmulq_n_f32(source, 2.0);
    let dark = vmulq_f32(
        vmulq_f32(vsubq_f32(one, doubled), backdrop),
        vsubq_f32(one, backdrop),
    );
    let dark = vsubq_f32(backdrop, dark);
    let polynomial = vsubq_f32(vmulq_n_f32(backdrop, 16.0), vdupq_n_f32(12.0));
    let polynomial = vaddq_f32(vmulq_f32(polynomial, backdrop), vdupq_n_f32(4.0));
    let polynomial = vmulq_f32(polynomial, backdrop);
    let light = vbslq_f32(
        vcleq_f32(backdrop, vdupq_n_f32(0.25)),
        polynomial,
        vsqrtq_f32(backdrop),
    );
    let light = vaddq_f32(
        backdrop,
        vmulq_f32(vsubq_f32(doubled, one), vsubq_f32(light, backdrop)),
    );
    vbslq_f32(vcleq_f32(source, vdupq_n_f32(0.5)), dark, light)
}

/// The blend function of a mode.
#[inline(always)]
fn evaluate(mode: Separable, backdrop: float32x4_t, source: float32x4_t) -> float32x4_t {
    // SAFETY: NEON is there: the only caller is `blend`, which has the feature.
    unsafe {
        match mode {
            Separable::Normal => source,
            Separable::Multiply => vmulq_f32(backdrop, source),
            Separable::Screen => screen(backdrop, source),
            Separable::Overlay => hard_light(source, backdrop),
            Separable::Darken => vbslq_f32(vcltq_f32(source, backdrop), source, backdrop),
            Separable::Lighten => vbslq_f32(vcgtq_f32(source, backdrop), source, backdrop),
            Separable::ColorDodge => color_dodge(backdrop, source),
            Separable::ColorBurn => color_burn(backdrop, source),
            Separable::HardLight => hard_light(backdrop, source),
            Separable::SoftLight => soft_light(backdrop, source),
            Separable::Difference => vbslq_f32(
                vcgeq_f32(backdrop, source),
                vsubq_f32(backdrop, source),
                vsubq_f32(source, backdrop),
            ),
            Separable::Exclusion => vsubq_f32(
                vaddq_f32(backdrop, source),
                vmulq_f32(vmulq_n_f32(backdrop, 2.0), source),
            ),
        }
    }
}

#[target_feature(enable = "neon")]
pub(super) fn blend(mode: Separable, pixels: &mut [Pixel], alphas: &[u8], colors: &[Pixel]) {
    let whole = vdupq_n_f32(255.0);
    for ((pixel, &backdrop_alpha), &color) in pixels.iter_mut().zip(alphas).zip(colors) {
        let [.., alpha] = color;
        if alpha == 0 {
            continue;
        }
        let [.., group_alpha] = *pixel;
        let source_alpha = f32::from(alpha) / 255.0;
        let under_alpha = f32::from(backdrop_alpha) / 255.0;
        let inverse = u32::from(255 - alpha);
        let limit = u32::from(alpha) + div255(u32::from(backdrop_alpha) * inverse);
        let (source, backdrop) = (channels(color), channels(*pixel));
        let blended = evaluate(
            mode,
            straight(backdrop, backdrop_alpha),
            straight(source, alpha),
        );
        let first = vmulq_n_f32(vdivq_f32(source, whole), 1.0 - under_alpha);
        let second = vmulq_n_f32(vdivq_f32(backdrop, whole), 1.0 - source_alpha);
        let third = vmulq_n_f32(blended, source_alpha * under_alpha);
        let result = vaddq_f32(vaddq_f32(first, second), third);
        let result = vaddq_f32(vmulq_f32(result, whole), vdupq_n_f32(0.5));
        let result = vminq_u32(vcvtq_u32_f32(result), vdupq_n_u32(limit.min(255)));
        let mut values = [0; 4];
        store_u32x4(&mut values, result);
        let [red, green, blue, _] = values.map(|value| value as u8);
        let alpha = (u32::from(alpha) + div255(u32::from(group_alpha) * inverse)) as u8;
        *pixel = [red, green, blue, alpha];
    }
}
