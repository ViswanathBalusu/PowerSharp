//! Linear gradients (FR-RAS-131), as the managed `LinearGradientShader`.

use ps_raster::Shader;
use ps_raster::simd::kernels::LinearRow;
use ps_raster::simd::{Kernels, scalar};

use crate::extend::Extend;
use crate::lut::GradientTable;
use crate::space::PaintSpace;

/// The line of a gradient: t = ((p - s) . (e - s)) / |e - s|^2.
#[derive(Debug, Clone, Copy)]
pub struct LinearGradient {
    start: [f32; 2],
    axis: [f32; 2],
    length_squared: f32,
    extend: Extend,
}

impl LinearGradient {
    /// The gradient between two points; `None` when they are one point, where the last color is everywhere.
    #[must_use]
    pub fn new(start: [f32; 2], end: [f32; 2], extend: Extend) -> Option<Self> {
        let ([start_x, start_y], [end_x, end_y]) = (start.map(f64::from), end.map(f64::from));
        let (x, y) = (end_x - start_x, end_y - start_y);
        let length_squared = ((x * x) + (y * y)) as f32;
        (length_squared != 0.0).then_some(Self {
            start,
            axis: [x as f32, y as f32],
            length_squared,
            extend,
        })
    }

    /// The parameter at a point of paint space, before the extend mode.
    #[must_use]
    pub fn parameter(&self, point: [f32; 2]) -> f32 {
        scalar::parameter(point, self.start, self.axis, self.length_squared)
    }

    /// The gradient with its colors.
    #[must_use]
    pub const fn shader<'a>(
        &self,
        space: PaintSpace,
        table: &'a GradientTable,
    ) -> LinearShader<'a> {
        LinearShader {
            gradient: *self,
            space,
            table,
        }
    }
}

/// Draws a [`LinearGradient`].
#[derive(Debug, Clone, Copy)]
pub struct LinearShader<'a> {
    gradient: LinearGradient,
    space: PaintSpace,
    table: &'a GradientTable,
}

impl Shader for LinearShader<'_> {
    fn shade(&self, kernels: &Kernels, x: i32, y: i32, pixels: &mut [[u8; 4]]) {
        let LinearGradient {
            start,
            axis,
            length_squared,
            extend,
        } = self.gradient;
        let Some(table) = self.table.entries().first_chunk() else {
            return;
        };
        let row = LinearRow {
            from_device: self.space.matrix().0,
            start,
            axis,
            length_squared,
            extend,
            table,
            x,
            y,
        };
        (kernels.linear)(&row, pixels);
    }
}
