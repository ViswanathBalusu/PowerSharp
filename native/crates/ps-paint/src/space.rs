//! From device pixels to the space in which a paint is defined (spec 25 section 6.5, FR-RAS-131), as the managed
//! `PaintSpaceMapper`.

use ps_geom::matrix::Matrix;

/// The transform between the space of a paint and device pixels.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct PaintSpace {
    to_device: Matrix,
    from_device: Matrix,
}

impl PaintSpace {
    /// The space of a paint with a transform of its own that is used under the current transform. `None` when it has no
    /// inverse; nothing is drawn then.
    #[must_use]
    pub fn new(paint: &Matrix, current: &Matrix) -> Option<Self> {
        let to_device = paint.compose(current);
        if !to_device.is_finite() {
            return None;
        }
        Some(Self {
            to_device,
            from_device: to_device.inverse()?,
        })
    }

    /// The transform from paint space to device pixels.
    #[must_use]
    pub const fn to_device(&self) -> &Matrix {
        &self.to_device
    }

    /// The point of paint space at the center of a pixel, in `f32` operations of a fixed order.
    #[must_use]
    pub fn map(&self, x: i32, y: i32) -> [f32; 2] {
        let [m11, m12, m21, m22, dx, dy] = self.from_device.0;
        let (x, y) = (x as f32 + 0.5, y as f32 + 0.5);
        [(dx + (x * m11)) + (y * m21), (dy + (x * m12)) + (y * m22)]
    }
}
