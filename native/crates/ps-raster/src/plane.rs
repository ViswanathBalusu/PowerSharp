//! Pixels over a box, for layers and the steps of their effects.

use core::ops::Range;

use crate::bands::{self, Crew};
use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::cancel::{Cancel, Cancelled};
use crate::edges::PixelBox;

/// The pixels of a box in rows. A row is read by its number, and a pixel that is not in the box does not exist.
#[derive(Debug)]
pub struct Plane<'a, T> {
    budget: &'a Budget,
    pixels: PixelBox,
    values: Buffer<T>,
}

impl<'a, T: Copy> Plane<'a, T> {
    /// A plane with one value everywhere.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn new(budget: &'a Budget, pixels: PixelBox, value: T) -> Result<Self, BudgetError> {
        let count = pixels
            .width()
            .checked_mul(pixels.height())
            .ok_or(BudgetError::Overflow)?;
        let mut values = Buffer::new();
        values.fill(budget, count, value)?;
        Ok(Self {
            budget,
            pixels,
            values,
        })
    }

    /// The box.
    #[must_use]
    pub const fn pixels(&self) -> &PixelBox {
        &self.pixels
    }

    /// All values, row by row.
    #[must_use]
    pub fn values(&self) -> &[T] {
        &self.values
    }

    /// All values for writing.
    pub fn values_mut(&mut self) -> &mut [T] {
        &mut self.values
    }

    /// Moves the box, not the values.
    #[must_use]
    pub fn moved(mut self, x: i32, y: i32) -> Self {
        self.pixels = self.pixels.moved(x, y);
        self
    }

    fn range(&self, y: i32) -> Option<Range<usize>> {
        if y >= self.pixels.bottom {
            return None;
        }
        let row = usize::try_from(i64::from(y) - i64::from(self.pixels.top)).ok()?;
        let width = self.pixels.width();
        let start = row.checked_mul(width)?;
        Some(start..start.checked_add(width)?)
    }

    /// The values of a row, empty when it is outside.
    #[must_use]
    pub fn row(&self, y: i32) -> &[T] {
        self.range(y)
            .and_then(|range| self.values.get(range))
            .unwrap_or_default()
    }

    /// The values of a row for writing, empty when it is outside.
    pub fn row_mut(&mut self, y: i32) -> &mut [T] {
        self.range(y)
            .and_then(|range| self.values.get_mut(range))
            .unwrap_or_default()
    }

    fn columns(&self, from: i32, to: i32) -> Range<usize> {
        let index = |x: i32| {
            let x = x.clamp(self.pixels.left, self.pixels.right.max(self.pixels.left));
            usize::try_from(i64::from(x) - i64::from(self.pixels.left)).unwrap_or(0)
        };
        index(from)..index(to).max(index(from))
    }

    /// The values of a row from column `from` to the one before `to`, without those outside the box.
    #[must_use]
    pub fn cut(&self, y: i32, from: i32, to: i32) -> &[T] {
        self.row(y).get(self.columns(from, to)).unwrap_or_default()
    }

    /// [`Plane::cut`] for writing.
    pub fn cut_mut(&mut self, y: i32, from: i32, to: i32) -> &mut [T] {
        let columns = self.columns(from, to);
        self.row_mut(y).get_mut(columns).unwrap_or_default()
    }

    /// The rows with their numbers.
    pub fn rows(&self) -> impl Iterator<Item = (i32, &[T])> {
        (self.pixels.top..).zip(self.values.chunks_exact(self.pixels.width().max(1)))
    }

    /// The rows with their numbers for writing.
    pub fn rows_mut(&mut self) -> impl Iterator<Item = (i32, &mut [T])> {
        let width = self.pixels.width().max(1);
        (self.pixels.top..).zip(self.values.chunks_exact_mut(width))
    }
}

impl<T: Copy + Send> Plane<'_, T> {
    /// Calls `work` with the number of each row of `region` and its values there, on the threads that a step of so many pixels
    /// is worth, each with at least `least` of them. The flag is polled for each band.
    ///
    /// # Errors
    ///
    /// [`Cancelled`].
    pub fn each_row(
        &mut self,
        region: &PixelBox,
        (crew, least): (&dyn Crew, usize),
        cancel: Cancel<'_>,
        work: impl Fn(i32, &mut [T]) + Sync,
    ) -> Result<(), Cancelled> {
        let region = region.intersect(&self.pixels);
        let width = self.pixels.width();
        let columns = self.columns(region.left, region.right);
        let rows = self
            .range(region.top)
            .zip(self.range(region.bottom.saturating_sub(1)));
        let Some((first, last)) = rows.filter(|_| !region.is_empty()) else {
            return Ok(());
        };
        let values = self.values.get_mut(first.start..last.end);
        let crew = (crew, least);
        bands::each_row(
            crew,
            values.unwrap_or_default(),
            width,
            region.top,
            cancel,
            |y, row| {
                if let Some(row) = row.get_mut(columns.clone()) {
                    work(y, row);
                }
            },
        )
    }
}

impl<T> Drop for Plane<'_, T> {
    fn drop(&mut self) {
        self.values.release(self.budget);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_plane_has_the_pixels_of_its_box_and_no_others() {
        let budget = Budget::new(100);
        let pixels = PixelBox {
            left: -2,
            top: 5,
            right: 3,
            bottom: 7,
        };
        let mut plane = Plane::new(&budget, pixels, 0_u8).unwrap();
        assert_eq!(budget.used(), 10);

        plane.cut_mut(6, -9, 0).fill(1);
        plane.cut_mut(5, 2, 90).fill(2);
        plane.cut_mut(7, -9, 90).fill(3);

        assert_eq!(plane.row(5), [0, 0, 0, 0, 2]);
        assert_eq!(plane.row(6), [1, 1, 0, 0, 0]);
        assert_eq!(plane.cut(6, -1, 1), [1, 0]);
        assert!(plane.row(4).is_empty() && plane.row(7).is_empty());
        assert!(plane.cut(5, 3, 9).is_empty() && plane.cut(5, 2, 1).is_empty());
        assert_eq!(plane.moved(1, 1).row(6), [0, 0, 0, 0, 2]);
        assert_eq!(budget.used(), 0);
    }
}
