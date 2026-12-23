//! The edges of a path, clipped to a box of pixels and converted to fixed point (spec 25 section 6.3 steps 1 and 2,
//! FR-RAS-044, FR-RAS-045).
//!
//! The box is intersected with ±2^23 pixels, and an edge that leaves it is cut in `f64` first, so the conversion never
//! overflows. The part of an edge above, below or right of the box cannot touch one of its pixels and is dropped. The part
//! to the left still decides the winding of every pixel to its right and becomes a vertical edge on the left side.

use ps_geom::path::Edge;

use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::fixed::{MAX_COORDINATE, to_fixed};

/// A box of whole pixels; `right` and `bottom` are outside.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct PixelBox {
    /// The first column.
    pub left: i32,
    /// The first row.
    pub top: i32,
    /// The column after the last.
    pub right: i32,
    /// The row after the last.
    pub bottom: i32,
}

impl PixelBox {
    /// A box without pixels.
    pub const EMPTY: Self = Self {
        left: 0,
        top: 0,
        right: 0,
        bottom: 0,
    };

    /// The box of whole numbers in the range of `i32`; [`PixelBox::EMPTY`] when it has no pixels.
    #[must_use]
    pub fn from_edges([left, top, right, bottom]: [f64; 4]) -> Self {
        let pixels = Self {
            left: left as i32,
            top: top as i32,
            right: right as i32,
            bottom: bottom as i32,
        };
        if pixels.is_empty() {
            Self::EMPTY
        } else {
            pixels
        }
    }

    /// Whether the box has no pixels.
    #[must_use]
    pub const fn is_empty(&self) -> bool {
        self.right <= self.left || self.bottom <= self.top
    }

    /// The number of columns.
    #[must_use]
    pub fn width(&self) -> usize {
        usize::try_from(i64::from(self.right) - i64::from(self.left)).unwrap_or(0)
    }

    /// The number of rows.
    #[must_use]
    pub fn height(&self) -> usize {
        usize::try_from(i64::from(self.bottom) - i64::from(self.top)).unwrap_or(0)
    }

    /// The common pixels, or [`PixelBox::EMPTY`].
    #[must_use]
    pub fn intersect(&self, other: &Self) -> Self {
        let pixels = Self {
            left: self.left.max(other.left),
            top: self.top.max(other.top),
            right: self.right.min(other.right),
            bottom: self.bottom.min(other.bottom),
        };
        if self.is_empty() || other.is_empty() || pixels.is_empty() {
            Self::EMPTY
        } else {
            pixels
        }
    }

    /// The smallest box around both.
    #[must_use]
    pub fn union(&self, other: &Self) -> Self {
        if self.is_empty() {
            return *other;
        }
        if other.is_empty() {
            return *self;
        }
        Self {
            left: self.left.min(other.left),
            top: self.top.min(other.top),
            right: self.right.max(other.right),
            bottom: self.bottom.max(other.bottom),
        }
    }

    /// The box and `amount` more pixels on each side.
    #[must_use]
    pub const fn grown(&self, amount: i32) -> Self {
        Self {
            left: self.left.saturating_sub(amount),
            top: self.top.saturating_sub(amount),
            right: self.right.saturating_add(amount),
            bottom: self.bottom.saturating_add(amount),
        }
    }

    /// The box at another place.
    #[must_use]
    pub const fn moved(&self, x: i32, y: i32) -> Self {
        Self {
            left: self.left.saturating_add(x),
            top: self.top.saturating_add(y),
            right: self.right.saturating_add(x),
            bottom: self.bottom.saturating_add(y),
        }
    }
}

/// An edge in 24.8 fixed point; it is never horizontal.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct FixedEdge {
    /// The start.
    pub x0: i32,
    /// The start.
    pub y0: i32,
    /// The end.
    pub x1: i32,
    /// The end.
    pub y1: i32,
}

