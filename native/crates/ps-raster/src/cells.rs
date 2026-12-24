//! The cells of a path: per pixel, the signed height of the edge pieces in it and their area (spec 25 section 6.3 step 3,
//! FR-RAS-041).
//!
//! An edge is split at every row and column boundary. A piece of the signed height dy that enters its cell at `entry` and
//! leaves it at `exit`, both measured from the left side of the cell, adds dy to the cover and dy * (entry + exit) to the
//! area. A piece belongs to the column of its smaller x; one that runs along a boundary belongs to the column on its right.
//!
//! The x at a row boundary and the y at a column boundary are rounded to the nearest unit, halves up, and shared by the
//! pieces on both sides, so the pieces of an edge add up to its height exactly. Positions are `i64`. An edge that is longer
//! than 2^31 units needs `i128` products. The sums of a cell wrap around in `i32`: they do not depend on the order of the
//! edges and are exact for every winding number up to 16,383.

use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::cancel::Cancel;
use crate::edges::{FixedEdge, PixelBox, rows};
use crate::fixed::{FRACTION_BITS, ONE, cell_of};
use crate::sweep::RasterError;

/// The end of a list of nodes.
const NONE: u32 = u32::MAX;

/// The sums of one pixel.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Cell {
    /// The column.
    pub column: i32,
    /// The signed height, positive downward, in 1/256 pixel.
    pub cover: i32,
    /// The sum of dy * (entry + exit).
    pub area: i32,
}

#[derive(Debug, Clone, Copy)]
struct Node {
    cell: Cell,
    next: u32,
}

/// The cells of one path: per row a linked list in the order of the columns, all in one array that is kept from path to
/// path.
#[derive(Debug)]
pub struct CellBuffer {
    bounds: PixelBox,
    heads: Buffer<u32>,
    nodes: Buffer<Node>,
    /// The node that was used last and its row: an edge walks its cells in order.
    last: Option<(u32, i32)>,
}

impl Default for CellBuffer {
    fn default() -> Self {
        Self::new()
    }
}

fn index(value: u32) -> usize {
    usize::try_from(value).unwrap_or(usize::MAX)
}

impl CellBuffer {
    /// An empty buffer.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            bounds: PixelBox {
                left: 0,
                top: 0,
                right: 0,
                bottom: 0,
            },
            heads: Buffer::new(),
            nodes: Buffer::new(),
            last: None,
        }
    }

    /// The pixels that the buffer covers.
    #[must_use]
    pub const fn bounds(&self) -> PixelBox {
        self.bounds
    }

    /// The number of cells.
    #[must_use]
    pub fn len(&self) -> usize {
        self.nodes.len()
    }

    /// Whether there is no cell.
    #[must_use]
    pub fn is_empty(&self) -> bool {
        self.nodes.is_empty()
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.heads.release(budget);
        self.nodes.release(budget);
        *self = Self::new();
    }

    /// Removes the cells and sets the pixels of the next ones; `None` leaves a buffer without rows.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn reset(&mut self, bounds: Option<PixelBox>, budget: &Budget) -> Result<(), BudgetError> {
        self.bounds = Self::new().bounds;
        self.nodes.clear();
        self.last = None;
        let Some(bounds) = bounds else {
            self.heads.clear();
            return Ok(());
        };
        let rows = i64::from(bounds.bottom) - i64::from(bounds.top);
        let rows = usize::try_from(rows.max(0)).map_err(|_| BudgetError::Overflow)?;
        self.heads.fill(budget, rows, NONE)?;
        self.bounds = bounds;
        Ok(())
    }

    fn head(&self, row: i32) -> Option<usize> {
        let row = i64::from(row) - i64::from(self.bounds.top);
        usize::try_from(row)
            .ok()
            .filter(|&row| row < self.heads.len())
    }

    /// Adds to the cell of a pixel. A row outside the bounds and a column right of them are ignored; a column left of them
    /// adds its cover to the first column.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn add(
        &mut self,
        column: i32,
        row: i32,
        cover: i32,
        area: i32,
        budget: &Budget,
    ) -> Result<(), BudgetError> {
        let Some(head) = self.head(row) else {
            return Ok(());
        };
        if column >= self.bounds.right {
            return Ok(());
        }
        let (column, area) = if column < self.bounds.left {
            (self.bounds.left, 0)
        } else {
            (column, area)
        };

        let mut previous = NONE;
        let mut current = self.heads.get(head).copied().unwrap_or(NONE);
        if let Some((last, last_row)) = self.last
            && last_row == row
            && let Some(node) = self.nodes.get(index(last))
            && node.cell.column <= column
        {
            current = last;
        }
        while let Some(node) = self.nodes.get_mut(index(current)) {
            if node.cell.column == column {
                node.cell.cover = node.cell.cover.wrapping_add(cover);
                node.cell.area = node.cell.area.wrapping_add(area);
                self.last = Some((current, row));
                return Ok(());
            }
            if node.cell.column > column {
                break;
            }
            previous = current;
            current = node.next;
        }

        let added = u32::try_from(self.nodes.len())
            .ok()
            .filter(|&index| index != NONE)
            .ok_or(BudgetError::Overflow)?;
        let node = Node {
            cell: Cell {
                column,
                cover,
                area,
            },
            next: current,
        };
        self.nodes.push(budget, node)?;
        if let Some(previous) = self.nodes.get_mut(index(previous)) {
            previous.next = added;
        } else if let Some(head) = self.heads.get_mut(head) {
            *head = added;
        }
        self.last = Some((added, row));
        Ok(())
    }

    /// The cells of a row from left to right; none for a row outside the bounds.
    pub fn row(&self, row: i32) -> impl Iterator<Item = Cell> + '_ {
        let mut next = self
            .head(row)
            .and_then(|head| self.heads.get(head))
            .copied()
            .unwrap_or(NONE);
        core::iter::from_fn(move || {
            let node = self.nodes.get(index(next))?;
            next = node.next;
            Some(node.cell)
        })
    }
}

