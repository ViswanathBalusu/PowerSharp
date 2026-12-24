//! 8-bit coverage masks over a box of pixels (FR-RAS-072).

use core::ops::Range;

use ps_simd::Kernels;

use crate::bands::{bands_mut, rows_to_boundary};
use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::edges::PixelBox;
use crate::sweep::Span;

/// The coverage of the pixels of a box; it is 0 outside.
#[derive(Debug)]
pub struct Mask {
    pixels: PixelBox,
    coverage: Buffer<u8>,
}

/// `value` - `from`, or `None` when it is negative.
fn offset(value: i32, from: i32) -> Option<usize> {
    usize::try_from(i64::from(value) - i64::from(from)).ok()
}

impl Mask {
    /// A mask of coverage 0.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn new(pixels: PixelBox, budget: &Budget) -> Result<Self, BudgetError> {
        let count = pixels
            .width()
            .checked_mul(pixels.height())
            .ok_or(BudgetError::Overflow)?;
        let mut coverage = Buffer::new();
        coverage.fill(budget, count, 0)?;
        Ok(Self { pixels, coverage })
    }

    /// Frees the memory.
    pub fn release(mut self, budget: &Budget) {
        self.coverage.release(budget);
    }

    /// The pixels.
    #[must_use]
    pub const fn pixels(&self) -> &PixelBox {
        &self.pixels
    }

    /// The coverage of a row from the first column of the box; `None` outside.
    #[must_use]
    pub fn row(&self, y: i32) -> Option<&[u8]> {
        self.coverage.get(self.range(y)?)
    }

    fn range(&self, y: i32) -> Option<Range<usize>> {
        if y >= self.pixels.bottom {
            return None;
        }
        let width = self.pixels.width();
        let start = offset(y, self.pixels.top)?.checked_mul(width)?;
        Some(start..start.checked_add(width)?)
    }

    /// The rows from `first` on, cut into bands.
    pub(crate) fn bands_mut(
        &mut self,
        first: i32,
    ) -> impl Iterator<Item = (Range<i32>, MaskBand<'_>)> + Send {
        let PixelBox { left, bottom, .. } = self.pixels;
        let width = self.pixels.width();
        let start = self.range(first).map_or(usize::MAX, |range| range.start);
        let rows = self.coverage.get_mut(start..).unwrap_or_default();
        bands_mut(rows, width, first).map(move |(top, coverage)| {
            let end = top.saturating_add_unsigned(rows_to_boundary(top));
            let band = MaskBand {
                top,
                left,
                width,
                coverage,
            };
            (top..end.min(bottom), band)
        })
    }

    /// The coverage of a row from column `x` on, empty when that is outside.
    #[must_use]
    pub fn cut(&self, y: i32, x: i32) -> &[u8] {
        self.row(y)
            .zip(offset(x, self.pixels.left))
            .and_then(|(row, start)| row.get(start..))
            .unwrap_or_default()
    }
}

/// Some rows of a mask.
pub(crate) struct MaskBand<'m> {
    top: i32,
    left: i32,
    width: usize,
    coverage: &'m mut [u8],
}

impl MaskBand<'_> {
    /// Writes the spans of a row, multiplied by the coverage of `outer`.
    pub(crate) fn write(
        &mut self,
        y: i32,
        spans: &[Span],
        outer: Option<&Mask>,
        kernels: &Kernels,
    ) {
        let left = self.left;
        let row = offset(y, self.top)
            .and_then(|row| self.coverage.chunks_mut(self.width.max(1)).nth(row));
        let Some(row) = row else {
            return;
        };
        for span in spans {
            let Some(start) = offset(span.x, left) else {
                continue;
            };
            let end = start.saturating_add(span.length as usize).min(row.len());
            let Some(target) = row.get_mut(start..end) else {
                continue;
            };
            match outer {
                None => target.fill(span.coverage),
                Some(outer) => {
                    // The box of an outer clip contains that of an inner one.
                    (kernels.mask)(target, outer.cut(y, span.x), span.coverage);
                }
            }
        }
    }
}
