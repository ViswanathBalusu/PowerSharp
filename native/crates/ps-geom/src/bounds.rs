//! Rectangles and the tight bounds of paths, with the rounding of the managed `RectangleF`, `PathBounds` and
//! `Affine.TransformBounds`: the bounds of a clip decide which pixels its mask has.

use crate::matrix::Matrix;
use crate::path::{Point, Segment};

/// A rectangle by its corner and its size. The right and the bottom side are sums in `f32`, as in the managed code.
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct Rect {
    /// The left side.
    pub x: f32,
    /// The top side.
    pub y: f32,
    /// The width.
    pub width: f32,
    /// The height.
    pub height: f32,
}

impl Rect {
    /// The rectangle without area at the origin.
    pub const EMPTY: Self = Self {
        x: 0.0,
        y: 0.0,
        width: 0.0,
        height: 0.0,
    };

    /// Whether the rectangle has no area; a NaN size has none.
    #[must_use]
    pub fn is_empty(&self) -> bool {
        !(self.width > 0.0 && self.height > 0.0)
    }

    /// Whether every number is finite.
    #[must_use]
    pub fn is_finite(&self) -> bool {
        [self.x, self.y, self.width, self.height]
            .iter()
            .all(|value| value.is_finite())
    }

    /// The common area, or [`Rect::EMPTY`].
    #[must_use]
    pub fn intersect(&self, other: &Self) -> Self {
        let (right, bottom) = (self.x + self.width, self.y + self.height);
        let (other_right, other_bottom) = (other.x + other.width, other.y + other.height);
        let overlaps = !self.is_empty()
            && !other.is_empty()
            && self.x < other_right
            && other.x < right
            && self.y < other_bottom
            && other.y < bottom;
        if !overlaps {
            return Self::EMPTY;
        }
        let (x, y) = (self.x.max(other.x), self.y.max(other.y));
        Self {
            x,
            y,
            width: right.min(other_right) - x,
            height: bottom.min(other_bottom) - y,
        }
    }

    /// The left, top, right and bottom side of the rectangle under a matrix, in `f64`.
    #[must_use]
    pub fn transformed_edges(&self, matrix: &Matrix) -> [f64; 4] {
        let [m11, m12, m21, m22, dx, dy] = matrix.0.map(f64::from);
        let (left, top) = (f64::from(self.x), f64::from(self.y));
        let (right, bottom) = (left + f64::from(self.width), top + f64::from(self.height));
        let corners = [(left, top), (right, top), (right, bottom), (left, bottom)]
            .map(|(x, y)| [(x * m11) + (y * m21) + dx, (x * m12) + (y * m22) + dy]);
        let [[x0, y0], [x1, y1], [x2, y2], [x3, y3]] = corners;
        [
            x0.min(x1).min(x2.min(x3)),
            y0.min(y1).min(y2.min(y3)),
            x0.max(x1).max(x2.max(x3)),
            y0.max(y1).max(y2.max(y3)),
        ]
    }

    /// The bounds of the rectangle under a matrix.
    #[must_use]
    pub fn transformed(&self, matrix: &Matrix) -> Self {
        let [left, top, right, bottom] = self.transformed_edges(matrix);
        Self {
            x: left as f32,
            y: top as f32,
            width: (right - left) as f32,
            height: (bottom - top) as f32,
        }
    }
}

/// The smallest box around points, which grows as they come.
#[derive(Debug, Clone, Copy)]
pub struct BoundsBuilder {
    low: [f64; 2],
    high: [f64; 2],
}

impl Default for BoundsBuilder {
    fn default() -> Self {
        Self::new()
    }
}

