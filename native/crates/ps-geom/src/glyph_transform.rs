//! Where a glyph goes on the pixel grid (spec 25 FR-RAS-093), as in the managed `GlyphPlacement`. Glyph clips and glyph
//! drawing share it, so that a clip by a run has the pixels of the run.
//!
//! A placement is quantized: the em size in device pixels to 1/64, the rest of the matrix to 1/4096 and the origin to a
//! quarter of a pixel. The outline is flattened in a local frame with the origin in the first pixel, its vertices are rounded
//! to the 24.8 grid, and the result is moved by whole pixels, so a mask of a glyph can be used at any of them.

use crate::flatten::flatten;
use crate::matrix::Matrix;
use crate::path::{Edge, Point, Segment};

const EM_SIZE_STEPS: f64 = 64.0;
const MATRIX_STEPS: f64 = 4096.0;
const MAX_ORIGIN: f64 = 1_073_741_824.0;
/// The steps of the 24.8 grid of `ps_raster::fixed`.
const GRID_STEPS: f64 = 256.0;

/// The quantized place of a glyph.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct GlyphPlacement {
    /// The em size in device pixels, a multiple of 1/64.
    pub em_size: f64,
    /// m11, m12, m21 and m22 divided by the unrounded em size, multiples of 1/4096.
    pub matrix: [f64; 4],
    /// The pixel of the origin.
    pub pixel: [i32; 2],
    /// Where the origin lies in the pixel, 0 to 3 quarters.
    pub phase: [u8; 2],
}

/// Rounds to the nearest integer, halves away from zero.
fn round_away(value: f64) -> f64 {
    // `floor` of the magnitude and the difference to it are exact, unlike the magnitude plus a half.
    let magnitude = value.abs();
    let floor = magnitude.floor();
    let rounded = if magnitude - floor >= 0.5 {
        floor + 1.0
    } else {
        floor
    };
    rounded.copysign(value)
}

/// Rounds to the nearest integer, halves to even. An infinity stays, and so does a NaN.
fn round_even(value: f64) -> f64 {
    if !value.is_finite() {
        return value;
    }
    let floor = value.floor();
    let rest = value - floor;
    let half_of_floor = floor * 0.5;
    if rest > 0.5 || (rest == 0.5 && half_of_floor.floor() != half_of_floor) {
        floor + 1.0
    } else {
        floor
    }
}

/// Rounds a coordinate to a quarter, halves up, and splits it into its pixel and its phase.
fn split_origin(coordinate: f64) -> (i32, u8) {
    let quarters = ((coordinate * 4.0) + 0.5).floor() as i64;
    let whole = quarters >> 2;
    // The coordinate is within 2^30, so the pixel fits, and the difference is 0 to 3.
    (whole as i32, (quarters - (whole << 2)) as u8)
}

/// The largest factor by which a matrix lengthens a vector.
fn largest_singular_value([a, b, c, d]: [f64; 4]) -> f64 {
    let (sum_x, sum_y) = (a + d, b - c);
    let (difference_x, difference_y) = (a - d, b + c);
    let p = ((sum_x * sum_x) + (sum_y * sum_y)).sqrt();
    let q = ((difference_x * difference_x) + (difference_y * difference_y)).sqrt();
    (p + q) / 2.0
}

impl GlyphPlacement {
    /// Places a glyph whose matrix goes from em units to the space that `transform` maps to device pixels. `None` when it
    /// cannot be drawn: its size is 0 or not finite, or its origin is beyond 2^30 pixels.
    #[must_use]
    pub fn new(glyph: &Matrix, transform: &Matrix) -> Option<Self> {
        let [a11, a12, a21, a22, ax, ay] = glyph.0.map(f64::from);
        let [b11, b12, b21, b22, bx, by] = transform.0.map(f64::from);
        let linear = [
            (a11 * b11) + (a12 * b21),
            (a11 * b12) + (a12 * b22),
            (a21 * b11) + (a22 * b21),
            (a21 * b12) + (a22 * b22),
        ];
        let x = (ax * b11) + (ay * b21) + bx;
        let y = (ax * b12) + (ay * b22) + by;
        let is_near = |value: f64| value.abs() <= MAX_ORIGIN;
        if !linear.iter().all(|value| value.is_finite()) || !is_near(x) || !is_near(y) {
            return None;
        }
        let size = largest_singular_value(linear);
        if !size.is_finite() || size <= 0.0 {
            return None;
        }
        let em_size = round_away(size * EM_SIZE_STEPS) / EM_SIZE_STEPS;
        if em_size <= 0.0 {
            return None;
        }
        let ((pixel_x, phase_x), (pixel_y, phase_y)) = (split_origin(x), split_origin(y));
        Some(Self {
            em_size,
            // The sum turns a negative zero into a positive one.
            matrix: linear
                .map(|entry| (round_away(entry / size * MATRIX_STEPS) / MATRIX_STEPS) + 0.0),
            pixel: [pixel_x, pixel_y],
            phase: [phase_x, phase_y],
        })
    }

    /// The transform from em units to the local frame.
    #[must_use]
    pub fn local_transform(&self) -> Matrix {
        let [m11, m12, m21, m22] = self.matrix.map(|entry| (self.em_size * entry) as f32 + 0.0);
        let [x, y] = self.phase.map(|phase| f32::from(phase) / 4.0);
        Matrix([m11, m12, m21, m22, x, y])
    }

    /// Passes the edges of an outline in the local frame to `sink`, with their ends on the 24.8 grid and without those
    /// that have no length there.
    ///
    /// # Errors
    ///
    /// The first error of `sink`.
    pub fn local_edges<E>(
        &self,
        outline: impl IntoIterator<Item = Segment>,
        mut sink: impl FnMut(Edge) -> Result<(), E>,
    ) -> Result<(), E> {
        let snap = |value: f32| (round_even(f64::from(value) * GRID_STEPS) / GRID_STEPS) as f32;
        flatten(outline, &self.local_transform(), |edge| {
            let (from, to) = (edge.from.map(snap), edge.to.map(snap));
            if from == to {
                return Ok(());
            }
            sink(Edge { from, to })
        })
    }

    /// As [`GlyphPlacement::local_edges`], moved to the pixel of the glyph.
    ///
    /// # Errors
    ///
    /// The first error of `sink`.
    pub fn device_edges<E>(
        &self,
        outline: impl IntoIterator<Item = Segment>,
        mut sink: impl FnMut(Edge) -> Result<(), E>,
    ) -> Result<(), E> {
        let [x, y] = self.pixel.map(f64::from);
        let place = |[px, py]: Point| [(f64::from(px) + x) as f32, (f64::from(py) + y) as f32];
        self.local_edges(outline, |edge| {
            let (from, to) = (place(edge.from), place(edge.to));
            if from == to {
                return Ok(());
            }
            sink(Edge { from, to })
        })
    }
}
