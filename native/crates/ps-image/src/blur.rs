//! The Gaussian blur (T26.08.05, T26.09.04, FR-NAT-070), of premultiplied RGBA8 in place and of planes of 16-bit samples, with the arithmetic of the managed `GaussianBlur` and
//! `BoxBlurApproximation` (spec 25 FR-RAS-231, open question 8).
//!
//! Each axis goes to 16-bit samples: up to a sigma of 8 with a kernel of `ceil(3 sigma)` samples to each side, whose weights are
//! integers that sum to 65,536, and above it with three box filters. Outside the image everything is transparent.

use ps_geom::budget::{Budget, BudgetError};
use ps_geom::buffer::Buffer;
use ps_geom::math;
use ps_raster::{Cancel, PixelBox, Plane, RasterError, SurfaceMut};

/// Above this standard deviation three boxes replace the kernel.
pub const BOX_THRESHOLD: f64 = 8.0;

/// 3 x sqrt(2 pi) / 4, the size of a box for a standard deviation of 1.
const BOX_SIZE_FACTOR: f64 = 1.879_971_205_973_250_3;

/// The largest standard deviation that an axis uses.
const MAX_SIGMA: f64 = 65_536.0;

const WEIGHT_ONE: u32 = 65_536;

/// The most samples of the kernel to one side of its centre.
const MAX_REACH: usize = 24;

/// The filter of an axis.
#[derive(Debug, Clone, Copy)]
enum Filter {
    /// The weights of a kernel that reaches `reach` samples to each side, from its first sample.
    Kernel {
        reach: usize,
        weights: [u32; (2 * MAX_REACH) + 1],
    },
    /// The samples that each box takes before and after a pixel.
    Boxes([(usize, usize); 3]),
}

/// The weights at the offsets 0 to `reach` of a standard deviation in (0, 8].
fn side_weights(sigma: f64, reach: usize) -> [i64; MAX_REACH + 1] {
    // The Gaussian, summed from its smallest term up.
    let mut exact = [0.0_f64; MAX_REACH + 1];
    let two_sigma_squared = 2.0 * sigma * sigma;
    let mut sides = 0.0;
    for (offset, value) in exact.iter_mut().enumerate().take(reach + 1).skip(1).rev() {
        let distance = offset as f64;
        *value = math::exp(-(distance * distance) / two_sigma_squared);
        sides += *value;
    }
    let total = 1.0 + (2.0 * sides);
    let [center, side_values @ ..] = &mut exact;
    *center = 1.0 * f64::from(WEIGHT_ONE) / total;

    let mut weights = [0_i64; MAX_REACH + 1];
    let [center_weight, side_weights @ ..] = &mut weights;
    let mut remaining = i64::from(WEIGHT_ONE);
    for (weight, value) in side_weights
        .iter_mut()
        .zip(side_values.iter_mut())
        .take(reach)
    {
        *value = *value * f64::from(WEIGHT_ONE) / total;
        *weight = (*value + 0.5).floor() as i64;
        remaining -= 2 * *weight;
    }

    // The centre takes the rest. It comes within one unit of its exact value by moving the pairs that were rounded the furthest.
    loop {
        let excess = remaining as f64 - *center;
        let step = if excess > 1.0 {
            1
        } else if excess < -1.0 {
            -1
        } else {
            break;
        };
        // The lowest error of the weights to raise, the highest of those to lower; the first on a tie.
        let mut best: Option<(f64, &mut i64)> = None;
        for (weight, value) in side_weights.iter_mut().zip(side_values.iter()).take(reach) {
            let error = (*weight as f64 - *value) * f64::from(step);
            if best.as_ref().is_none_or(|(lowest, _)| error < *lowest) {
                best = Some((error, weight));
            }
        }
        let Some((_, weight)) = best else {
            break;
        };
        *weight += i64::from(step);
        remaining -= 2 * i64::from(step);
    }
    *center_weight = remaining;
    weights
}

/// The filter of a standard deviation; `None` leaves the axis as it is.
fn filter(sigma: f64) -> Option<Filter> {
    if sigma.is_nan() || sigma <= 0.0 {
        return None;
    }
    if sigma > BOX_THRESHOLD {
        let size = ((sigma.min(MAX_SIGMA) * BOX_SIZE_FACTOR) + 0.5).floor() as usize;
        let half = size / 2;
        return Some(Filter::Boxes(if size % 2 == 1 {
            [(half, half); 3]
        } else {
            [(half, half - 1), (half - 1, half), (half, half)]
        }));
    }
    let reach = ((3.0 * sigma).ceil() as usize).min(MAX_REACH);
    let sides = side_weights(sigma, reach);
    let mut weights = [0_u32; (2 * MAX_REACH) + 1];
    for (index, weight) in weights.iter_mut().enumerate().take((2 * reach) + 1) {
        *weight = sides
            .get(index.abs_diff(reach))
            .and_then(|&side| u32::try_from(side).ok())
            .unwrap_or(0);
    }
    Some(Filter::Kernel { reach, weights })
}

