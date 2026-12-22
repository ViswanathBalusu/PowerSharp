//! Paths to device-space edges (spec 25 section 6.2, FR-RAS-040, T26.05.02), bit-identical to the managed
//! `DeviceFlattener`.
//!
//! The control points are mapped to device space first. A curve becomes `n` lines between the points at the parameters
//! `i / n`, where Wang's formula gives the smallest `n` that keeps them within [`TOLERANCE`] of the curve. The points are
//! evaluated in `f64` by de Casteljau's steps; the last one is the end point itself.
//!
//! Coordinates may be infinite here (a transform can overflow) and the consumer refuses them; finite ones beyond the range
//! of the fixed-point format are clipped by `ps_raster::edges` together with the clip box (FR-RAS-044).

use crate::matrix::Matrix;
use crate::path::{Edge, Point, Segment};

/// The largest distance between a curve and its lines in device pixels.
pub const TOLERANCE: f32 = 0.1;

/// The most lines of one curve.
pub const MAX_STEPS: u32 = 1024;

/// How close the lines of a curve are to it.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Accuracy {
    /// The largest distance.
    pub(crate) tolerance: f32,
    /// The most lines, which may exceed the distance.
    pub(crate) max_steps: u32,
}

const DEVICE: Accuracy = Accuracy {
    tolerance: TOLERANCE,
    max_steps: MAX_STEPS,
};

/// The number of lines of a quadratic curve.
#[must_use]
pub fn quadratic_steps(p0: Point, p1: Point, p2: Point) -> u32 {
    DEVICE.quadratic_steps(p0, p1, p2)
}

/// The number of lines of a cubic curve.
#[must_use]
pub fn cubic_steps(p0: Point, p1: Point, p2: Point, p3: Point) -> u32 {
    DEVICE.cubic_steps(p0, p1, p2, p3)
}

impl Accuracy {
    fn quadratic_steps(self, p0: Point, p1: Point, p2: Point) -> u32 {
        self.steps(0.25, second_difference(p0, p1, p2))
    }

    fn cubic_steps(self, p0: Point, p1: Point, p2: Point, p3: Point) -> u32 {
        let first = second_difference(p0, p1, p2);
        let second = second_difference(p1, p2, p3);
        // `f64::max` would drop a NaN.
        let largest = if first.is_nan() || first > second {
            first
        } else {
            second
        };
        self.steps(0.75, largest)
    }

    fn steps(self, factor: f64, difference: f64) -> u32 {
        let n = (factor * difference / f64::from(self.tolerance))
            .sqrt()
            .ceil();
        if n.is_nan() || difference.is_infinite() {
            return 1;
        }
        // The conversion saturates.
        (n as u32).clamp(1, self.max_steps)
    }

    /// Passes the ends of the lines of a quadratic curve to `sink`.
    pub(crate) fn quadratic<E>(
        self,
        [p0, p1, p2]: [Point; 3],
        mut sink: impl FnMut(Point) -> Result<(), E>,
    ) -> Result<(), E> {
        let n = self.quadratic_steps(p0, p1, p2);
        let [a, b, c] = [p0, p1, p2].map(|point| point.map(f64::from));
        for i in 1..n {
            let t = f64::from(i) / f64::from(n);
            let point = lerp(lerp(a, b, t), lerp(b, c, t), t);
            sink(point.map(|value| value as f32))?;
        }
        sink(p2)
    }

    /// Passes the ends of the lines of a cubic curve to `sink`.
    pub(crate) fn cubic<E>(
        self,
        [p0, p1, p2, p3]: [Point; 4],
        mut sink: impl FnMut(Point) -> Result<(), E>,
    ) -> Result<(), E> {
        let n = self.cubic_steps(p0, p1, p2, p3);
        let [a, b, c, d] = [p0, p1, p2, p3].map(|point| point.map(f64::from));
        for i in 1..n {
            let t = f64::from(i) / f64::from(n);
            let (ab, bc, cd) = (lerp(a, b, t), lerp(b, c, t), lerp(c, d, t));
            let point = lerp(lerp(ab, bc, t), lerp(bc, cd, t), t);
            sink(point.map(|value| value as f32))?;
        }
        sink(p3)
    }
}

/// The length of p0 - 2 * p1 + p2.
fn second_difference(p0: Point, p1: Point, p2: Point) -> f64 {
    let ([x0, y0], [x1, y1], [x2, y2]) = (p0.map(f64::from), p1.map(f64::from), p2.map(f64::from));
    let dx = (x0 - (2.0 * x1)) + x2;
    let dy = (y0 - (2.0 * y1)) + y2;
    ((dx * dx) + (dy * dy)).sqrt()
}

/// The point at `t` of the line from `a` to `b`.
fn lerp(a: [f64; 2], b: [f64; 2], t: f64) -> [f64; 2] {
    let ([ax, ay], [bx, by]) = (a, b);
    [ax + ((bx - ax) * t), ay + ((by - ay) * t)]
}

/// Passes the edges of a path in device space to `sink`, in drawing order. Every subpath is closed, with its closing edge
/// last. An edge of no length is left out, and so is a segment before the first `MoveTo`.
///
/// # Errors
///
/// The first error of `sink`.
pub fn flatten<E>(
    segments: impl IntoIterator<Item = Segment>,
    transform: &Matrix,
    sink: impl FnMut(Edge) -> Result<(), E>,
) -> Result<(), E> {
    let identity = transform.is_identity();
    let map = |point| {
        if identity {
            point
        } else {
            transform.map(point)
        }
    };
    let mut pen = Pen {
        start: None,
        current: [0.0; 2],
        sink,
    };
    for segment in segments {
        match segment {
            Segment::MoveTo(point) => {
                pen.close()?;
                pen.start = Some(map(point));
                pen.current = map(point);
            }
            _ if pen.start.is_none() => {}
            Segment::LineTo(point) => pen.line(map(point))?,
            Segment::QuadTo(p1, p2) => pen.quadratic(map(p1), map(p2))?,
            Segment::CubicTo(p1, p2, p3) => pen.cubic(map(p1), map(p2), map(p3))?,
            Segment::Close => pen.close()?,
        }
    }
    pen.close()
}

struct Pen<F> {
    /// The start of the open subpath.
    start: Option<Point>,
    current: Point,
    sink: F,
}

impl<E, F: FnMut(Edge) -> Result<(), E>> Pen<F> {
    fn line(&mut self, to: Point) -> Result<(), E> {
        let from = core::mem::replace(&mut self.current, to);
        // An edge with a NaN is unequal and is kept, so that the consumer sees it.
        if from == to {
            return Ok(());
        }
        (self.sink)(Edge { from, to })
    }

    fn close(&mut self) -> Result<(), E> {
        match self.start.take() {
            Some(start) => self.line(start),
            None => Ok(()),
        }
    }

    fn quadratic(&mut self, p1: Point, p2: Point) -> Result<(), E> {
        DEVICE.quadratic([self.current, p1, p2], |point| self.line(point))
    }

    fn cubic(&mut self, p1: Point, p2: Point, p3: Point) -> Result<(), E> {
        DEVICE.cubic([self.current, p1, p2, p3], |point| self.line(point))
    }
}