impl BoundsBuilder {
    /// A box around nothing.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            low: [f64::INFINITY; 2],
            high: [f64::NEG_INFINITY; 2],
        }
    }

    /// Includes a point.
    pub fn add(&mut self, point: Point) {
        let [x, y] = point.map(f64::from);
        self.add_x(x);
        self.add_y(y);
    }

    fn add_x(&mut self, x: f64) {
        let ([low, _], [high, _]) = (&mut self.low, &mut self.high);
        *low = low.min(x);
        *high = high.max(x);
    }

    fn add_y(&mut self, y: f64) {
        let ([_, low], [_, high]) = (&mut self.low, &mut self.high);
        *low = low.min(y);
        *high = high.max(y);
    }

    /// The box, rounded outward; [`Rect::EMPTY`] when nothing was added.
    #[must_use]
    pub fn rect(&self) -> Rect {
        let ([left, top], [right, bottom]) = (self.low, self.high);
        if left > right {
            return Rect::EMPTY;
        }
        let (x, y) = (round_down(left), round_down(top));
        Rect {
            x,
            y,
            width: extent(x, round_up(right)),
            height: extent(y, round_up(bottom)),
        }
    }
}

fn round_down(value: f64) -> f32 {
    let rounded = value as f32;
    if f64::from(rounded) > value {
        rounded.next_down()
    } else {
        rounded
    }
}

fn round_up(value: f64) -> f32 {
    let rounded = value as f32;
    if f64::from(rounded) < value {
        rounded.next_up()
    } else {
        rounded
    }
}

/// The size that reaches `high` when it is added to `low`.
fn extent(low: f32, high: f32) -> f32 {
    let mut extent = (f64::from(high) - f64::from(low)) as f32;
    while low + extent < high {
        extent = extent.next_up();
    }
    extent
}

/// The bounds of a path from its end points and the extrema of its curves. Lines and closes add nothing beyond them.
#[must_use]
pub fn path_bounds(segments: impl IntoIterator<Item = Segment>) -> Rect {
    let mut bounds = BoundsBuilder::new();
    let mut current = [0.0; 2];
    for segment in segments {
        match segment {
            Segment::MoveTo(end) | Segment::LineTo(end) => current = end,
            Segment::QuadTo(p1, end) => {
                let [[x0, y0], [x1, y1], [x2, y2]] = [current, p1, end].map(|p| p.map(f64::from));
                quadratic_extremum([x0, x1, x2], |x| bounds.add_x(x));
                quadratic_extremum([y0, y1, y2], |y| bounds.add_y(y));
                current = end;
            }
            Segment::CubicTo(p1, p2, end) => {
                let [[x0, y0], [x1, y1], [x2, y2], [x3, y3]] =
                    [current, p1, p2, end].map(|p| p.map(f64::from));
                cubic_extrema([x0, x1, x2, x3], |x| bounds.add_x(x));
                cubic_extrema([y0, y1, y2, y3], |y| bounds.add_y(y));
                current = end;
            }
            Segment::Close => continue,
        }
        bounds.add(current);
    }
    bounds.rect()
}

fn is_inside(t: f64) -> bool {
    t > 0.0 && t < 1.0
}

fn quadratic_extremum([p0, p1, p2]: [f64; 3], mut add: impl FnMut(f64)) {
    let denominator = p0 - (2.0 * p1) + p2;
    if denominator == 0.0 {
        return;
    }
    let t = (p0 - p1) / denominator;
    if is_inside(t) {
        let u = 1.0 - t;
        add((u * u * p0) + (2.0 * u * t * p1) + (t * t * p2));
    }
}

fn cubic_extrema([p0, p1, p2, p3]: [f64; 4], mut add: impl FnMut(f64)) {
    // The derivative is a t^2 + b t + c; q avoids the cancellation when a or c is small.
    let a = 3.0 * (-p0 + (3.0 * p1) - (3.0 * p2) + p3);
    let b = 6.0 * (p0 - (2.0 * p1) + p2);
    let c = 3.0 * (p1 - p0);
    let roots = if a == 0.0 {
        if b == 0.0 {
            return;
        }
        [Some(-c / b), None]
    } else {
        let discriminant = (b * b) - (4.0 * a * c);
        if discriminant < 0.0 {
            return;
        }
        let root = discriminant.sqrt();
        let q = -0.5 * if b >= 0.0 { b + root } else { b - root };
        [Some(q / a), (q != 0.0).then(|| c / q)]
    };
    for t in roots.into_iter().flatten().filter(|&t| is_inside(t)) {
        let u = 1.0 - t;
        add((u * u * u * p0) + (3.0 * u * u * t * p1) + (3.0 * u * t * t * p2) + (t * t * t * p3));
    }
}