struct Bounds {
    left: f64,
    top: f64,
    right: f64,
    bottom: f64,
}

/// Replaces `output` by the clipped edges of a path, which must be finite and closed. A path of no area and one that lies
/// on one side of the box give no edges.
///
/// # Errors
///
/// The refusal of the budget or the allocator.
pub fn clip(
    edges: &[Edge],
    clip: &PixelBox,
    output: &mut Buffer<FixedEdge>,
    budget: &Budget,
) -> Result<(), BudgetError> {
    output.clear();
    let bounds = Bounds {
        left: f64::from(clip.left).max(-MAX_COORDINATE),
        top: f64::from(clip.top).max(-MAX_COORDINATE),
        right: f64::from(clip.right).min(MAX_COORDINATE),
        bottom: f64::from(clip.bottom).min(MAX_COORDINATE),
    };
    if bounds.left >= bounds.right
        || bounds.top >= bounds.bottom
        || is_outside(edges, &bounds)
        || is_collinear(edges)
    {
        return Ok(());
    }
    let mut clipper = Clipper {
        bounds,
        output,
        budget,
    };
    edges.iter().try_for_each(|edge| clipper.edge(edge))
}

/// Whether the whole path lies above, below, left or right of the box. Left of it, the parts of a closed path cancel.
fn is_outside(edges: &[Edge], bounds: &Bounds) -> bool {
    let mut low = [f64::INFINITY; 2];
    let mut high = [f64::NEG_INFINITY; 2];
    for point in edges.iter().flat_map(|edge| [edge.from, edge.to]) {
        for ((low, high), value) in low.iter_mut().zip(&mut high).zip(point.map(f64::from)) {
            *low = low.min(value);
            *high = high.max(value);
        }
    }
    let ([min_x, min_y], [max_x, max_y]) = (low, high);
    max_x <= bounds.left || min_x >= bounds.right || max_y <= bounds.top || min_y >= bounds.bottom
}

/// Whether all points lie on one line, so that the path has no area.
fn is_collinear(edges: &[Edge]) -> bool {
    let Some(first) = edges.first() else {
        return true;
    };
    let [origin_x, origin_y] = first.from.map(f64::from);
    let mut direction = None;
    for point in edges.iter().flat_map(|edge| [edge.from, edge.to]) {
        let [x, y] = point.map(f64::from);
        let (dx, dy) = (x - origin_x, y - origin_y);
        match direction {
            None if dx != 0.0 || dy != 0.0 => direction = Some((dx, dy)),
            Some((a, b)) if exact_product(a, dy) != exact_product(b, dx) => return false,
            _ => {}
        }
    }
    true
}

/// The product of two numbers as its rounded value and the error of the rounding (Dekker's algorithm). The pair is exact
/// for differences of `f32` values: neither the splitting overflows nor the error underflows. Two products are equal exactly
/// when their pairs are, which is the test that the managed code makes with fused operations.
fn exact_product(a: f64, b: f64) -> (f64, f64) {
    let split = |value: f64| {
        let scaled = value * 134_217_729.0;
        let high = scaled - (scaled - value);
        (high, value - high)
    };
    let product = a * b;
    let ((a_high, a_low), (b_high, b_low)) = (split(a), split(b));
    let error = ((a_high * b_high - product) + a_high * b_low + a_low * b_high) + a_low * b_low;
    (product, error)
}

/// `value` kept between `a` and `b`, which may come in either order.
fn between(a: f64, b: f64, value: f64) -> f64 {
    value.max(a.min(b)).min(a.max(b))
}

/// The parameter in (0, 1) at which the line from `from` to `to` passes `side`.
fn crossing(from: f64, to: f64, side: f64) -> Option<f64> {
    if from == to {
        return None;
    }
    let t = (side - from) / (to - from);
    (t > 0.0 && t < 1.0).then_some(t)
}