/// Replaces the cells by those of a path within `clip`. The flag is polled for each edge.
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
    // A row is not touched by an edge that ends on its upper side.
    let touched = rows(edges, clip, cell_of, |y| cell_of(y - 1) + 1);
    cells.reset(touched, budget)?;
    if touched.is_some() {
        for edge in edges {
            cancel.check()?;
            add_edge(*edge, cells, budget)?;
        }
    }
    Ok(())
}

/// Adds the pieces of one edge.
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
    if y0 == y1 || cells.bounds.left >= cells.bounds.right {
        return Ok(());
    }
    // The walk goes down; an edge that goes up has the same pieces with the opposite sign.
    let (from, to, sign) = if y0 < y1 {
        ([x0, y0], [x1, y1], 1)
    } else {
        ([x1, y1], [x0, y0], -1)
    };
    let ([x0, y0], [x1, y1]) = (from.map(i64::from), to.map(i64::from));
    let (dx, dy) = (x1 - x0, y1 - y0);
    let limit = i64::from(i32::MAX);
    let first = cell_of(y0).max(i64::from(cells.bounds.top));
    let last = cell_of(y1 - 1).min(i64::from(cells.bounds.bottom) - 1);
    let mut walk = Walk {
        x0,
        y0,
        x1,
        y1,
        dx,
        dy,
        sign,
        is_long: dx.abs() > limit || dy > limit,
        left: i64::from(cells.bounds.left),
        right: i64::from(cells.bounds.right),
        cells,
        budget,
    };
    let mut y = y0.max(first << FRACTION_BITS);
    let mut x = walk.x_at(y);
    for row in first..=last {
        let next_y = y1.min((row + 1) << FRACTION_BITS);
        let next_x = walk.x_at(next_y);
        // The rows are those of the bounds.
        let row = i32::try_from(row).map_err(|_| BudgetError::Overflow)?;
        walk.row(row, [x, y], [next_x, next_y])?;
        (x, y) = (next_x, next_y);
    }
    Ok(())
}

/// n / d for d > 0, rounded to the nearest integer, halves up.
fn round_div(n: i64, d: i64) -> i64 {
    let floor = n.div_euclid(d);
    let rest = n - (floor * d);
    if 2 * rest >= d { floor + 1 } else { floor }
}

/// a * b / d like [`round_div`], for products beyond `i64`. The quotient lies within the extent of an edge.
fn round_div_long(a: i64, b: i64, d: i64) -> i64 {
    let (n, d) = (i128::from(a) * i128::from(b), i128::from(d));
    let floor = n.div_euclid(d);
    let rest = n - (floor * d);
    let nearest = if 2 * rest >= d { floor + 1 } else { floor };
    i64::try_from(nearest).unwrap_or(0)
}