/// 8-bit samples as 16-bit ones.
#[must_use]
pub fn widen(pixel: [u8; 4]) -> [u16; 4] {
    pixel.map(|value| u16::from(value) * 257)
}

/// 16-bit samples as 8-bit ones, rounded to the nearest.
#[must_use]
pub fn narrow(pixel: [u16; 4]) -> [u8; 4] {
    pixel.map(|value| (((u32::from(value) * 255) + 32_767) / 65_535) as u8)
}

impl Filter {
    /// The samples that a pixel needs to each side.
    fn reach(&self) -> usize {
        match self {
            Self::Kernel { reach, .. } => *reach,
            Self::Boxes(boxes) => boxes.iter().map(|&(left, right)| left.max(right)).sum(),
        }
    }
}
/// How far a blur carries a pixel: three standard deviations, rounded up.
#[must_use]
pub fn half_width(sigma: f64) -> i32 {
    if sigma > 0.0 {
        (3.0 * sigma.min(MAX_SIGMA)).ceil() as i32
    } else {
        0
    }
}

/// Adds the samples of a row times a weight. The weights sum to 65,536, so the sums stay in 32 bits.
fn add_weighted<const N: usize>(sums: &mut [[u32; N]], samples: &[[u16; N]], weight: u32) {
    let (sums, samples) = (sums.as_flattened_mut(), samples.as_flattened());
    for (sum, &sample) in sums.iter_mut().zip(samples) {
        *sum = sum.wrapping_add(weight.wrapping_mul(u32::from(sample)));
    }
}

/// The columns that the vertical boxes filter at a time.
const COLUMNS: usize = 16;

/// The most samples side by side in a line: the channels of these columns.
const MAX_LANES: usize = 4 * COLUMNS;

/// The mean, rounded half up, of the `left` pixels before each pixel, the pixel and the `right` pixels after it. A pixel of the line has
/// `lanes` samples, at most [`MAX_LANES`].
fn mean(line: &[u16], output: &mut [u16], lanes: usize, (left, right): (usize, usize)) {
    let size = (left as u64) + (right as u64) + 1;
    let half = size / 2;
    // The quotient of a sum of `size` samples: with 46 bits after the point the product is exact enough for sizes below 2^15
    // and stays below 2^63.
    let inverse = (size < 1 << 15).then(|| (1_u64 << 46).div_ceil(size));
    let mut sums = [0_u64; MAX_LANES];
    let sums = sums.get_mut(..lanes).unwrap_or_default();
    let mut entering = line.chunks_exact(lanes);
    let mut leaving = line.chunks_exact(lanes);
    for pixel in entering.by_ref().take(right) {
        for (sum, &value) in sums.iter_mut().zip(pixel) {
            *sum += u64::from(value);
        }
    }
    for (x, target) in output.chunks_exact_mut(lanes).enumerate() {
        if let Some(pixel) = entering.next() {
            for (sum, &value) in sums.iter_mut().zip(pixel) {
                *sum += u64::from(value);
            }
        }
        match inverse {
            Some(inverse) => {
                for (value, &sum) in target.iter_mut().zip(sums.iter()) {
                    *value = ((sum + half).wrapping_mul(inverse) >> 46) as u16;
                }
            }
            None => {
                for (value, &sum) in target.iter_mut().zip(sums.iter()) {
                    *value = ((sum + half) / size) as u16;
                }
            }
        }
        if x >= left
            && let Some(pixel) = leaving.next()
        {
            for (sum, &value) in sums.iter_mut().zip(pixel) {
                *sum -= u64::from(value);
            }
        }
    }
}
/// `value` as an index; 0 below that.
fn index(value: i64) -> usize {
    usize::try_from(value).unwrap_or(0)
}

/// The buffers of a blur of samples of `N` channels.
struct Passes<'b, 'c, const N: usize> {
    budget: &'b Budget,
    cancel: Cancel<'c>,
    line: Buffer<[u16; N]>,
    spare: Buffer<[u16; N]>,
    sums: Buffer<[u32; N]>,
    block: Buffer<[[u16; N]; COLUMNS]>,
    spare_block: Buffer<[[u16; N]; COLUMNS]>,
}

impl<const N: usize> Drop for Passes<'_, '_, N> {
    fn drop(&mut self) {
        self.line.release(self.budget);
        self.spare.release(self.budget);
        self.sums.release(self.budget);
        self.block.release(self.budget);
        self.spare_block.release(self.budget);
    }
}

