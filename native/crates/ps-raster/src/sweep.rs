//! The sweep of a row and the whole way from the edges of a path to spans of 8-bit coverage (spec 25 section 6.3).

use ps_geom::path::Edge;

use core::ops::Range;

use crate::aliased;
use crate::bands::{Crew, Lane, share};
use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::cancel::{Cancel, Cancelled};
use crate::cells::{self, CellBuffer};
use crate::edges::{self, FixedEdge, PixelBox};
use crate::fill_rule::FillRule;

/// Why a path was not finished.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum RasterError {
    /// The memory was refused.
    Budget(BudgetError),
    /// The call was cancelled.
    Cancelled,
}

impl From<BudgetError> for RasterError {
    fn from(error: BudgetError) -> Self {
        Self::Budget(error)
    }
}

impl From<Cancelled> for RasterError {
    fn from(_: Cancelled) -> Self {
        Self::Cancelled
    }
}

/// Neighbouring pixels of a row with the same sums.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Run {
    /// The first column.
    pub x: i32,
    /// The number of pixels, at least 1.
    pub length: u32,
    /// The sum of the covers up to and including these pixels.
    pub cover: i32,
    /// The area of the cell; 0 between cells.
    pub area: i32,
}

impl Run {
    /// The signed coverage in 1/131,072: cover * 512 - area (step 4), wrapping like the sums.
    #[must_use]
    pub const fn signed_coverage(&self) -> i32 {
        self.cover.wrapping_mul(512).wrapping_sub(self.area)
    }
}

/// Passes the runs of a row to `sink`, from left to right without those that have no cover and no area. The pixels after the
/// last cell keep its cover: it is not 0 when the parts of a path right of the bounds were dropped.
///
/// # Errors
///
/// The first error of `sink`.
pub fn sweep_row<E>(
    cells: &CellBuffer,
    row: i32,
    mut sink: impl FnMut(Run) -> Result<(), E>,
) -> Result<(), E> {
    let bounds = cells.bounds();
    let mut cover = 0_i32;
    let mut next = bounds.left;
    let mut emit = |x: i32, end: i32, cover: i32, area: i32| {
        if x >= end || (cover == 0 && area == 0) {
            return Ok(());
        }
        sink(Run {
            x,
            length: end.abs_diff(x),
            cover,
            area,
        })
    };
    for cell in cells.row(row) {
        emit(next, cell.column, cover, 0)?;
        cover = cover.wrapping_add(cell.cover);
        // `column` is below `right`.
        next = cell.column.saturating_add(1);
        emit(cell.column, next, cover, cell.area)?;
    }
    emit(next, bounds.right, cover, 0)
}
/// Neighbouring pixels of a row with the same coverage.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Span {
    /// The first column.
    pub x: i32,
    /// The number of pixels, at least 1.
    pub length: u32,
    /// 1 to 255.
    pub coverage: u8,
}

/// What decides the coverage of a path besides its edges.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct FillOptions {
    /// The pixels that may change.
    pub clip: PixelBox,
    /// The fill rule.
    pub rule: FillRule,
    /// Whether the coverage is the covered area; otherwise it is 0 or 255 by the centre of the pixel.
    pub antialias: bool,
}

/// The buffers of the coverage steps, which a context keeps from path to path.
#[derive(Debug, Default)]
pub struct PathCoverage {
    edges: Buffer<Edge>,
    has_non_finite: bool,
    fixed: Buffer<FixedEdge>,
    cells: CellBuffer,
    spans: Buffer<Span>,
}

impl PathCoverage {
    /// Empty buffers.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            edges: Buffer::new(),
            has_non_finite: false,
            fixed: Buffer::new(),
            cells: CellBuffer::new(),
            spans: Buffer::new(),
        }
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.begin();
        self.edges.release(budget);
        self.fixed.release(budget);
        self.cells.release(budget);
        self.spans.release(budget);
    }

    /// Starts a path.
    pub fn begin(&mut self) {
        self.edges.clear();
        self.has_non_finite = false;
    }

    /// Adds an edge in device space, as [`ps_geom::flatten::flatten`] gives them.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn add_edge(&mut self, edge: Edge, budget: &Budget) -> Result<(), BudgetError> {
        self.has_non_finite |= !edge.is_finite();
        self.edges.push(budget, edge)
    }

    /// Whether the path has a coordinate that is not finite. It draws nothing then (FR-RAS-044).
    #[must_use]
    pub const fn has_non_finite(&self) -> bool {
        self.has_non_finite
    }

    /// Passes the spans of each row that the path touches to `sink`, from top to bottom. Neighbouring spans differ, and
    /// pixels without coverage are in none. The flag is polled for each edge and every 64 rows.
    ///
    /// # Errors
    ///
    /// [`RasterError`], and the first error of `sink`.
    pub fn spans(
        &mut self,
        options: &FillOptions,
        budget: &Budget,
        cancel: Cancel<'_>,
        mut sink: impl FnMut(i32, &[Span]) -> Result<(), RasterError>,
    ) -> Result<(), RasterError> {
        if self.has_non_finite {
            return Ok(());
        }
        let FillOptions {
            clip,
            rule,
            antialias,
        } = options;
        edges::clip(&self.edges, clip, &mut self.fixed, budget)?;
        if *antialias {
            cells::accumulate(&self.fixed, clip, &mut self.cells, budget, cancel)?;
        } else {
            aliased::accumulate(&self.fixed, clip, &mut self.cells, budget, cancel)?;
        }
        let bounds = self.cells.bounds();
        for row in bounds.top..bounds.bottom {
            cancel.check_row(row.abs_diff(bounds.top))?;
            self.spans.clear();
            let spans = &mut self.spans;
            sweep_row(&self.cells, row, |run| {
                let coverage = if *antialias {
                    rule.coverage(run.signed_coverage())
                } else {
                    rule.coverage_at_centre(run.cover)
                };
                add_span(spans, run, coverage, budget)
            })?;
            if !self.spans.is_empty() {
                sink(row, &self.spans)?;
            }
        }
        Ok(())
    }
}

