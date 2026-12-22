//! Path segments and edges.

/// A point (x, y).
pub type Point = [f32; 2];

/// One verb of a path with its points. A subpath starts with `MoveTo`.
#[derive(Debug, Clone, Copy, PartialEq)]
pub enum Segment {
    /// Starts a subpath.
    MoveTo(Point),
    /// A line to the point.
    LineTo(Point),
    /// A quadratic Bézier curve: the control point and the end.
    QuadTo(Point, Point),
    /// A cubic Bézier curve: the control points and the end.
    CubicTo(Point, Point, Point),
    /// Ends the subpath with a line to its start.
    Close,
}

/// A straight edge with a direction, which decides the winding.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Edge {
    /// The start.
    pub from: Point,
    /// The end.
    pub to: Point,
}

impl Edge {
    /// Whether all four coordinates are finite.
    #[must_use]
    pub fn is_finite(&self) -> bool {
        let [x0, y0] = self.from;
        let [x1, y1] = self.to;
        x0.is_finite() && y0.is_finite() && x1.is_finite() && y1.is_finite()
    }
}