/// One edge that goes down, and the columns [left, right) that it is walked through.
struct Walk<'a> {
    x0: i64,
    y0: i64,
    x1: i64,
    y1: i64,
    dx: i64,
    dy: i64,
    sign: i32,
    is_long: bool,
    left: i64,
    right: i64,
    cells: &'a mut CellBuffer,
    budget: &'a Budget,
}

impl Walk<'_> {
    fn divide(&self, a: i64, b: i64, d: i64) -> i64 {
        if self.is_long {
            round_div_long(a, b, d)
        } else {
            round_div(a * b, d)
        }
    }

    /// The x of the edge at a height; the ends are exact.
    fn x_at(&self, y: i64) -> i64 {
        if y == self.y0 || self.dx == 0 {
            self.x0
        } else if y == self.y1 {
            self.x1
        } else {
            self.x0 + self.divide(self.dx, y - self.y0, self.dy)
        }
    }

    /// The height of the edge at an x, kept in [low, high]. The edge is not vertical.
    fn y_at(&self, x: i64, low: i64, high: i64) -> i64 {
        let offset = (x - self.x0) * self.dx.signum();
        let y = self.y0 + self.divide(self.dy, offset, self.dx.abs());
        y.max(low).min(high)
    }

    /// The part of the edge in one row.
    fn row(&mut self, row: i32, from: [i64; 2], to: [i64; 2]) -> Result<(), BudgetError> {
        let ([xa, ya], [xb, yb]) = (from, to);
        if xa > xb {
            return self.leftward(row, from, to);
        }
        let mut column = cell_of(xa);
        let (mut x, mut y) = (xa, ya);
        if column < self.left {
            // The height left of the box is summed in one step.
            let side = self.left << FRACTION_BITS;
            if xb <= side {
                return self.left_of_box(row, yb - ya);
            }
            y = self.y_at(side, ya, yb);
            self.left_of_box(row, y - ya)?;
            (column, x) = (self.left, side);
        }
        while column < self.right {
            let start = column << FRACTION_BITS;
            let end = start + ONE;
            if xb <= end {
                return self.piece(row, column, [x - start, xb - start], yb - y);
            }
            let next = self.y_at(end, y, yb);
            self.piece(row, column, [x - start, ONE], next - y)?;
            (column, x, y) = (column + 1, end, next);
        }
        Ok(())
    }

    /// The part of the edge in one row when it runs to the left. A start on a boundary is the right side of a cell.
    fn leftward(&mut self, row: i32, from: [i64; 2], to: [i64; 2]) -> Result<(), BudgetError> {
        let ([xa, ya], [xb, yb]) = (from, to);
        let mut column = cell_of(xa - 1);
        let (mut x, mut y) = (xa, ya);
        if column >= self.right {
            let side = self.right << FRACTION_BITS;
            if xb >= side {
                return Ok(());
            }
            y = self.y_at(side, ya, yb);
            (column, x) = (self.right - 1, side);
        }
        while column >= self.left {
            let start = column << FRACTION_BITS;
            if xb >= start {
                return self.piece(row, column, [x - start, xb - start], yb - y);
            }
            let next = self.y_at(start, y, yb);
            self.piece(row, column, [x - start, 0], next - y)?;
            (column, x, y) = (column - 1, start, next);
        }
        self.left_of_box(row, yb - y)
    }

    /// A piece in a cell of the box: `ends` are within [0, 256] and `height` as well.
    fn piece(
        &mut self,
        row: i32,
        column: i64,
        ends: [i64; 2],
        height: i64,
    ) -> Result<(), BudgetError> {
        if height == 0 {
            return Ok(());
        }
        let [entry, exit] = ends;
        let cover = self.sign * height as i32;
        let area = cover * (entry + exit) as i32;
        self.cells.add(column as i32, row, cover, area, self.budget)
    }

    /// Edges left of the box cover every pixel of the row.
    fn left_of_box(&mut self, row: i32, height: i64) -> Result<(), BudgetError> {
        self.piece(row, self.left, [0, 0], height)
    }
}