struct Clipper<'a> {
    bounds: Bounds,
    output: &'a mut Buffer<FixedEdge>,
    budget: &'a Budget,
}

impl Clipper<'_> {
    fn edge(&mut self, edge: &Edge) -> Result<(), BudgetError> {
        let Bounds {
            left,
            top,
            right,
            bottom,
        } = self.bounds;
        let [x0, y0] = edge.from.map(f64::from);
        let [x1, y1] = edge.to.map(f64::from);
        if y0 == y1 {
            return Ok(());
        }
        let is_inside = |x: f64, y: f64| (left..=right).contains(&x) && (top..=bottom).contains(&y);
        if is_inside(x0, y0) && is_inside(x1, y1) {
            return self.emit([x0, y0], [x1, y1]);
        }
        if y0.max(y1) <= top || y0.min(y1) >= bottom {
            return Ok(());
        }
        // Both cuts are computed from the original ends and kept between them, so rounding cannot reverse the edge.
        let (dx, dy) = (x1 - x0, y1 - y0);
        let cut = |x: f64, y: f64| {
            let side = if y < top {
                top
            } else if y > bottom {
                bottom
            } else {
                return [x, y];
            };
            [between(x0, x1, x0 + (dx * ((side - y0) / dy))), side]
        };
        self.columns(cut(x0, y0), cut(x1, y1))
    }

    /// Cuts a line within the rows of the box at the two sides of the box.
    fn columns(&mut self, from: [f64; 2], to: [f64; 2]) -> Result<(), BudgetError> {
        let ([px, py], [qx, qy]) = (from, to);
        let (left, right) = (self.bounds.left, self.bounds.right);
        let sides = if qx > px {
            [left, right]
        } else {
            [right, left]
        };
        let mut current = from;
        for side in sides {
            if let Some(t) = crossing(px, qx, side) {
                let cut = [side, between(py, qy, py + (t * (qy - py)))];
                self.piece(current, cut)?;
                current = cut;
            }
        }
        self.piece(current, to)
    }

    /// Adds a line that crosses neither side.
    fn piece(&mut self, from: [f64; 2], to: [f64; 2]) -> Result<(), BudgetError> {
        let ([xa, ya], [xb, yb]) = (from, to);
        let (left, right) = (self.bounds.left, self.bounds.right);
        let middle = 0.5 * (xa + xb);
        if middle >= right {
            Ok(())
        } else if middle < left {
            self.emit([left, ya], [left, yb])
        } else {
            self.emit(
                [between(left, right, xa), ya],
                [between(left, right, xb), yb],
            )
        }
    }

    fn emit(&mut self, from: [f64; 2], to: [f64; 2]) -> Result<(), BudgetError> {
        let ([x0, y0], [x1, y1]) = (from.map(to_fixed), to.map(to_fixed));
        if y0 == y1 {
            return Ok(());
        }
        self.output.push(self.budget, FixedEdge { x0, y0, x1, y1 })
    }
}

/// The part of `clip` that edges touch, given the first row for the smallest height and the row after the last for the
/// largest; `None` when it has no pixels.
pub(crate) fn rows(
    edges: &[FixedEdge],
    clip: &PixelBox,
    first_row: fn(i64) -> i64,
    end_row: fn(i64) -> i64,
) -> Option<PixelBox> {
    let ends = || {
        edges
            .iter()
            .filter(|edge| edge.y0 != edge.y1)
            .flat_map(|edge| [edge.y0, edge.y1])
    };
    let top = first_row(i64::from(ends().min()?)).max(i64::from(clip.top));
    let bottom = end_row(i64::from(ends().max()?)).min(i64::from(clip.bottom));
    if top >= bottom || clip.left >= clip.right {
        return None;
    }
    Some(PixelBox {
        left: clip.left,
        top: i32::try_from(top).ok()?,
        right: clip.right,
        bottom: i32::try_from(bottom).ok()?,
    })
}
