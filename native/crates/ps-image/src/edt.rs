//! The exact squared Euclidean distance transform of Felzenszwalb and Huttenlocher over pixel centers (T26.07.04), with the
//! arithmetic of the managed `EuclideanDistanceTransform`. Shape gradients, soft edges and glows use it.
//!
//! A line of values `f` becomes d(q) = min over p of (q - p)^2 + f(p): the lower envelope of parabolas. The abscissas at which
//! two of them meet are quotients of exact integers below 2^53.

use ps_geom::budget::{Budget, BudgetError};
use ps_geom::buffer::Buffer;
use ps_raster::{Cancel, RasterError};

/// The value of a pixel that is no source, and the distance when there is no source at all. Finite values are at most 2^50.
pub const INFINITY: i64 = i64::MAX;

/// A parabola of the envelope.
#[derive(Debug, Clone, Copy)]
struct Parabola {
    root: i64,
    value: i64,
    /// Where it begins to be the lowest.
    from: f64,
}

impl Parabola {
    fn intersection(&self, root: i64, value: i64) -> f64 {
        let numerator = (value + (root * root)) - (self.value + (self.root * self.root));
        numerator as f64 / (2.0 * (root - self.root) as f64)
    }
}

/// The buffers of the transform.
#[derive(Debug, Default)]
pub struct DistanceTransform {
    envelope: Buffer<Parabola>,
    column: Buffer<i64>,
}

impl DistanceTransform {
    /// Empty buffers.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            envelope: Buffer::new(),
            column: Buffer::new(),
        }
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.envelope.release(budget);
        self.column.release(budget);
    }

    /// Replaces the values of a line by the squared distances.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn line(&mut self, line: &mut [i64], budget: &Budget) -> Result<(), BudgetError> {
        transform(&mut self.envelope, line, budget)
    }

    /// [`DistanceTransform::line`] for each column of a grid.
    ///
    /// # Errors
    ///
    /// [`RasterError`]; the flag is polled every 64 columns.
    pub fn columns(
        &mut self,
        grid: &mut [i64],
        width: usize,
        budget: &Budget,
        cancel: Cancel<'_>,
    ) -> Result<(), RasterError> {
        let stride = width.max(1);
        for (count, x) in (0_u32..).zip(0..width) {
            cancel.check_row(count)?;
            self.column.clear();
            for &value in grid.iter().skip(x).step_by(stride) {
                self.column.push(budget, value)?;
            }
            transform(&mut self.envelope, &mut self.column, budget)?;
            let cells = grid.iter_mut().skip(x).step_by(stride);
            for (cell, &distance) in cells.zip(self.column.iter()) {
                *cell = distance;
            }
        }
        Ok(())
    }

    /// Replaces the values of a grid, 0 for a source and [`INFINITY`] elsewhere, by the squared distances to the nearest
    /// source.
    ///
    /// # Errors
    ///
    /// [`RasterError`]; the flag is polled every 64 rows and columns.
    pub fn grid(
        &mut self,
        grid: &mut [i64],
        width: usize,
        budget: &Budget,
        cancel: Cancel<'_>,
    ) -> Result<(), RasterError> {
        for (count, row) in (0_u32..).zip(grid.chunks_mut(width.max(1))) {
            cancel.check_row(count)?;
            self.line(row, budget)?;
        }
        self.columns(grid, width, budget, cancel)
    }
}

fn transform(
    envelope: &mut Buffer<Parabola>,
    line: &mut [i64],
    budget: &Budget,
) -> Result<(), BudgetError> {
    envelope.clear();
    for (root, &value) in (0_i64..).zip(line.iter()) {
        if value == INFINITY {
            continue;
        }
        // The first parabola begins at minus infinity, so it is never dropped.
        let mut from = f64::NEG_INFINITY;
        while let Some(last) = envelope.last() {
            from = last.intersection(root, value);
            if from > last.from {
                break;
            }
            envelope.pop();
        }
        envelope.push(budget, Parabola { root, value, from })?;
    }
    let Some((&first, rest)) = envelope.split_first() else {
        line.fill(INFINITY);
        return Ok(());
    };
    let mut current = first;
    let mut rest = rest.iter();
    let mut next = rest.next();
    for (q, distance) in (0_i64..).zip(line) {
        while let Some(&parabola) = next.filter(|next| next.from < q as f64) {
            current = parabola;
            next = rest.next();
        }
        let offset = q - current.root;
        *distance = (offset * offset) + current.value;
    }
    Ok(())
}
