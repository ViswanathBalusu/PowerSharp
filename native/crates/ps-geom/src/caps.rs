//! The ends of open subpaths and the marks of subpaths without a length, as the managed `StrokeCaps`.

use crate::joins::{Vector, arc};
use crate::path::Point;
use crate::stroke::{Geometry, LineCap, OutlineSink, StrokeError};

/// Goes around the end of a line in direction `d`, from its left side to its right side; the caller adds the two corners.
pub(crate) fn cap(
    sink: &mut OutlineSink<'_>,
    cap: LineCap,
    end: Point,
    [dx, dy]: Vector,
    geometry: &Geometry,
) -> Result<(), StrokeError> {
    let h = geometry.half_width;
    let end @ [ex, ey] = end.map(f64::from);
    let (nx, ny) = (-dy, dx);
    match cap {
        LineCap::Flat => Ok(()),
        LineCap::Square => {
            sink.add([ex + ((nx + dx) * h), ey + ((ny + dy) * h)])?;
            sink.add([ex + ((dx - nx) * h), ey + ((dy - ny) * h)])
        }
        LineCap::Round => {
            arc(sink, end, [nx, ny], [dx, dy], geometry)?;
            arc(sink, end, [dx, dy], [-nx, -ny], geometry)
        }
    }
}

/// Marks a subpath that is a single point: a square or a disk of the stroke width, nothing with flat caps.
pub(crate) fn dot(
    sink: &mut OutlineSink<'_>,
    cap: LineCap,
    point: Point,
    geometry: &Geometry,
) -> Result<(), StrokeError> {
    let h = geometry.half_width;
    let center @ [x, y] = point.map(f64::from);
    match cap {
        LineCap::Flat => Ok(()),
        LineCap::Square => {
            sink.add([x + h, y + h])?;
            sink.add([x + h, y - h])?;
            sink.add([x - h, y - h])?;
            sink.add([x - h, y + h])
        }
        LineCap::Round => {
            sink.add([x + h, y])?;
            arc(sink, center, [1.0, 0.0], [0.0, -1.0], geometry)?;
            arc(sink, center, [0.0, -1.0], [-1.0, 0.0], geometry)?;
            arc(sink, center, [-1.0, 0.0], [0.0, 1.0], geometry)?;
            arc(sink, center, [0.0, 1.0], [1.0, 0.0], geometry)
        }
    }
}
