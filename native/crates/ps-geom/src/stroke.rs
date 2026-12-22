//! Strokes to outlines (spec 25 section 4.6, FR-RAS-110, FR-DLS-026, T26.06.01), with the points of the managed `Stroker` in
//! the same order, bit for bit.
//!
//! The outline is made in the user space of the path, so that a stroke under a skew has the right shape, with a tolerance
//! that is 0.1 device pixels there ([`stroke_tolerance`]): half of it for the lines of the centerline and half for round
//! joins and caps. Its contours are closed and are filled with the non-zero rule: one around an open subpath, two around a
//! closed one. Vertices that come from flattening a curve get a round join whatever the style says; the corners of the path
//! get that of the style.
//!
//! A stroke of width 0 is a hairline (FR-DLS-028), which has no outline in user space.

use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::caps;
use crate::flatten::{Accuracy, TOLERANCE};
use crate::joins::{self, Corners, Line, Vector};
use crate::matrix::Matrix;
use crate::path::{Point, Segment};

/// The most lines of one curve of a centerline.
const MAX_STEPS: u32 = 4096;

/// The corner of a stroke.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum LineJoin {
    /// The outer sides extended until they meet, or a bevel when that is beyond the miter limit.
    Miter,
    /// An arc.
    Round,
    /// A straight line.
    Bevel,
}

/// The end of an open subpath.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum LineCap {
    /// At the end point.
    Flat,
    /// Half the width beyond the end point.
    Square,
    /// A half disk.
    Round,
}

/// The style of a solid stroke.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct StrokeStyle {
    /// The width, above 0.
    pub width: f32,
    /// The corners.
    pub join: LineJoin,
    /// The ends.
    pub cap: LineCap,
    /// The largest ratio of the length of a miter to the width.
    pub miter_limit: f32,
}

/// Why a stroke has no outline.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum StrokeError {
    /// The memory was refused.
    Budget(BudgetError),
    /// A point of the outline is beyond the range of `f32`; the managed stroker refuses it too.
    TooLarge,
}

impl From<BudgetError> for StrokeError {
    fn from(error: BudgetError) -> Self {
        Self::Budget(error)
    }
}

/// The numbers that joins and caps need.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Geometry {
    pub(crate) half_width: f64,
    pub(crate) join: LineJoin,
    pub(crate) miter_limit_squared: f64,
    pub(crate) tolerance: f64,
}

/// Closed contours, each of at least three points.
#[derive(Debug, Default)]
pub struct Outline {
    pub(crate) points: Buffer<Point>,
    /// The number of points of each contour.
    pub(crate) contours: Buffer<u32>,
}

impl Outline {
    /// An empty outline.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            points: Buffer::new(),
            contours: Buffer::new(),
        }
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.points.release(budget);
        self.contours.release(budget);
    }

    fn clear(&mut self) {
        self.points.clear();
        self.contours.clear();
    }

    /// The points of all contours.
    #[must_use]
    pub fn points(&self) -> &[Point] {
        &self.points
    }

    /// The number of points of each contour.
    #[must_use]
    pub fn contours(&self) -> &[u32] {
        &self.contours
    }

    /// The outline as a path.
    pub fn segments(&self) -> impl Iterator<Item = Segment> + Clone + '_ {
        let mut rest: &[Point] = &self.points;
        self.contours.iter().flat_map(move |&count| {
            let count = usize::try_from(count).unwrap_or(usize::MAX);
            let (contour, after) = rest.split_at_checked(count).unwrap_or((rest, &[]));
            rest = after;
            let points = contour.iter().enumerate().map(|(index, &point)| {
                if index == 0 {
                    Segment::MoveTo(point)
                } else {
                    Segment::LineTo(point)
                }
            });
            points.chain([Segment::Close])
        })
    }
}

/// Collects the points of a contour, without repeated ones.
#[derive(Debug)]
pub(crate) struct OutlineSink<'a> {
    outline: &'a mut Outline,
    /// The first point of the open contour.
    first: usize,
    budget: &'a Budget,
}