impl<const N: usize> Passes<'_, '_, N> {
    /// Blurs a row whose first sample is at `from` into the pixels from `to` on.
    fn row(
        &mut self,
        filter: &Filter,
        (from, source): (i32, &[[u16; N]]),
        (to, target): (i32, &mut [[u16; N]]),
    ) -> Result<(), BudgetError> {
        let offset = i64::from(to) - i64::from(from);
        let (reach, length) = (filter.reach(), target.len());
        match filter {
            Filter::Kernel { weights, .. } => {
                self.sums.fill(self.budget, length, [32_768; N])?;
                for (tap, &weight) in weights.iter().take((2 * reach) + 1).enumerate() {
                    // The source sample under the first pixel.
                    let first = offset + (tap as i64) - (reach as i64);
                    let sums = self.sums.get_mut(index(-first)..).unwrap_or_default();
                    let samples = source.get(index(first)..).unwrap_or_default();
                    add_weighted(sums, samples, weight);
                }
                for (pixel, sums) in target.iter_mut().zip(self.sums.iter()) {
                    *pixel = sums.map(|sum| (sum >> 16) as u16);
                }
            }
            Filter::Boxes(boxes) => {
                // The output and what its pixels need to both sides.
                let count = length.saturating_add(2 * reach);
                self.line.fill(self.budget, count, [0; N])?;
                if self.spare.len() != count {
                    self.spare.fill(self.budget, count, [0; N])?;
                }
                let first = offset - (reach as i64);
                let line = self.line.get_mut(index(-first)..).unwrap_or_default();
                let samples = source.get(index(first)..).unwrap_or_default();
                for (value, &sample) in line.iter_mut().zip(samples) {
                    *value = sample;
                }
                let [first, second, third] = *boxes;
                let line = self.line.as_flattened_mut();
                let spare = self.spare.as_flattened_mut();
                mean(line, spare, N, first);
                mean(spare, line, N, second);
                mean(line, spare, N, third);
                let blurred = self.spare.get(reach..).unwrap_or_default();
                for (pixel, &value) in target.iter_mut().zip(blurred) {
                    *pixel = value;
                }
            }
        }
        Ok(())
    }

    fn columns(
        &mut self,
        filter: &Filter,
        source: &Plane<'_, [u16; N]>,
        target: &mut Plane<'_, [u16; N]>,
    ) -> Result<(), RasterError> {
        let pixels = *target.pixels();
        let reach = filter.reach();
        let boxes = match filter {
            Filter::Kernel { weights, .. } => {
                for (y, row) in target.rows_mut() {
                    self.cancel.check_row(y.abs_diff(pixels.top))?;
                    self.sums.fill(self.budget, row.len(), [32_768; N])?;
                    let first = i64::from(y) - (reach as i64);
                    for (y, &weight) in (first..).zip(weights.iter().take((2 * reach) + 1)) {
                        let samples = i32::try_from(y).map_or(&[][..], |y| source.row(y));
                        add_weighted(&mut self.sums, samples, weight);
                    }
                    for (pixel, sums) in row.iter_mut().zip(self.sums.iter()) {
                        *pixel = sums.map(|sum| (sum >> 16) as u16);
                    }
                }
                return Ok(());
            }
            Filter::Boxes(boxes) => *boxes,
        };
        let count = pixels.height().saturating_add(2 * reach);
        self.spare_block
            .fill(self.budget, count, [[0; N]; COLUMNS])?;
        let first = i64::from(source.pixels().top) - i64::from(pixels.top) + (reach as i64);
        let mut left = pixels.left;
        while left < pixels.right {
            self.cancel.check()?;
            let right = left.saturating_add(COLUMNS as i32).min(pixels.right);
            self.block.fill(self.budget, count, [[0; N]; COLUMNS])?;
            let block = self.block.get_mut(index(first)..).unwrap_or_default();
            let rows = source.rows().skip(index(-first));
            for (block, (y, _)) in block.iter_mut().zip(rows) {
                for (value, &sample) in block.iter_mut().zip(source.cut(y, left, right)) {
                    *value = sample;
                }
            }
            let [first_box, second_box, third_box] = boxes;
            let block = self.block.as_flattened_mut().as_flattened_mut();
            let spare = self.spare_block.as_flattened_mut().as_flattened_mut();
            mean(block, spare, N * COLUMNS, first_box);
            mean(spare, block, N * COLUMNS, second_box);
            mean(block, spare, N * COLUMNS, third_box);
            let blurred = self.spare_block.get(reach..).unwrap_or_default();
            for (y, block) in (pixels.top..pixels.bottom).zip(blurred) {
                let row = target.cut_mut(y, left, right);
                for (pixel, &value) in row.iter_mut().zip(block) {
                    *pixel = value;
                }
            }
            left = right;
        }
        Ok(())
    }
}

