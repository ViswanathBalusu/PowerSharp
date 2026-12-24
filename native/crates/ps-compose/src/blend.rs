//! The blend modes (spec 25 section 6.8, FR-NAT-069, T26.09.02), as the managed `SeparableBlend` and `BlendCompositor`: `f32`
//! in the same order of operations, on straight colors that are recovered from the 8-bit pixels.

use ps_dl::BlendMode;
use ps_simd::kernels::Separable;
use ps_simd::{Kernels, scalar};

use crate::blend_nonsep::{self, Color};

/// Whether a mode needs the color of the backdrop. `Normal` is the source-over of its own.
#[must_use]
pub const fn has_function(mode: BlendMode) -> bool {
    !matches!(mode, BlendMode::Normal)
}

/// The kernel mode of a mode that treats each channel for itself.
pub(crate) const fn separable(mode: BlendMode) -> Option<Separable> {
    Some(match mode {
        BlendMode::Normal => Separable::Normal,
        BlendMode::Multiply => Separable::Multiply,
        BlendMode::Screen => Separable::Screen,
        BlendMode::Overlay => Separable::Overlay,
        BlendMode::Darken => Separable::Darken,
        BlendMode::Lighten => Separable::Lighten,
        BlendMode::ColorDodge => Separable::ColorDodge,
        BlendMode::ColorBurn => Separable::ColorBurn,
        BlendMode::HardLight => Separable::HardLight,
        BlendMode::SoftLight => Separable::SoftLight,
        BlendMode::Difference => Separable::Difference,
        BlendMode::Exclusion => Separable::Exclusion,
        BlendMode::Hue | BlendMode::Saturation | BlendMode::Color | BlendMode::Luminosity => {
            return None;
        }
    })
}

/// The blend function of a mode on straight colors.
#[must_use]
pub fn evaluate(mode: BlendMode, backdrop: Color, source: Color) -> Color {
    let Some(mode) = separable(mode) else {
        return blend_nonsep::evaluate(mode, backdrop, source).unwrap_or(source);
    };
    let ([red, green, blue], [other_red, other_green, other_blue]) = (backdrop, source);
    [(red, other_red), (green, other_green), (blue, other_blue)]
        .map(|(backdrop, source)| scalar::evaluate(mode, backdrop, source))
}

/// A premultiplied channel without its alpha, at most 1; 0 when the alpha is 0.
pub(crate) fn straight(value: u8, alpha: u8) -> f32 {
    if alpha == 0 {
        0.0
    } else {
        (f32::from(value) / f32::from(alpha)).min(1.0)
    }
}

/// Blends premultiplied colors with a row of pixels. `alphas` are the alphas of everything under the source, which are more than
/// those of the pixels in a group that is not isolated.
pub fn blend_row(
    kernels: &Kernels,
    mode: BlendMode,
    pixels: &mut [[u8; 4]],
    alphas: &[u8],
    colors: &[[u8; 4]],
) {
    if let Some(mode) = separable(mode) {
        return (kernels.blend)(mode, pixels, alphas, colors);
    }
    for ((pixel, &alpha), &color) in pixels.iter_mut().zip(alphas).zip(colors) {
        let blend = |backdrop, source| evaluate(mode, backdrop, source);
        ps_simd::blend_pixel(blend, pixel, alpha, color);
    }
}