impl OutlineSink<'_> {
    pub(crate) fn add(&mut self, point: Vector) -> Result<(), StrokeError> {
        let point = point.map(|value| value as f32);
        if !point.iter().all(|value| value.is_finite()) {
            return Err(StrokeError::TooLarge);
        }
        let contour = self.outline.points.get(self.first..).unwrap_or_default();
        if contour.last() != Some(&point) {
            self.outline.points.push(self.budget, point)?;
        }
        Ok(())
    }

    /// Ends the contour; one of fewer than three points is dropped.
    fn close(&mut self) -> Result<(), StrokeError> {
        let points = &mut self.outline.points;
        let first = points.get(self.first).copied();
        let count = |points: &[Point]| points.len().saturating_sub(self.first);
        while count(points) > 1 && points.last().copied() == first {
            points.pop();
        }
        let count = count(points);
        if count < 3 {
            for _ in 0..count {
                points.pop();
            }
            return Ok(());
        }
        let count = u32::try_from(count).map_err(|_| BudgetError::Overflow)?;
        self.outline.contours.push(self.budget, count)?;
        self.first = self.outline.points.len();
        Ok(())
    }
}

/// The largest factor by which a matrix lengthens a vector.
fn largest_scale(matrix: &Matrix) -> f64 {
    let [a, b, c, d, _, _] = matrix.0.map(f64::from);
    let sum = (a * a) + (b * b) + (c * c) + (d * d);
    let determinant = (a * d) - (b * c);
    let difference = (sum * sum) - (4.0 * determinant * determinant);
    // A NaN stays one, as in the managed code.
    let root = if difference < 0.0 { 0.0 } else { difference }.sqrt();
    ((sum + root) / 2.0).sqrt()
}

/// Whether `Matrix3x2.Invert` of .NET gives finite entries; its arithmetic in `f32` decides.
fn has_finite_inverse(matrix: &Matrix) -> bool {
    let [m11, m12, m21, m22, dx, dy] = matrix.0;
    let determinant = (m11 * m22) - (m21 * m12);
    if determinant == 0.0 {
        return false;
    }
    let scale = 1.0 / determinant;
    [
        m22 * scale,
        -m12 * scale,
        -m21 * scale,
        m11 * scale,
        ((m21 * dy) - (dx * m22)) * scale,
        ((dx * m12) - (m11 * dy)) * scale,
    ]
    .iter()
    .all(|entry| entry.is_finite())
}

/// The distance in the space before a transform that is 0.1 pixels after it, where the transform enlarges most. `None` when
/// the transform cannot place a stroke: it has no finite inverse.
#[must_use]
pub fn stroke_tolerance(transform: &Matrix) -> Option<f32> {
    let scale = largest_scale(transform);
    if scale.is_nan() || scale <= 0.0 || scale.is_infinite() || !has_finite_inverse(transform) {
        return None;
    }
    let tolerance = (f64::from(TOLERANCE) / scale) as f32;
    (tolerance > 0.0 && tolerance.is_finite()).then_some(tolerance)
}

/// The buffers of the stroker, which a context keeps from path to path.
#[derive(Debug, Default)]
pub struct Stroker {
    corners: Corners,
    /// The subpath that is being read, without repeated points.
    polyline: Buffer<Point>,
}

/// One direction of a walk along a polyline.
#[derive(Clone, Copy)]
struct Walk<'a> {
    points: &'a [Point],
    is_reversed: bool,
}

impl<'a> Walk<'a> {
    fn points(self) -> impl Iterator<Item = Point> + Clone + 'a {
        let (points, is_reversed) = (self.points, self.is_reversed);
        let last = points.len().wrapping_sub(1);
        (0..points.len()).filter_map(move |index| {
            let index = if is_reversed {
                last.wrapping_sub(index)
            } else {
                index
            };
            points.get(index).copied()
        })
    }
}

impl Stroker {
    /// Empty buffers.
    #[must_use]
    pub fn new() -> Self {
        Self::default()
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.corners.release(budget);
        self.polyline.release(budget);
    }

