//! The exact squared Euclidean distance transform of Felzenszwalb and Huttenlocher over pixel centers (T26.07.04), with the
//! arithmetic of the managed `EuclideanDistanceTransform`. Shape gradients, soft edges and glows use it.
//!
//! A line of values `f` becomes d(q) = min over p of (q - p)^2 + f(p): the lower envelope of parabolas. The abscissas at which
//! two of them meet are quotients of exact integers below 2^53.

use std::sync::{PoisonError, RwLock};

use ps_geom::budget::{Budget, BudgetError};
use ps_geom::buffer::Buffer;
use ps_raster::bands::{Crew, HEAVY, Lane, bands_mut, share};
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

/// The columns that are read and written at a time, so that a line of the cache serves all its values.
const COLUMNS: usize = 16;

/// The buffers of the transform for one thread.
#[derive(Debug, Default)]
pub struct DistanceTransform {
    envelope: Buffer<Parabola>,
    columns: Buffer<i64>,
}

/// The longest line, and the height of the columns, that a thread gets.
struct Lines<'b> {
    budget: &'b Budget,
    longest: usize,
    height: usize,
}

impl Lane for Lines<'_> {
    type Scratch = DistanceTransform;

    fn open(&self) -> Option<DistanceTransform> {
        let mut scratch = DistanceTransform::new();
        let opened = scratch.reserve(self);
        if opened.is_err() {
            scratch.release(self.budget);
        }
        opened.is_ok().then_some(scratch)
    }

    fn close(&self, mut scratch: DistanceTransform) {
        scratch.release(self.budget);
    }
}

impl DistanceTransform {
    /// Empty buffers.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            envelope: Buffer::new(),
            columns: Buffer::new(),
        }
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.envelope.release(budget);
        self.columns.release(budget);
    }

    fn reserve(&mut self, lines: &Lines<'_>) -> Result<(), BudgetError> {
        self.envelope.reserve(lines.budget, lines.longest)?;
        let columns = lines.height.saturating_mul(COLUMNS);
        self.columns.reserve(lines.budget, columns)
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
    /// [`RasterError`]; the flag is polled every 16 columns. Whether the budget refuses does not depend on the threads.
    pub fn columns(
        &mut self,
        grid: &mut [i64],
        width: usize,
        budget: &Budget,
        crew: &dyn Crew,
        cancel: Cancel<'_>,
    ) -> Result<(), RasterError> {
        let stride = width.max(1);
        let height = grid.len() / stride;
        if height == 0 {
            return Ok(());
        }
        let lines = Lines {
            budget,
            longest: height,
            height,
        };
        self.reserve(&lines)?;
        let lanes = crew.lanes(grid.len(), HEAVY);
        // The columns of a thread are no slice of their own, so the threads read together and write in turn.
        let grid = RwLock::new(grid);
        let parts = (0..width).step_by(COLUMNS);
        share((crew, lanes), (&lines, self), parts, |scratch, left| {
            cancel.check()?;
            let count = COLUMNS.min(width - left);
            let columns = left..left.saturating_add(count);
            let values = height.saturating_mul(count);
            scratch.columns.fill(budget, values, 0)?;
            {
                let grid = grid.read().unwrap_or_else(PoisonError::into_inner);
                for (y, row) in grid.chunks_exact(stride).enumerate() {
                    let row = row.get(columns.clone()).unwrap_or_default();
                    for (column, &value) in scratch.columns.chunks_exact_mut(height).zip(row) {
                        if let Some(cell) = column.get_mut(y) {
                            *cell = value;
                        }
                    }
                }
            }
            for column in scratch.columns.chunks_exact_mut(height) {
                transform(&mut scratch.envelope, column, budget)?;
            }
            let mut grid = grid.write().unwrap_or_else(PoisonError::into_inner);
            for (y, row) in grid.chunks_exact_mut(stride).enumerate() {
                let row = row.get_mut(columns.clone()).unwrap_or_default();
                for (column, cell) in scratch.columns.chunks_exact(height).zip(row) {
                    if let Some(&distance) = column.get(y) {
                        *cell = distance;
                    }
                }
            }
            Ok(())
        })
    }

    /// Replaces the values of a grid, 0 for a source and [`INFINITY`] elsewhere, by the squared distances to the nearest
    /// source.
    ///
    /// # Errors
    ///
    /// As [`DistanceTransform::columns`]; the flag is polled every 64 rows as well.
    pub fn grid(
        &mut self,
        grid: &mut [i64],
        width: usize,
        budget: &Budget,
        crew: &dyn Crew,
        cancel: Cancel<'_>,
    ) -> Result<(), RasterError> {
        let lines = Lines {
            budget,
            longest: width,
            height: 0,
        };
        self.reserve(&lines)?;
        let lanes = crew.lanes(grid.len(), HEAVY);
        let bands = bands_mut(grid, width, 0);
        share((crew, lanes), (&lines, self), bands, |scratch, band| {
            cancel.check()?;
            let (_, band) = band;
            for row in band.chunks_mut(width.max(1)) {
                scratch.line(row, budget)?;
            }
            Ok::<(), RasterError>(())
        })?;
        self.columns(grid, width, budget, crew, cancel)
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
