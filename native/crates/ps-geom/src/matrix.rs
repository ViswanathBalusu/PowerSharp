//! Affine transforms with the rounding of the managed code (spec 26 FR-NAT-151, T26.05.02).
//!
//! The order of the operations is part of the contract, because it decides the last bit; nothing here is fused.

use crate::path::Point;

/// The least determinant of a matrix with an inverse.
const SINGULAR_DETERMINANT: f64 = 1e-12;

/// The matrix (m11, m12, m21, m22, dx, dy) of row vectors: x' = x * m11 + y * m21 + dx, y' = x * m12 + y * m22 + dy.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Matrix(pub [f32; 6]);

impl Matrix {
    /// The transform that changes nothing.
    pub const IDENTITY: Self = Self([1.0, 0.0, 0.0, 1.0, 0.0, 0.0]);

    /// Whether the transform is the identity.
    #[must_use]
    pub fn is_identity(&self) -> bool {
        *self == Self::IDENTITY
    }

    /// The transform that applies `self` and then `next`, in the `f32` operations of `Matrix3x2.Multiply`.
    #[must_use]
    pub fn then(&self, next: &Self) -> Self {
        let [a11, a12, a21, a22, ax, ay] = self.0;
        let [b11, b12, b21, b22, bx, by] = next.0;
        Self([
            (a11 * b11) + (a12 * b21),
            (a11 * b12) + (a12 * b22),
            (a21 * b11) + (a22 * b21),
            (a21 * b12) + (a22 * b22),
            (ax * b11) + (ay * b21) + bx,
            (ax * b12) + (ay * b22) + by,
        ])
    }

    /// The transform that applies `self` and then `next`, computed in `f64` and rounded once, as the managed `PaintSpace.Compose`.
    #[must_use]
    pub fn compose(&self, next: &Self) -> Self {
        let [a11, a12, a21, a22, ax, ay] = self.0.map(f64::from);
        let [b11, b12, b21, b22, bx, by] = next.0.map(f64::from);
        Self(
            [
                (a11 * b11) + (a12 * b21),
                (a11 * b12) + (a12 * b22),
                (a21 * b11) + (a22 * b21),
                (a21 * b12) + (a22 * b22),
                (ax * b11) + (ay * b21) + bx,
                (ax * b12) + (ay * b22) + by,
            ]
            .map(|value| value as f32),
        )
    }

    /// The transform that undoes this one, as the managed `Affine.TryInvert`; `None` when the determinant is below 1e-12 or an
    /// entry is beyond the range of `f32`.
    #[must_use]
    pub fn inverse(&self) -> Option<Self> {
        let [a, b, c, d, e, f] = self.0.map(f64::from);
        let determinant = (a * d) - (b * c);
        if determinant.is_nan() || determinant.abs() < SINGULAR_DETERMINANT {
            return None;
        }
        // The sums with 0 turn a negative zero into a positive one.
        let entries = [
            d / determinant,
            (0.0 - b) / determinant,
            (0.0 - c) / determinant,
            a / determinant,
            ((c * f) - (d * e)) / determinant,
            ((b * e) - (a * f)) / determinant,
        ];
        let inverse = Self(entries.map(|entry| (entry + 0.0) as f32));
        inverse.is_finite().then_some(inverse)
    }

    /// Whether every entry is finite.
    #[must_use]
    pub fn is_finite(&self) -> bool {
        self.0.iter().all(|value| value.is_finite())
    }

    /// Maps a point as the managed flattener does: in `f64`, rounded to `f32` once.
    #[must_use]
    pub fn map(&self, point: Point) -> Point {
        let [m11, m12, m21, m22, dx, dy] = self.0.map(f64::from);
        let [x, y] = point.map(f64::from);
        [
            (((x * m11) + (y * m21)) + dx) as f32,
            (((x * m12) + (y * m22)) + dy) as f32,
        ]
    }
}