/// The coverage of a path, of which any thread can read any row.
struct Rows<'s> {
    cells: &'s CellBuffer,
    options: FillOptions,
    budget: &'s Budget,
    /// The most spans of a row.
    most: usize,
}

impl Rows<'_> {
    /// Replaces the spans by those of a row.
    fn sweep(&self, row: i32, spans: &mut Buffer<Span>) -> Result<(), BudgetError> {
        let FillOptions {
            rule, antialias, ..
        } = self.options;
        spans.clear();
        sweep_row(self.cells, row, |run| {
            let coverage = if antialias {
                rule.coverage(run.signed_coverage())
            } else {
                rule.coverage_at_centre(run.cover)
            };
            add_span(spans, run, coverage, self.budget)
        })
    }
}

impl Lane for Rows<'_> {
    type Scratch = Buffer<Span>;

    fn open(&self) -> Option<Buffer<Span>> {
        let mut spans = Buffer::new();
        spans.reserve(self.budget, self.most).ok()?;
        Some(spans)
    }

    fn close(&self, mut spans: Buffer<Span>) {
        spans.release(self.budget);
    }
}

impl PathCoverage {
    /// Passes the spans of each row that has some to `draw`, on the threads of `crew` when the box of the path has enough pixels,
    /// so that each thread gets `least` of them. `bands` is called with the first and the last row that may have spans and their
    /// box before the first pixel is drawn, and gives the rows to draw on, cut into bands; `None` ends the drawing.
    ///
    /// # Errors
    ///
    /// [`RasterError`]. Whether the budget refuses does not depend on the number of threads.
    pub fn draw<B, I>(
        &mut self,
        options: &FillOptions,
        (budget, cancel): (&Budget, Cancel<'_>),
        (crew, least): (&dyn Crew, usize),
        bands: impl FnOnce(Range<i32>) -> Result<Option<I>, RasterError>,
        draw: impl Fn(&mut B, i32, &[Span]) + Sync,
    ) -> Result<(), RasterError>
    where
        I: Iterator<Item = (Range<i32>, B)> + Send,
    {
        if self.has_non_finite {
            return Ok(());
        }
        edges::clip(&self.edges, &options.clip, &mut self.fixed, budget)?;
        if options.antialias {
            cells::accumulate(&self.fixed, &options.clip, &mut self.cells, budget, cancel)?;
        } else {
            aliased::accumulate(&self.fixed, &options.clip, &mut self.cells, budget, cancel)?;
        }
        let bounds = self.cells.bounds();
        if bounds.is_empty() {
            return Ok(());
        }
        // Each cell ends a run and makes one, and a span has a pixel.
        let most = self.cells.len().saturating_mul(2).saturating_add(1);
        let rows = Rows {
            cells: &self.cells,
            options: *options,
            budget,
            most: most.min(bounds.width()),
        };
        self.spans.reserve(budget, rows.most)?;
        let mut first = bounds.top;
        loop {
            cancel.check_row(first.abs_diff(bounds.top))?;
            if first >= bounds.bottom {
                return Ok(());
            }
            rows.sweep(first, &mut self.spans)?;
            if !self.spans.is_empty() {
                break;
            }
            first = first.saturating_add(1);
        }
        let Some(bands) = bands(first..bounds.bottom)? else {
            return Ok(());
        };
        let height = usize::try_from(bounds.bottom.saturating_sub(first)).unwrap_or(0);
        let lanes = crew.lanes(bounds.width().saturating_mul(height), least);
        let main = (&rows, &mut self.spans);
        share((crew, lanes), main, bands, |spans, (band, mut target)| {
            cancel.check()?;
            for y in band {
                rows.sweep(y, spans)?;
                if !spans.is_empty() {
                    draw(&mut target, y, spans);
                }
            }
            Ok(())
        })
    }
}

/// Appends a run or extends the last span with it.
fn add_span(
    spans: &mut Buffer<Span>,
    run: Run,
    coverage: u8,
    budget: &Budget,
) -> Result<(), BudgetError> {
    if coverage == 0 {
        return Ok(());
    }
    if let Some(last) = spans.last_mut()
        && last.coverage == coverage
        && last.x.checked_add_unsigned(last.length) == Some(run.x)
    {
        last.length = last.length.saturating_add(run.length);
        return Ok(());
    }
    spans.push(
        budget,
        Span {
            x: run.x,
            length: run.length,
            coverage,
        },
    )
}
