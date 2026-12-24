//! Radial gradients between two circles (FR-RAS-132), as the managed `RadialGradientShader`.
//!
//! The circle at s has the center c0 + s (c1 - c0) and the radius r0 + s (r1 - r0). The color of a point is that of the largest
//! s whose circle has a radius of at least 0 and goes through the point; without one the pixel is transparent. With a = |c1 -
//! c0|^2 - (r1 - r0)^2 that is a root of a s^2 - 2 b s + c = 0. When a is negative one circle contains the other, and every
//! point has a color.

use ps_raster::Shader;
use ps_raster::simd::Kernels;

use crate::extend::Extend;
use crate::lut::GradientTable;
use crate::space::PaintSpace;

/// A circle.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Circle {
    /// The center.
    pub center: [f32; 2],
    /// The radius.
    pub radius: f32,
}

/// What two circles give.
#[derive(Debug, Clone, Copy)]
pub enum Radial {
    /// A gradient.
    Gradient(RadialGradient),
    /// The last color everywhere: the circles are one point.
    LastColor,
    /// Nothing: the circles are one circle with an area.
    Nothing,
}

/// The circles of a gradient.
#[derive(Debug, Clone, Copy)]
pub struct RadialGradient {
    focal: Circle,
    dx: f32,
    dy: f32,
    dr: f32,
    a: f32,
    r0_dr: f32,
    r0_squared: f32,
    extend: Extend,
}

impl Radial {
    /// The gradient from the circle `focal` to `outer`.
    #[must_use]
    pub fn new(focal: Circle, outer: Circle, extend: Extend) -> Self {
        let [focal_x, focal_y] = focal.center.map(f64::from);
        let [x, y] = outer.center.map(f64::from);
        let r0 = f64::from(focal.radius);
        let (dx, dy, dr) = (x - focal_x, y - focal_y, f64::from(outer.radius) - r0);
        if dx == 0.0 && dy == 0.0 && dr == 0.0 {
            return if outer.radius == 0.0 {
                Self::LastColor
            } else {
                Self::Nothing
            };
        }
        Self::Gradient(RadialGradient {
            focal,
            dx: dx as f32,
            dy: dy as f32,
            dr: dr as f32,
            a: (((dx * dx) + (dy * dy)) - (dr * dr)) as f32,
            r0_dr: (r0 * dr) as f32,
            r0_squared: (r0 * r0) as f32,
            extend,
        })
    }
}

impl RadialGradient {
    fn is_valid(&self, s: f32) -> bool {
        s.is_finite() && self.focal.radius + (s * self.dr) >= 0.0
    }

    /// The parameter at a point of paint space, before the extend mode; `None` when no circle goes through it.
    #[must_use]
    pub fn parameter(&self, [x, y]: [f32; 2]) -> Option<f32> {
        let [focal_x, focal_y] = self.focal.center;
        let (x, y) = (x - focal_x, y - focal_y);
        let b = ((x * self.dx) + (y * self.dy)) + self.r0_dr;
        let c = ((x * x) + (y * y)) - self.r0_squared;
        if self.a == 0.0 {
            let s = c / (2.0 * b);
            return (b != 0.0 && self.is_valid(s)).then_some(s);
        }
        let covers = self.a < 0.0;
        let or_covered = |s| (covers || self.is_valid(s)).then_some(s);
        let discriminant = (b * b) - (self.a * c);
        let discriminant = if discriminant >= 0.0 {
            discriminant
        } else if covers {
            // Rounding, or a coordinate that is not a number.
            0.0
        } else {
            return None;
        };
        let root = discriminant.sqrt();
        let k = if b >= 0.0 { b + root } else { b - root };
        if k == 0.0 {
            return or_covered(0.0);
        }
        let (first, second) = (k / self.a, c / k);
        let (larger, smaller) = if first >= second {
            (first, second)
        } else {
            (second, first)
        };
        if self.is_valid(larger) {
            return Some(larger);
        }
        or_covered(smaller)
    }

    /// The gradient with its colors.
    #[must_use]
    pub const fn shader<'a>(
        &self,
        space: PaintSpace,
        table: &'a GradientTable,
    ) -> RadialShader<'a> {
        RadialShader {
            gradient: *self,
            space,
            table,
        }
    }
}

/// Draws a [`RadialGradient`].
#[derive(Debug, Clone, Copy)]
pub struct RadialShader<'a> {
    gradient: RadialGradient,
    space: PaintSpace,
    table: &'a GradientTable,
}

impl Shader for RadialShader<'_> {
    fn shade(&self, _: &Kernels, x: i32, y: i32, pixels: &mut [[u8; 4]]) {
        for (x, pixel) in (x..).zip(pixels) {
            *pixel = match self.gradient.parameter(self.space.map(x, y)) {
                Some(s) => self.table.color(self.gradient.extend.map(s)),
                None => [0; 4],
            };
        }
    }
}
