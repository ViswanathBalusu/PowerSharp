//! Gradients from a rectangle to the rectangle around it (FR-RAS-133), as the managed `RectGradientShader`.

use ps_geom::bounds::Rect;
use ps_raster::Shader;
use ps_raster::simd::Kernels;

use crate::lut::GradientTable;
use crate::space::PaintSpace;

/// One axis: the sides of the focus, and the room between each of them and the bounds.
#[derive(Debug, Clone, Copy)]
struct Axis {
    focus: [f32; 2],
    room: [f32; 2],
}

impl Axis {
    fn new(focus: f32, focus_size: f32, bounds: f32, bounds_size: f32) -> Self {
        let low = f64::from(focus);
        let high = low + f64::from(focus_size);
        let bounds_low = f64::from(bounds);
        let bounds_high = bounds_low + f64::from(bounds_size);
        Self {
            focus: [low as f32, high as f32],
            room: [(low - bounds_low) as f32, (bounds_high - high) as f32],
        }
    }

    /// 0 in the focus, else the part of the room that lies between, at most 1. It is 1 where there is no room.
    fn ratio(&self, value: f32) -> f32 {
        let ([low, high], [room_low, room_high]) = (self.focus, self.room);
        let (distance, room) = if value < low {
            (low - value, room_low)
        } else if value > high {
            (value - high, room_high)
        } else {
            return 0.0;
        };
        if room > 0.0 {
            // `min` gives 1 for a NaN.
            (distance / room).min(1.0)
        } else {
            1.0
        }
    }
}

/// The two rectangles.
#[derive(Debug, Clone, Copy)]
pub struct RectGradient {
    x: Axis,
    y: Axis,
}

impl RectGradient {
    /// The gradient from `focus` to `bounds`.
    #[must_use]
    pub fn new(focus: &Rect, bounds: &Rect) -> Self {
        Self {
            x: Axis::new(focus.x, focus.width, bounds.x, bounds.width),
            y: Axis::new(focus.y, focus.height, bounds.y, bounds.height),
        }
    }

    /// The parameter at a point of paint space, 0 to 1.
    #[must_use]
    pub fn parameter(&self, [x, y]: [f32; 2]) -> f32 {
        let (x, y) = (self.x.ratio(x), self.y.ratio(y));
        if x >= y { x } else { y }
    }

    /// The gradient with its colors.
    #[must_use]
    pub const fn shader<'a>(&self, space: PaintSpace, table: &'a GradientTable) -> RectShader<'a> {
        RectShader {
            gradient: *self,
            space,
            table,
        }
    }
}

/// Draws a [`RectGradient`].
#[derive(Debug, Clone, Copy)]
pub struct RectShader<'a> {
    gradient: RectGradient,
    space: PaintSpace,
    table: &'a GradientTable,
}

impl Shader for RectShader<'_> {
    fn shade(&self, _: &Kernels, x: i32, y: i32, pixels: &mut [[u8; 4]]) {
        for (x, pixel) in (x..).zip(pixels) {
            *pixel = self
                .table
                .color(self.gradient.parameter(self.space.map(x, y)));
        }
    }
}
