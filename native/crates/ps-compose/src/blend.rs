//! The blend modes (spec 25 section 6.8, FR-NAT-069, T26.09.02), as the managed `SeparableBlend` and `BlendCompositor`: `f32`
//! in the same order of operations, on straight colors that are recovered from the 8-bit pixels.

use ps_dl::BlendMode;
use ps_raster::div255::div255;

use crate::blend_nonsep::{self, Color};

/// Whether a mode needs the color of the backdrop. `Normal` is the source-over of its own.
#[must_use]
pub const fn has_function(mode: BlendMode) -> bool {
    !matches!(mode, BlendMode::Normal)
}

fn hard_light(backdrop: f32, source: f32) -> f32 {
    if source <= 0.5 {
        backdrop * (2.0 * source)
    } else {
        screen(backdrop, (2.0 * source) - 1.0)
    }
}

fn screen(backdrop: f32, source: f32) -> f32 {
    (backdrop + source) - (backdrop * source)
}

fn color_dodge(backdrop: f32, source: f32) -> f32 {
    if backdrop == 0.0 {
        return 0.0;
    }
    if source >= 1.0 {
        return 1.0;
    }
    let quotient = backdrop / (1.0 - source);
    if quotient < 1.0 { quotient } else { 1.0 }
}

fn color_burn(backdrop: f32, source: f32) -> f32 {
    if backdrop >= 1.0 {
        return 1.0;
    }
    if source == 0.0 {
        return 0.0;
    }
    let quotient = (1.0 - backdrop) / source;
    1.0 - (if quotient < 1.0 { quotient } else { 1.0 })
}

fn soft_light(backdrop: f32, source: f32) -> f32 {
    if source <= 0.5 {
        return backdrop - (((1.0 - (2.0 * source)) * backdrop) * (1.0 - backdrop));
    }
    let light = if backdrop <= 0.25 {
        ((((16.0 * backdrop) - 12.0) * backdrop) + 4.0) * backdrop
    } else {
        backdrop.sqrt()
    };
    backdrop + (((2.0 * source) - 1.0) * (light - backdrop))
}

/// The blend function of a mode for one channel; the source for the modes without one.
fn separable(mode: BlendMode, backdrop: f32, source: f32) -> f32 {
    match mode {
        BlendMode::Multiply => backdrop * source,
        BlendMode::Screen => screen(backdrop, source),
        BlendMode::Overlay => hard_light(source, backdrop),
        BlendMode::Darken => {
            if source < backdrop {
                source
            } else {
                backdrop
            }
        }
        BlendMode::Lighten => {
            if source > backdrop {
                source
            } else {
                backdrop
            }
        }
        BlendMode::ColorDodge => color_dodge(backdrop, source),
        BlendMode::ColorBurn => color_burn(backdrop, source),
        BlendMode::HardLight => hard_light(backdrop, source),
        BlendMode::SoftLight => soft_light(backdrop, source),
        BlendMode::Difference => {
            if backdrop >= source {
                backdrop - source
            } else {
                source - backdrop
            }
        }
        BlendMode::Exclusion => (backdrop + source) - ((2.0 * backdrop) * source),
        _ => source,
    }
}

/// The blend function of a mode on straight colors.
#[must_use]
pub fn evaluate(mode: BlendMode, backdrop: Color, source: Color) -> Color {
    blend_nonsep::evaluate(mode, backdrop, source).unwrap_or_else(|| {
        let ([red, green, blue], [other_red, other_green, other_blue]) = (backdrop, source);
        [
            separable(mode, red, other_red),
            separable(mode, green, other_green),
            separable(mode, blue, other_blue),
        ]
    })
}

/// A premultiplied channel without its alpha, at most 1; 0 when the alpha is 0.
pub(crate) fn straight(value: u8, alpha: u8) -> f32 {
    if alpha == 0 {
        0.0
    } else {
        (f32::from(value) / f32::from(alpha)).min(1.0)
    }
}

/// Blends a premultiplied source with a pixel. `backdrop_alpha` is the alpha of everything under the source, which is more than
/// that of the pixel in a group that is not isolated.
pub fn blend_pixel(mode: BlendMode, pixel: &mut [u8; 4], backdrop_alpha: u8, source: [u8; 4]) {
    let [red, green, blue, alpha] = source;
    if alpha == 0 {
        return;
    }
    let [under_red, under_green, under_blue, group_alpha] = *pixel;
    let source_alpha = f32::from(alpha) / 255.0;
    let under_alpha = f32::from(backdrop_alpha) / 255.0;
    let keep_source = 1.0 - under_alpha;
    let keep_backdrop = 1.0 - source_alpha;
    let both = source_alpha * under_alpha;
    let inverse = u32::from(255 - alpha);
    // The color of a group is relative to the alpha of all that lies under it.
    let limit = u32::from(alpha) + div255(u32::from(backdrop_alpha) * inverse);
    let limit = limit.min(255) as u8;
    let blended = evaluate(
        mode,
        [under_red, under_green, under_blue].map(|value| straight(value, backdrop_alpha)),
        [red, green, blue].map(|value| straight(value, alpha)),
    );
    let combine = |source: u8, backdrop: u8, blended: f32| {
        let first = (f32::from(source) / 255.0) * keep_source;
        let second = (f32::from(backdrop) / 255.0) * keep_backdrop;
        let third = both * blended;
        let result = (first + second) + third;
        (((result * 255.0) + 0.5) as u8).min(limit)
    };
    let [blended_red, blended_green, blended_blue] = blended;
    *pixel = [
        combine(red, under_red, blended_red),
        combine(green, under_green, blended_green),
        combine(blue, under_blue, blended_blue),
        (u32::from(alpha) + div255(u32::from(group_alpha) * inverse)) as u8,
    ];
}
