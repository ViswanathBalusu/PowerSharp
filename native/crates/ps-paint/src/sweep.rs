//! Sweep gradients (FR-RAS-141, T26.19.01), as the managed `SweepGradientShader`: the color follows the angle about a center, from
//! the positive x axis towards the positive y axis.

use core::f64::consts::TAU;

use ps_geom::math::atan2;
use ps_raster::Shader;
use ps_raster::simd::Kernels;

use crate::extend::Extend;
use crate::lut::{GradientTable, LAST_INDEX};
use crate::space::PaintSpace;

/// The angles of a gradient.
#[derive(Debug, Clone, Copy)]
pub struct SweepGradient {
    center: [f64; 2],
    start: f64,
    /// The end less the start; it may be negative.
    range: f64,
    extend: Extend,
}

impl SweepGradient {
    /// The gradient between two angles in radians; `None` when they are the same and nothing is outside them.
    #[must_use]
    pub fn new(center: [f32; 2], [start, end]: [f32; 2], extend: Extend) -> Option<Self> {
        let (start, end) = (f64::from(start), f64::from(end));
        (start != end || extend == Extend::Pad).then_some(Self {
            center: center.map(f64::from),
            start,
            range: end - start,
            extend,
        })
    }

    /// The angle of a point of paint space, 0 to less than a turn; 0 at the center.
    fn angle(&self, [x, y]: [f32; 2]) -> f64 {
        let [center_x, center_y] = self.center;
        let (x, y) = (f64::from(x) - center_x, f64::from(y) - center_y);
        if x == 0.0 && y == 0.0 {
            return 0.0;
        }
        let angle = atan2(y, x);
        if angle < 0.0 {
            // The sum of a turn and a tiny angle rounds to the turn.
            (angle + TAU).min(TAU.next_down())
        } else {
            angle
        }
    }

    /// The parameter at a point of paint space, before the extend mode. It is not a number when the angles are the same.
    #[must_use]
    pub fn parameter(&self, point: [f32; 2]) -> f32 {
        ((self.angle(point) - self.start) / self.range) as f32
    }

    /// The gradient with its colors. `first` is the color of the first stop, which is not in the table when another one has the
    /// same offset.
    #[must_use]
    pub const fn shader<'a>(
        &self,
        space: PaintSpace,
        table: &'a GradientTable,
        first: [u8; 4],
    ) -> SweepShader<'a> {
        SweepShader {
            gradient: *self,
            space,
            table,
            first,
        }
    }
}

/// Draws a [`SweepGradient`].
#[derive(Debug, Clone, Copy)]
pub struct SweepShader<'a> {
    gradient: SweepGradient,
    space: PaintSpace,
    table: &'a GradientTable,
    first: [u8; 4],
}

impl Shader for SweepShader<'_> {
    fn shade(&self, _: &Kernels, x: i32, y: i32, pixels: &mut [[u8; 4]]) {
        let gradient = &self.gradient;
        for (x, pixel) in (x..).zip(pixels) {
            let point = self.space.map(x, y);
            *pixel = if gradient.range != 0.0 {
                self.table
                    .color(gradient.extend.map(gradient.parameter(point)))
            } else if gradient.angle(point) < gradient.start {
                self.first
            } else {
                self.table.at(LAST_INDEX)
            };
        }
    }
}
