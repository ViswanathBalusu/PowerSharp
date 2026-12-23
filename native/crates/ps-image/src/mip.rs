//! Images at half, a quarter and so on of their size (FR-RAS-173, T26.08.02), as the managed `MipPyramid`.
//!
//! `HighQuality` samples such a level when an image is drawn at less than half its size, so that no texel is left out. A pixel
//! of a level is the rounded mean of 2 x 2 pixels of the one before; the last column or row counts twice when it has no
//! neighbor.

use core::ops::RangeInclusive;

use ps_geom::budget::{Budget, BudgetError};
use ps_geom::buffer::Buffer;
use ps_raster::{BYTES_PER_PIXEL, ImageRef};

use crate::sample::{Axis, Outside, Texels};

/// The most levels; an image has fewer pixels than this many halvings need.
const MAX_LEVEL: u32 = 30;

/// The level for an image that is drawn at a scale: the most halvings that leave at least as many texels as pixels.
#[must_use]
pub fn level_for(scale: f64) -> u32 {
    if scale.is_nan() || scale <= 0.0 || scale >= 0.5 {
        return 0;
    }
    (0..MAX_LEVEL)
        .find(|&level| scale * f64::from(2_u32 << level) > 1.0)
        .unwrap_or(MAX_LEVEL)
}

#[derive(Debug)]
struct Level {
    pixels: Buffer<u8>,
    width: u32,
    height: u32,
}

/// An image, or a smaller copy of it.
#[derive(Debug, Clone, Copy)]
pub struct ImageLevel<'a> {
    /// The pixels.
    pub image: ImageRef<'a>,
    /// How often the size was halved, 0 for the image itself.
    pub level: u32,
}
/// The levels of a part of an image, made when they are asked for. Its owner releases it.
#[derive(Debug)]
pub struct Pyramid<'a> {
    source: ImageRef<'a>,
    columns: RangeInclusive<i32>,
    rows: RangeInclusive<i32>,
    levels: Buffer<Level>,
}

fn count(range: &RangeInclusive<i32>) -> u32 {
    range.end().abs_diff(*range.start()).saturating_add(1)
}

/// The means of 2 x 2 texels, the first of which are at `left` and `top`.
fn halve(
    texels: &Texels<'_>,
    [left, top]: [i32; 2],
    [width, height]: [u32; 2],
    budget: &Budget,
) -> Result<Level, BudgetError> {
    let (half_width, half_height) = (width.div_ceil(2), height.div_ceil(2));
    let row_bytes = usize::try_from(half_width)
        .ok()
        .and_then(|width| width.checked_mul(BYTES_PER_PIXEL))
        .ok_or(BudgetError::Overflow)?;
    let bytes = usize::try_from(half_height)
        .ok()
        .and_then(|height| height.checked_mul(row_bytes))
        .ok_or(BudgetError::Overflow)?;
    let mut pixels = Buffer::new();
    pixels.fill(budget, bytes, 0_u8)?;
    for (row, target) in (top..).step_by(2).zip(pixels.chunks_mut(row_bytes)) {
        let (target, _) = target.as_chunks_mut::<BYTES_PER_PIXEL>();
        for (column, pixel) in (left..).step_by(2).zip(target) {
            // The axes repeat the last texel for the one after it.
            let [first, second, third, fourth] = [
                texels.at(column, row),
                texels.at(column + 1, row),
                texels.at(column, row + 1),
                texels.at(column + 1, row + 1),
            ]
            .map(|texel| texel.map(u32::from));
            let sums = first.into_iter().zip(second).zip(third).zip(fourth);
            for (value, (((a, b), c), d)) in pixel.iter_mut().zip(sums) {
                *value = ((a + b + c + d + 2) >> 2) as u8;
            }
        }
    }
    Ok(Level {
        pixels,
        width: half_width,
        height: half_height,
    })
}

impl<'a> Pyramid<'a> {
    /// The levels of the texels in both ranges, which lie in the image.
    #[must_use]
    pub const fn new(
        source: ImageRef<'a>,
        columns: RangeInclusive<i32>,
        rows: RangeInclusive<i32>,
    ) -> Self {
        Self {
            source,
            columns,
            rows,
            levels: Buffer::new(),
        }
    }

    /// Makes the levels up to `level`; the last one that there is, which has one pixel or is `level`.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn build(&mut self, level: u32, budget: &Budget) -> Result<u32, BudgetError> {
        loop {
            let built = u32::try_from(self.levels.len()).unwrap_or(u32::MAX);
            if built >= level {
                return Ok(level);
            }
            let (texels, origin, size) = match self.levels.last() {
                Some(last) => {
                    let Some(image) = last.image() else {
                        return Ok(built);
                    };
                    let columns = Axis::whole(last.width, Outside::Clamp);
                    let rows = Axis::whole(last.height, Outside::Clamp);
                    let texels = Texels {
                        image,
                        columns,
                        rows,
                    };
                    (texels, [0, 0], [last.width, last.height])
                }
                None => {
                    let texels = Texels {
                        image: self.source,
                        columns: Axis::new(&self.columns, Outside::Clamp),
                        rows: Axis::new(&self.rows, Outside::Clamp),
                    };
                    let origin = [*self.columns.start(), *self.rows.start()];
                    (texels, origin, [count(&self.columns), count(&self.rows)])
                }
            };
            if size.iter().all(|&side| side <= 1) {
                return Ok(built);
            }
            let next = halve(&texels, origin, size, budget)?;
            if let Err(error) = self.levels.reserve_one(budget) {
                next.release(budget);
                return Err(error);
            }
            self.levels.push(budget, next)?;
        }
    }
    /// A level that [`Pyramid::build`] made, from 1.
    #[must_use]
    pub fn level(&self, level: u32) -> Option<ImageRef<'_>> {
        let index = usize::try_from(level).ok()?.checked_sub(1)?;
        self.levels.get(index)?.image()
    }

    /// Frees the memory.
    pub fn release(mut self, budget: &Budget) {
        while let Some(level) = self.levels.pop() {
            level.release(budget);
        }
        self.levels.release(budget);
    }
}

impl Level {
    fn image(&self) -> Option<ImageRef<'_>> {
        ImageRef::from_slice(&self.pixels, self.width, self.height)
    }

    fn release(mut self, budget: &Budget) {
        self.pixels.release(budget);
    }
}