/// The blurred pixels of `output`. The source is transparent outside its box. A standard deviation of 0, below it or NaN leaves its
/// axis as it is. What a pixel gets depends on the source only and not on the other pixels of `output`.
///
/// # Errors
///
/// [`RasterError`]; the flag is polled between the passes and every 64 rows or 16 columns.
pub fn blur_plane<'a, const N: usize>(
    source: &Plane<'_, [u16; N]>,
    output: PixelBox,
    (sigma_x, sigma_y): (f64, f64),
    budget: &'a Budget,
    cancel: Cancel<'_>,
) -> Result<Plane<'a, [u16; N]>, RasterError> {
    let mut passes = Passes {
        budget,
        cancel,
        line: Buffer::new(),
        spare: Buffer::new(),
        sums: Buffer::new(),
        block: Buffer::new(),
        spare_block: Buffer::new(),
    };
    let from = *source.pixels();
    let vertical = filter(sigma_y);
    // The rows that the output needs.
    let reach = vertical.as_ref().map_or(0, Filter::reach);
    let reach = i32::try_from(reach).unwrap_or(i32::MAX);
    let rows = PixelBox {
        top: from.top.max(output.top.saturating_sub(reach)),
        bottom: from.bottom.min(output.bottom.saturating_add(reach)),
        ..output
    };
    let rows = if rows.is_empty() || from.is_empty() {
        PixelBox::EMPTY
    } else {
        rows
    };
    let horizontal = filter(sigma_x);
    let mut middle = Plane::new(budget, rows, [0; N])?;
    let mut before: Option<i32> = None;
    for y in rows.top..rows.bottom {
        cancel.check_row(y.abs_diff(rows.top))?;
        let samples = source.row(y);
        match &horizontal {
            // A row without a sample stays transparent.
            Some(_) if samples.as_flattened().iter().all(|&value| value == 0) => {}
            Some(filter) => match before.filter(|&before| source.row(before) == samples) {
                Some(before) => {
                    let width = rows.width();
                    let first = index(i64::from(before) - i64::from(rows.top)) * width;
                    let last = index(i64::from(y) - i64::from(rows.top)) * width;
                    if let Some((done, rest)) = middle.values_mut().split_at_mut_checked(last) {
                        let done = done.get(first..).unwrap_or_default();
                        for (value, &blurred) in rest.iter_mut().zip(done).take(width) {
                            *value = blurred;
                        }
                    }
                }
                None => {
                    passes.row(filter, (from.left, samples), (rows.left, middle.row_mut(y)))?;
                    before = Some(y);
                }
            },
            None => {
                let samples = source.cut(y, output.left, output.right);
                let row = middle.cut_mut(y, from.left, from.right);
                for (value, &sample) in row.iter_mut().zip(samples) {
                    *value = sample;
                }
            }
        }
    }
    cancel.check()?;
    if vertical.is_none() && rows == output {
        return Ok(middle);
    }
    let mut result = Plane::new(budget, output, [0; N])?;
    match &vertical {
        Some(filter) => passes.columns(filter, &middle, &mut result)?,
        None => {
            for (y, row) in middle.rows() {
                for (value, &sample) in result.row_mut(y).iter_mut().zip(row) {
                    *value = sample;
                }
            }
        }
    }
    cancel.check()?;
    Ok(result)
}

/// Blurs premultiplied pixels in place. A standard deviation of 0, below it or NaN leaves its axis as it is. The image is written
/// only when the call succeeds.
///
/// # Errors
///
/// [`RasterError`]; the flag is polled between the passes and every 64 rows or 16 columns.
pub fn blur(
    image: &mut SurfaceMut<'_>,
    sigma_x: f64,
    sigma_y: f64,
    budget: &Budget,
    cancel: Cancel<'_>,
) -> Result<(), RasterError> {
    let is_filter = |sigma: f64| sigma > 0.0;
    if image.geometry().is_empty() || !(is_filter(sigma_x) || is_filter(sigma_y)) {
        return Ok(());
    }
    let (Ok(right), Ok(bottom)) = (i32::try_from(image.width()), i32::try_from(image.height()))
    else {
        return Err(BudgetError::OutOfMemory.into());
    };
    let pixels = PixelBox {
        left: 0,
        top: 0,
        right,
        bottom,
    };
    let mut source = Plane::new(budget, pixels, [0; 4])?;
    for (row, (_, wide)) in image.rows_mut().zip(source.rows_mut()) {
        for (value, &pixel) in wide.iter_mut().zip(row.as_chunks().0) {
            *value = widen(pixel);
        }
    }
    let blurred = blur_plane(&source, pixels, (sigma_x, sigma_y), budget, cancel)?;
    for (row, (_, wide)) in image.rows_mut().zip(blurred.rows()) {
        for (pixel, &value) in row.as_chunks_mut().0.iter_mut().zip(wide) {
            *pixel = narrow(value);
        }
    }
    Ok(())
}
