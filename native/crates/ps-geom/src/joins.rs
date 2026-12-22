//! What a stroke does at a vertex of its centerline, and which vertices are corners, as the managed `StrokeJoins` and
//! `StrokeCorners`. The order of the operations is that of the managed code: the results are compared bit for bit.

use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::path::{Point, Segment};
use crate::stroke::{Geometry, LineJoin, OutlineSink, StrokeError};

/// A direction or a point in `f64`.
pub(crate) type Vector = [f64; 2];

/// An arc of at most 90 degrees has at most 2^12 chords.
const MAX_ARC_DEPTH: u32 = 12;

/// A segment of the centerline: its unit direction and its length.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Line {
    pub(crate) direction: Vector,
    pub(crate) length: f64,
}

impl Line {
    /// The line between two different points.
    pub(crate) fn new(from: Point, to: Point) -> Self {
        let ([x0, y0], [x1, y1]) = (from.map(f64::from), to.map(f64::from));
        let (x, y) = (x1 - x0, y1 - y0);
        let length = ((x * x) + (y * y)).sqrt();
        Self {
            direction: [x / length, y / length],
            length,
        }
    }
}

fn normalize(x: f64, y: f64) -> Vector {
    let length = ((x * x) + (y * y)).sqrt();
    [x / length, y / length]
}

/// The left side of the way from one line to the next around a vertex.
pub(crate) fn vertex(
    sink: &mut OutlineSink<'_>,
    vertex: Point,
    before: &Line,
    after: &Line,
    is_corner: bool,
    geometry: &Geometry,
) -> Result<(), StrokeError> {
    let h = geometry.half_width;
    let center @ [x, y] = vertex.map(f64::from);
    let ([d0x, d0y], [d1x, d1y]) = (before.direction, after.direction);
    let ([n0x, n0y], [n1x, n1y]) = ([-d0y, d0x], [-d1y, d1x]);
    let cosine = (d0x * d1x) + (d0y * d1y);
    let sine = (d0x * d1y) - (d0y * d1x);
    let one_plus_cosine = 1.0 + cosine;
    let start = [x + (n0x * h), y + (n0y * h)];
    let end = [x + (n1x * h), y + (n1y * h)];
    // Where the two offset lines meet.
    let meeting = || {
        let k = h / one_plus_cosine;
        [x + ((n0x + n1x) * k), y + ((n0y + n1y) * k)]
    };
    if sine < 0.0 || (sine == 0.0 && cosine < 0.0) {
        // The outer side has the join; between the lines of a curve it is round.
        sink.add(start)?;
        match geometry.join {
            _ if !is_corner => round(sink, center, before, after, cosine, geometry)?,
            LineJoin::Round => round(sink, center, before, after, cosine, geometry)?,
            LineJoin::Miter if one_plus_cosine * geometry.miter_limit_squared >= 2.0 => {
                sink.add(meeting())?;
            }
            LineJoin::Miter | LineJoin::Bevel => {}
        }
        return sink.add(end);
    }
    if one_plus_cosine > 0.0 {
        let reach = h * sine;
        let overshoot = if one_plus_cosine < 1.0 {
            reach / one_plus_cosine
        } else {
            reach
        };
        if overshoot <= before.length && overshoot <= after.length {
            return sink.add(meeting());
        }
    }
    // The offset lines do not meet: the outline goes through the vertex.
    sink.add(start)?;
    sink.add(center)?;
    sink.add(end)
}

fn round(
    sink: &mut OutlineSink<'_>,
    center: Vector,
    before: &Line,
    after: &Line,
    cosine: f64,
    geometry: &Geometry,
) -> Result<(), StrokeError> {
    let ([d0x, d0y], [d1x, d1y]) = (before.direction, after.direction);
    let (n0, n1) = ([-d0y, d0x], [-d1y, d1x]);
    if cosine >= 0.0 {
        return arc(sink, center, n0, n1, geometry);
    }
    // More than 90 degrees: in two parts. The difference is well defined for a reversal too.
    let middle = normalize(d0x - d1x, d0y - d1y);
    arc(sink, center, n0, middle, geometry)?;
    arc(sink, center, middle, n1, geometry)
}

/// The points of an arc of at most 90 degrees after its first one.
pub(crate) fn arc(
    sink: &mut OutlineSink<'_>,
    center: Vector,
    from @ [x0, y0]: Vector,
    to @ [x1, y1]: Vector,
    geometry: &Geometry,
) -> Result<(), StrokeError> {
    let radius = geometry.half_width;
    let mut cosine = (x0 * x1) + (y0 * y1);
    if cosine > 1.0 {
        cosine = 1.0;
    }
    let mut depth = 0;
    while depth < MAX_ARC_DEPTH {
        let half = ((1.0 + cosine) * 0.5).sqrt();
        // Not true for a NaN either.
        if radius * (1.0 - half) > geometry.tolerance {
            cosine = half;
            depth += 1;
        } else {
            break;
        }
    }
    subdivide(sink, center, radius, from, to, depth)
}

