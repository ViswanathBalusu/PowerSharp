//! Strokes as wide as a pixel or thinner (spec 25 section 4.6, FR-RAS-111, FR-RAS-112, T26.06.02), as the managed
//! `ThinStrokePolicy` and `HairlineRasterizer`.
//!
//! A stroke of width 0 is a hairline: a band of one pixel with flat ends, made in device space ([`ps_geom::stroke::Stroker::hairline`]). A stroke that is
//! thinner than a pixel after the transform is drawn one pixel wide in its full color, with everything else of its style
//! ([`thin_width`]).

use ps_geom::matrix::Matrix;
use ps_geom::stroke::largest_scale;

/// The largest reach of a stroke in pixels; a surface never has a side this long.
const MAX_REACH: f64 = 1e9;

/// The factor by which a transform scales lengths: the square root of that of areas.
#[must_use]
pub fn device_scale(transform: &Matrix) -> f64 {
    let [m11, m12, m21, m22, ..] = transform.0.map(f64::from);
    ((m11 * m22) - (m12 * m21)).abs().sqrt()
}

/// The width before the transform of a stroke that is one pixel wide after it, when a stroke of `width` is thinner; `None`
/// when it keeps its width.
#[must_use]
pub fn thin_width(width: f32, transform: &Matrix) -> Option<f32> {
    let scale = device_scale(transform);
    let device_width = f64::from(width) * scale;
    if !(device_width > 0.0 && device_width < 1.0) {
        return None;
    }
    let width = (1.0 / scale) as f32;
    let is_usable = scale > 0.0 && !scale.is_infinite() && width > 0.0 && width.is_finite();
    Some(if is_usable { width } else { 1.0 })
}

/// How far from its path a stroke can change pixels. `width` is 0 for a hairline and otherwise the width that is drawn.
#[must_use]
pub fn reach(width: f32, miter_limit: f32, transform: &Matrix) -> f64 {
    let factor = f64::from(miter_limit.max(1.5));
    let reach = if width == 0.0 {
        0.5 * factor
    } else {
        0.5 * f64::from(width) * factor * largest_scale(transform)
    };
    // `min` gives the limit for a NaN.
    (reach + 1.0).min(MAX_REACH)
}