    /// Replaces `outline` by that of a path under a style. `tolerance` is positive.
    ///
    /// # Errors
    ///
    /// [`StrokeError`]; the outline is incomplete then.
    pub fn stroke(
        &mut self,
        path: impl IntoIterator<Item = Segment> + Clone,
        style: &StrokeStyle,
        tolerance: f32,
        outline: &mut Outline,
        budget: &Budget,
    ) -> Result<(), StrokeError> {
        outline.clear();
        let half = tolerance * 0.5;
        let tolerance = if half > 0.0 { half } else { tolerance };
        let miter_limit = f64::from(style.miter_limit);
        let geometry = Geometry {
            half_width: f64::from(style.width) * 0.5,
            join: style.join,
            miter_limit_squared: miter_limit * miter_limit,
            tolerance: f64::from(tolerance),
        };
        let accuracy = Accuracy {
            tolerance,
            max_steps: MAX_STEPS,
        };
        self.corners.collect(path.clone(), &geometry, budget)?;
        let mut run = Run {
            corners: &self.corners,
            points: &mut self.polyline,
            cap: style.cap,
            geometry,
            budget,
            sink: OutlineSink {
                outline,
                first: 0,
                budget,
            },
        };
        run.points.clear();
        for segment in path {
            if let Segment::MoveTo(point) = segment {
                run.finish(false)?;
                run.points.push(budget, point)?;
                continue;
            }
            let Some(&current) = run.points.last() else {
                continue;
            };
            match segment {
                Segment::MoveTo(_) => {}
                Segment::LineTo(end) => run.add(end)?,
                Segment::QuadTo(p1, end) => {
                    accuracy.quadratic([current, p1, end], |point| run.add(point))?;
                }
                Segment::CubicTo(p1, p2, end) => {
                    accuracy.cubic([current, p1, p2, end], |point| run.add(point))?;
                }
                Segment::Close => run.finish(true)?,
            }
        }
        run.finish(false)
    }
}

/// The stroke of one subpath after the other.
struct Run<'a> {
    corners: &'a Corners,
    points: &'a mut Buffer<Point>,
    cap: LineCap,
    geometry: Geometry,
    budget: &'a Budget,
    sink: OutlineSink<'a>,
}

impl Run<'_> {
    fn add(&mut self, point: Point) -> Result<(), BudgetError> {
        if self.points.last() == Some(&point) {
            return Ok(());
        }
        self.points.push(self.budget, point)
    }

    /// Strokes the points and removes them.
    fn finish(&mut self, is_closed: bool) -> Result<(), StrokeError> {
        let first = self.points.first().copied();
        while is_closed && self.points.len() > 1 && self.points.last().copied() == first {
            self.points.pop();
        }
        let points: &[Point] = self.points;
        let forward = Walk {
            points,
            is_reversed: false,
        };
        let backward = Walk {
            points,
            is_reversed: true,
        };
        let (geometry, corners, sink) = (&self.geometry, self.corners, &mut self.sink);
        match points {
            [] => return Ok(()),
            &[point] => caps::dot(sink, self.cap, point, geometry)?,
            _ if is_closed => {
                walk_closed(forward, geometry, corners, sink)?;
                sink.close()?;
                walk_closed(backward, geometry, corners, sink)?;
            }
            _ => {
                for walk in [forward, backward] {
                    let (end, line) = walk_open(walk, geometry, corners, sink)?;
                    caps::cap(sink, self.cap, end, line.direction, geometry)?;
                }
            }
        }
        sink.close()?;
        self.points.clear();
        Ok(())
    }
}

/// The left side of an open polyline of at least two points; its last point and line.
fn walk_open(
    walk: Walk<'_>,
    geometry: &Geometry,
    corners: &Corners,
    sink: &mut OutlineSink<'_>,
) -> Result<(Point, Line), StrokeError> {
    let h = geometry.half_width;
    let beside = |point: Point, line: &Line| {
        let ([x, y], [dx, dy]) = (point.map(f64::from), line.direction);
        [x + (-dy * h), y + (dx * h)]
    };
    let mut points = walk.points();
    let first = points.next().unwrap_or_default();
    let mut vertex = points.next().unwrap_or_default();
    let mut line = Line::new(first, vertex);
    sink.add(beside(first, &line))?;
    for next in points {
        let after = Line::new(vertex, next);
        let is_corner = corners.contains(vertex);
        joins::vertex(sink, vertex, &line, &after, is_corner, geometry)?;
        (vertex, line) = (next, after);
    }
    sink.add(beside(vertex, &line))?;
    Ok((vertex, line))
}

/// The left side of a closed polyline of at least two points, with a join at each, the first one first.
fn walk_closed(
    walk: Walk<'_>,
    geometry: &Geometry,
    corners: &Corners,
    sink: &mut OutlineSink<'_>,
) -> Result<(), StrokeError> {
    let points = walk.points();
    let mut vertex = points.clone().next().unwrap_or_default();
    let last = points.clone().last().unwrap_or_default();
    let mut line = Line::new(last, vertex);
    for next in points.clone().skip(1).chain([vertex]) {
        let after = Line::new(vertex, next);
        let is_corner = corners.contains(vertex);
        joins::vertex(sink, vertex, &line, &after, is_corner, geometry)?;
        (vertex, line) = (next, after);
    }
    Ok(())
}