/// Halves an arc `depth` times; the recursion is at most [`MAX_ARC_DEPTH`] deep.
fn subdivide(
    sink: &mut OutlineSink<'_>,
    center @ [cx, cy]: Vector,
    radius: f64,
    from @ [x0, y0]: Vector,
    to @ [x1, y1]: Vector,
    depth: u32,
) -> Result<(), StrokeError> {
    let Some(depth) = depth.checked_sub(1) else {
        return sink.add([cx + (x1 * radius), cy + (y1 * radius)]);
    };
    let middle = normalize(x0 + x1, y0 + y1);
    subdivide(sink, center, radius, from, middle, depth)?;
    subdivide(sink, center, radius, middle, to, depth)
}

/// The points where the segments of a path meet at an angle, as sorted bit patterns.
#[derive(Debug, Default)]
pub(crate) struct Corners {
    keys: Buffer<u64>,
}

fn key([x, y]: Point) -> u64 {
    u64::from(x.to_bits()) << 32 | u64::from(y.to_bits())
}

/// The first of two points that is not the anchor.
fn toward(anchor: Point, candidate: Point, fallback: Point) -> Point {
    if candidate == anchor {
        fallback
    } else {
        candidate
    }
}

/// The vector between two points; the difference of two `f32` values is exact.
fn difference(to: Point, from: Point) -> Vector {
    let ([x1, y1], [x0, y0]) = (to.map(f64::from), from.map(f64::from));
    [x1 - x0, y1 - y0]
}

/// The tangents of the subpath that is being read.
struct Tangents<'a> {
    keys: &'a mut Buffer<u64>,
    budget: &'a Budget,
    geometry: &'a Geometry,
    incoming: Option<Vector>,
    first: Option<Vector>,
}

impl Tangents<'_> {
    /// A segment whose tangent at the start points to `start_toward` and at the end comes from `end_from`. One that does
    /// not move is skipped.
    fn segment(
        &mut self,
        start: Point,
        start_toward: Point,
        end: Point,
        end_from: Point,
    ) -> Result<(), BudgetError> {
        if start_toward == start {
            return Ok(());
        }
        let outgoing = difference(start_toward, start);
        match self.incoming {
            Some(incoming) => self.meet(start, incoming, outgoing)?,
            None => self.first = Some(outgoing),
        }
        self.incoming = Some(difference(end, end_from));
        Ok(())
    }

    fn close(&mut self, start: Point) -> Result<(), BudgetError> {
        match (self.incoming, self.first) {
            (Some(incoming), Some(first)) => self.meet(start, incoming, first),
            _ => Ok(()),
        }
    }

    /// Notes the point unless a miter over the angle of the tangents stays within the tolerance of a round join.
    fn meet(&mut self, point: Point, a: Vector, b: Vector) -> Result<(), BudgetError> {
        let ([ax, ay], [bx, by]) = (a, b);
        let length_a = ((ax * ax) + (ay * ay)).sqrt();
        let length_b = ((bx * bx) + (by * by)).sqrt();
        let cosine = ((ax * bx) + (ay * by)) / (length_a * length_b);
        let is_smooth = cosine > 0.0 && {
            let cosine = if cosine > 1.0 { 1.0 } else { cosine };
            let half = ((1.0 + cosine) * 0.5).sqrt();
            let excess = self.geometry.half_width * ((1.0 / half) - 1.0);
            excess <= self.geometry.tolerance
        };
        if is_smooth {
            Ok(())
        } else {
            self.keys.push(self.budget, key(point))
        }
    }
}

impl Corners {
    pub(crate) fn release(&mut self, budget: &Budget) {
        self.keys.release(budget);
    }

    /// Whether a vertex of the flattened path is a corner of the path.
    pub(crate) fn contains(&self, vertex: Point) -> bool {
        self.keys.binary_search(&key(vertex)).is_ok()
    }

    /// Finds the corners of a path.
    pub(crate) fn collect(
        &mut self,
        path: impl IntoIterator<Item = Segment>,
        geometry: &Geometry,
        budget: &Budget,
    ) -> Result<(), BudgetError> {
        self.keys.clear();
        let mut tangents = Tangents {
            keys: &mut self.keys,
            budget,
            geometry,
            incoming: None,
            first: None,
        };
        let mut start = None;
        let mut current = [0.0; 2];
        for segment in path {
            if let Segment::MoveTo(point) = segment {
                (tangents.incoming, tangents.first) = (None, None);
                start = Some(point);
                current = point;
                continue;
            }
            let Some(first) = start else {
                continue;
            };
            match segment {
                Segment::MoveTo(_) => {}
                Segment::LineTo(end) => {
                    tangents.segment(current, end, end, current)?;
                    current = end;
                }
                Segment::QuadTo(p1, end) => {
                    let (out, back) = (toward(current, p1, end), toward(end, p1, current));
                    tangents.segment(current, out, end, back)?;
                    current = end;
                }
                Segment::CubicTo(p1, p2, end) => {
                    let out = toward(current, p1, toward(current, p2, end));
                    let back = toward(end, p2, toward(end, p1, current));
                    tangents.segment(current, out, end, back)?;
                    current = end;
                }
                Segment::Close => {
                    tangents.segment(current, first, first, current)?;
                    tangents.close(first)?;
                    start = None;
                }
            }
        }
        self.keys.sort_unstable();
        Ok(())
    }
}
