//! Linear gradients (FR-RAS-131), as the managed `LinearGradientShader`, in `f32` operations of a fixed order.

use crate::kernels::{Extend, LinearRow, Pixel};

/// The last index of the color table.
const LAST_INDEX: f32 = 1023.0;

/// The point that a transform gives for the center of a pixel.
#[must_use]
pub fn map(from_device: &[f32; 6], x: i32, y: i32) -> [f32; 2] {
    let [m11, m12, m21, m22, dx, dy] = *from_device;
    let (x, y) = (x as f32 + 0.5, y as f32 + 0.5);
    [(dx + (x * m11)) + (y * m21), (dy + (x * m12)) + (y * m22)]
}

/// The parameter of a point: t = ((p - s) . (e - s)) / |e - s|^2.
#[must_use]
pub fn parameter(
    [x, y]: [f32; 2],
    [start_x, start_y]: [f32; 2],
    [axis_x, axis_y]: [f32; 2],
    length_squared: f32,
) -> f32 {
    (((x - start_x) * axis_x) + ((y - start_y) * axis_y)) / length_squared
}

/// The place among the stops, 0 to 1. An infinite parameter goes to its end, and NaN to 0.
#[must_use]
pub fn extend(mode: Extend, t: f32) -> f32 {
    if (0.0..=1.0).contains(&t) {
        return t;
    }
    match mode {
        Extend::Repeat if t.is_finite() => t - t.floor(),
        Extend::Reflect if t.is_finite() => {
            let folded = t - (2.0 * (t * 0.5).floor());
            if folded <= 1.0 { folded } else { 2.0 - folded }
        }
        _ if t > 0.0 => 1.0,
        _ => 0.0,
    }
}

/// The index of the color for a parameter: round(t x 1023), halves up.
#[must_use]
pub fn index_of(t: f32) -> u16 {
    if t >= 1.0 {
        1023
    } else if t > 0.0 {
        ((t * LAST_INDEX) + 0.5) as u16
    } else {
        0
    }
}

pub(super) fn linear(row: &LinearRow<'_>, pixels: &mut [Pixel]) {
    for (x, pixel) in (row.x..).zip(pixels) {
        let point = map(&row.from_device, x, row.y);
        let t = parameter(point, row.start, row.axis, row.length_squared);
        let index = usize::from(index_of(extend(row.extend, t)));
        *pixel = row.table.get(index).copied().unwrap_or_default();
    }
}
