//! The part of a dashed stroke that is outlined (FR-RAS-381, T25.15.05), as the managed `DashClip`.
//!
//! A path that is much longer than the picture can have a million dashes. Those that cannot reach the drawn pixels are left out
//! before they are outlined, so that the outline stays small. The pattern still runs over the whole path, so the dashes that
//! are kept are the same, point for point.

use crate::matrix::Matrix;
use crate::path::Point;

/// The most dashes of a subpath that keeps them all: their outlines are small, and a whole outline can be used again at another
/// place of the page.
pub(crate) const MIN_DASHES: f64 = 1024.0;

/// Points are kept as `f32`, so that a dash may lie this part of its coordinates beside its place; more than ten times the
/// rounding of an `f32`.
const ROUNDING: f64 = 1e-6;

/// A rectangle in the space of a path outside which dashes cannot reach the drawn pixels.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct DashClip {
    left: f64,
    top: f64,
    right: f64,
    bottom: f64,
}

impl DashClip {
    /// A rectangle by its left, top, right and bottom edges.
    #[must_use]
    pub const fn new([left, top, right, bottom]: [f64; 4]) -> Self {
        Self {
            left,
            top,
            right,
            bottom,
        }
    }

    /// The rectangle, in the space before a transform, of a box of pixels. `reach` is how far, in pixels, an outline that is
    /// made in device space goes from its path; one that is made before the transform is added by the stroker. `None` when the
    /// transform has no finite inverse.
    #[must_use]
    pub fn of_pixels(pixels: [i32; 4], reach: f64, transform: &Matrix) -> Option<Self> {
        // Two more pixels for the rounding of the coordinates to the grid of the coverage.
        let pixels = Self::new(pixels.map(f64::from)).grow(reach + 2.0);
        let [m11, m12, m21, m22, dx, dy] = transform.0.map(f64::from);
        let determinant = (m11 * m22) - (m12 * m21);
        if determinant == 0.0 || !determinant.is_finite() {
            return None;
        }
        let mut clip = Self::new([
            f64::INFINITY,
            f64::INFINITY,
            f64::NEG_INFINITY,
            f64::NEG_INFINITY,
        ]);
        for x in [pixels.left, pixels.right] {
            for y in [pixels.top, pixels.bottom] {
                let (x, y) = (x - dx, y - dy);
                let user_x = ((x * m22) - (y * m21)) / determinant;
                let user_y = ((y * m11) - (x * m12)) / determinant;
                if !(user_x.is_finite() && user_y.is_finite()) {
                    return None;
                }
                clip.left = clip.left.min(user_x);
                clip.top = clip.top.min(user_y);
                clip.right = clip.right.max(user_x);
                clip.bottom = clip.bottom.max(user_y);
            }
        }
        Some(clip)
    }

    /// The rectangle with every side moved outward by a distance and by the rounding of its coordinates.
    #[must_use]
    pub(crate) fn grow(&self, distance: f64) -> Self {
        let edges = [self.left, self.top, self.right, self.bottom];
        let largest = edges
            .into_iter()
            .fold(0.0_f64, |largest, edge| largest.max(edge.abs()));
        let by = distance + ((largest + distance) * ROUNDING);
        Self {
            left: self.left - by,
            top: self.top - by,
            right: self.right + by,
            bottom: self.bottom + by,
        }
    }

    /// Whether the bounds of points lie outside; never for points that are no numbers.
    #[must_use]
    pub(crate) fn is_outside(&self, points: &[Point]) -> bool {
        let all = |is_beyond: &dyn Fn(f64, f64) -> bool| {
            points
                .iter()
                .all(|&[x, y]| is_beyond(f64::from(x), f64::from(y)))
        };
        all(&|x, _| x < self.left)
            || all(&|x, _| x > self.right)
            || all(&|_, y| y < self.top)
            || all(&|_, y| y > self.bottom)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_pixels_go_back_through_the_transform() {
        let transform = Matrix([2.0, 0.0, 0.0, 4.0, 10.0, 20.0]);

        let clip = DashClip::of_pixels([10, 20, 110, 220], 1.0, &transform).unwrap();

        // Three pixels more on each side, and a little for the rounding.
        let expected = [-1.5, -0.75, 51.5, 50.75];
        let actual = [clip.left, clip.top, clip.right, clip.bottom];
        for (actual, expected) in actual.into_iter().zip(expected) {
            assert!((actual - expected).abs() < 1e-3, "{clip:?}");
        }
        assert!(actual_is_larger(&clip, expected));
    }

    fn actual_is_larger(clip: &DashClip, [left, top, right, bottom]: [f64; 4]) -> bool {
        clip.left < left && clip.top < top && clip.right > right && clip.bottom > bottom
    }

    #[test]
    fn a_transform_without_an_inverse_gives_no_clip() {
        for matrix in [
            [1.0, 2.0, 2.0, 4.0, 0.0, 0.0],
            [f32::NAN, 0.0, 0.0, 1.0, 0.0, 0.0],
            [1.0, 0.0, 0.0, 1.0, f32::INFINITY, 0.0],
        ] {
            assert_eq!(
                DashClip::of_pixels([0, 0, 9, 9], 0.0, &Matrix(matrix)),
                None
            );
        }
    }

    #[test]
    fn only_points_beyond_one_side_are_outside() {
        let clip = DashClip::new([0.0, 0.0, 10.0, 10.0]);

        assert!(clip.is_outside(&[[-2.0, 5.0], [-1.0, 20.0]]));
        assert!(clip.is_outside(&[[-2.0, 11.0], [20.0, 12.0]]));
        // The line goes across a corner of the rectangle or around it; the bounds do not tell.
        assert!(!clip.is_outside(&[[-2.0, 5.0], [5.0, 20.0]]));
        assert!(!clip.is_outside(&[[-2.0, 5.0], [20.0, 5.0]]));
        assert!(!clip.is_outside(&[[-2.0, 5.0], [f32::NAN, 5.0]]));
        assert!(!clip.is_outside(&[[10.0, 10.0]]), "on the edge");
    }
}
