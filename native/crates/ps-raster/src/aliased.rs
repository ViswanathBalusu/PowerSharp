//! Coverage without antialiasing: the winding number at the centre of each pixel (FR-RAS-043).
//!
//! An edge crosses the centre line y of a row when its upper end is at or above y and its lower end is below. The pixels
//! whose centre is at or right of the crossing see their winding number change by 1, or by -1 for an edge that goes up. So
//! two shapes that share an edge never share a pixel and never miss one. The crossing is an exact fraction; no rounding
//! decides a pixel. A crossing is stored as a cell with the change as its cover and no area, and the sweep of the row then
//! gives the winding number as the running cover.

use crate::budget::{Budget, BudgetError};
use crate::cancel::Cancel;
use crate::cells::CellBuffer;
use crate::edges::{FixedEdge, PixelBox, rows};
use crate::fixed::ONE;
use crate::sweep::RasterError;

/// The centre of a pixel.
const CENTRE: i64 = ONE / 2;

/// Up to this size the products of an edge fit in `i64`.
const SHORT: i64 = 1 << 28;

/// Replaces the cells by the crossings of a path within `clip`. The flag is polled for each edge.
///
/// # Errors
///
/// [`RasterError::Budget`] and [`RasterError::Cancelled`].
pub fn accumulate(
    edges: &[FixedEdge],
    clip: &PixelBox,
    cells: &mut CellBuffer,
    budget: &Budget,
    cancel: Cancel<'_>,
) -> Result<(), RasterError> {
    let touched = rows(edges, clip, first_centre, first_centre);
    cells.reset(touched, budget)?;
    if touched.is_some() {
        for edge in edges {
            cancel.check()?;
            add_edge(*edge, cells, budget)?;
        }
    }
    Ok(())
}

/// The first row whose centre is at or below a height.
fn first_centre(y: i64) -> i64 {
    ceil_div(y - CENTRE, ONE)
}

/// Adds the crossings of one edge.
///
/// # Errors
///
/// The refusal of the budget or the allocator.
pub fn add_edge(
    edge: FixedEdge,
    cells: &mut CellBuffer,
    budget: &Budget,
) -> Result<(), BudgetError> {
    let FixedEdge { x0, y0, x1, y1 } = edge;
    let (from, to, change) = if y0 < y1 {
        ([x0, y0], [x1, y1], 1)
    } else {
        ([x1, y1], [x0, y0], -1)
    };
    let ([xa, ya], [xb, yb]) = (from.map(i64::from), to.map(i64::from));
    let bounds = cells.bounds();
    let first = first_centre(ya).max(i64::from(bounds.top));
    let end = first_centre(yb).min(i64::from(bounds.bottom));
    let (dx, dy) = (xb - xa, yb - ya);
    let is_long = dy > SHORT || dx.abs() > SHORT || xa.abs() > SHORT;
    for row in first..end {
        let below = (row * ONE) + CENTRE - ya;
        // The first pixel whose centre is at or right of xa + below * dx / dy.
        let column = if is_long {
            ceil_div_long(xa - CENTRE, dy, below, dx)
        } else {
            ceil_div(((xa - CENTRE) * dy) + (below * dx), ONE * dy)
        };
        let column = column.clamp(i64::from(i32::MIN), i64::from(i32::MAX)) as i32;
        // The rows are those of the bounds.
        let row = i32::try_from(row).map_err(|_| BudgetError::Overflow)?;
        cells.add(column, row, change, 0, budget)?;
    }
    Ok(())
}

/// The smallest integer that is at least a / b, for b > 0.
fn ceil_div(a: i64, b: i64) -> i64 {
    let floor = a.div_euclid(b);
    if floor * b == a { floor } else { floor + 1 }
}

/// (x * dy + below * dx) / (256 * dy) like [`ceil_div`], for products beyond `i64`.
fn ceil_div_long(x: i64, dy: i64, below: i64, dx: i64) -> i64 {
    let [x, dy, below, dx] = [x, dy, below, dx].map(i128::from);
    let (a, b) = ((x * dy) + (below * dx), i128::from(ONE) * dy);
    let floor = a.div_euclid(b);
    let ceiling = if floor * b == a { floor } else { floor + 1 };
    // The crossing lies between the ends of the edge.
    i64::try_from(ceiling).unwrap_or(0)
}
