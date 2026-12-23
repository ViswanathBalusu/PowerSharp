//! The Gaussian blur of premultiplied RGBA8 in place (T26.08.05, FR-NAT-070), with the arithmetic of the managed `GaussianBlur` and
//! `BoxBlurApproximation` (spec 25 FR-RAS-231, open question 8).
//!
//! Each axis goes to 16-bit samples: up to a sigma of 8 with a kernel of `ceil(3 sigma)` samples to each side, whose weights are
//! integers that sum to 65,536, and above it with three box filters. Outside the image everything is transparent.

use ps_geom::budget::{Budget, BudgetError};
use ps_geom::buffer::Buffer;
use ps_geom::math;
use ps_raster::{Cancel, RasterError, SurfaceMut};

/// Above this standard deviation three boxes replace the kernel.
pub const BOX_THRESHOLD: f64 = 8.0;

/// 3 x sqrt(2 pi) / 4, the size of a box for a standard deviation of 1.
const BOX_SIZE_FACTOR: f64 = 1.879_971_205_973_250_3;

/// The largest standard deviation that an axis uses.
const MAX_SIGMA: f64 = 65_536.0;

const WEIGHT_ONE: u32 = 65_536;

/// The most samples of the kernel to one side of its centre.
const MAX_REACH: usize = 24;

/// A pixel of 16-bit samples.
type Wide = [u16; 4];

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

fn widen(pixel: [u8; 4]) -> Wide {
    pixel.map(|value| u16::from(value) * 257)
}

fn narrow(pixel: Wide) -> [u8; 4] {
    pixel.map(|value| (((u32::from(value) * 255) + 32_767) / 65_535) as u8)
}

/// The kernel over a line. The weights sum to 65,536, so the sums stay in 32 bits.
fn convolve(line: &[Wide], output: &mut [Wide], reach: usize, weights: &[u32]) {
    for (x, pixel) in output.iter_mut().enumerate() {
        let samples = line.iter().skip(x.saturating_sub(reach));
        let mut sums = [32_768_u32; 4];
        for (sample, weight) in samples.zip(weights.iter().skip(reach.saturating_sub(x))) {
            for (sum, &value) in sums.iter_mut().zip(sample) {
                *sum = sum.wrapping_add(weight.wrapping_mul(u32::from(value)));
            }
        }
        *pixel = sums.map(|sum| (sum >> 16) as u16);
    }
}

/// The mean, rounded half up, of the `left` samples before each pixel, the pixel and the `right` samples after it.
fn mean(line: &[Wide], output: &mut [Wide], (left, right): (usize, usize)) {
    let size = (left as u64) + (right as u64) + 1;
    let half = size / 2;
    let mut sums = [0_u64; 4];
    for sample in line.iter().take(right) {
        for (sum, &value) in sums.iter_mut().zip(sample) {
            *sum += u64::from(value);
        }
    }
    let mut entering = line.iter().skip(right);
    let mut leaving = line.iter();
    for (x, pixel) in output.iter_mut().enumerate() {
        if let Some(sample) = entering.next() {
            for (sum, &value) in sums.iter_mut().zip(sample) {
                *sum += u64::from(value);
            }
        }
        *pixel = sums.map(|sum| ((sum + half) / size) as u16);
        if x >= left
            && let Some(sample) = leaving.next()
        {
            for (sum, &value) in sums.iter_mut().zip(sample) {
                *sum -= u64::from(value);
            }
        }
    }
}

/// The buffers of a blur.
#[derive(Debug, Default)]
struct Scratch {
    /// The pixels between the two passes.
    middle: Buffer<Wide>,
    line: Buffer<Wide>,
    spare: Buffer<Wide>,
}

impl Scratch {
    /// Filters `count` pixels, which the boxes extend to both sides.
    fn run(
        &mut self,
        filter: &Filter,
        pixels: impl Iterator<Item = Wide>,
        count: usize,
        budget: &Budget,
    ) -> Result<&[Wide], BudgetError> {
        // A box spreads a line beyond its ends, and the next one brings a part of that back.
        let margin = match filter {
            Filter::Kernel { .. } => 0,
            Filter::Boxes(boxes) => boxes.iter().map(|&(left, right)| left.max(right)).sum(),
        };
        let length = count.saturating_add(2 * margin);
        for buffer in [&mut self.line, &mut self.spare] {
            if buffer.len() != length {
                buffer.clear();
                buffer.fill(budget, length, [0; 4])?;
            }
        }
        self.line.fill_with(|| [0; 4]);
        for (target, pixel) in self.line.iter_mut().skip(margin).zip(pixels) {
            *target = pixel;
        }
        match filter {
            Filter::Kernel { reach, weights } => {
                let weights = weights.get(..=2 * reach).unwrap_or(weights);
                convolve(&self.line, &mut self.spare, *reach, weights);
            }
            Filter::Boxes([first, second, third]) => {
                mean(&self.line, &mut self.spare, *first);
                mean(&self.spare, &mut self.line, *second);
                mean(&self.line, &mut self.spare, *third);
            }
        }
        Ok(self.spare.get(margin..margin + count).unwrap_or_default())
    }

    fn blur(
        &mut self,
        image: &mut SurfaceMut<'_>,
        filters: [Option<Filter>; 2],
        budget: &Budget,
        cancel: Cancel<'_>,
    ) -> Result<(), RasterError> {
        let [horizontal, vertical] = filters;
        let (Ok(width), Ok(height)) = (
            usize::try_from(image.width()),
            usize::try_from(image.height()),
        ) else {
            return Err(BudgetError::OutOfMemory.into());
        };
        let count = width.checked_mul(height).ok_or(BudgetError::OutOfMemory)?;
        let mut middle = core::mem::take(&mut self.middle);
        let mut passes = || {
            middle.fill(budget, count, [0; 4])?;
            for (y, row) in (0_u32..).zip(middle.chunks_exact_mut(width)) {
                cancel.check_row(y)?;
                let pixels = image.row(y).unwrap_or_default().as_chunks().0;
                let pixels = pixels.iter().map(|&pixel| widen(pixel));
                match &horizontal {
                    Some(filter) => {
                        let blurred = self.run(filter, pixels, width, budget)?;
                        for (target, &pixel) in row.iter_mut().zip(blurred) {
                            *target = pixel;
                        }
                    }
                    None => {
                        for (target, pixel) in row.iter_mut().zip(pixels) {
                            *target = pixel;
                        }
                    }
                }
            }
            cancel.check()?;
            if let Some(filter) = &vertical {
                for (count, x) in (0_u32..).zip(0..width) {
                    cancel.check_row(count)?;
                    let pixels = middle.iter().skip(x).step_by(width).copied();
                    let blurred = self.run(filter, pixels, height, budget)?;
                    for (target, &pixel) in middle.iter_mut().skip(x).step_by(width).zip(blurred) {
                        *target = pixel;
                    }
                }
                cancel.check()?;
            }
            for (y, row) in (0_u32..).zip(middle.chunks_exact(width)) {
                let target = image.row_mut(y).unwrap_or_default().as_chunks_mut().0;
                for (target, &pixel) in target.iter_mut().zip(row) {
                    *target = narrow(pixel);
                }
            }
            Ok(())
        };
        let result = passes();
        self.middle = middle;
        result
    }
}

/// Blurs premultiplied pixels in place. A standard deviation of 0, below it or NaN leaves its axis as it is. The image is written
/// only when the call succeeds.
///
/// # Errors
///
/// [`RasterError`]; the flag is polled between the passes and every 64 rows or columns.
pub fn blur(
    image: &mut SurfaceMut<'_>,
    sigma_x: f64,
    sigma_y: f64,
    budget: &Budget,
    cancel: Cancel<'_>,
) -> Result<(), RasterError> {
    let filters = [filter(sigma_x), filter(sigma_y)];
    if image.geometry().is_empty() || filters.iter().all(Option::is_none) {
        return Ok(());
    }
    let mut scratch = Scratch::default();
    let result = scratch.blur(image, filters, budget, cancel);
    for mut buffer in [scratch.middle, scratch.line, scratch.spare] {
        buffer.release(budget);
    }
    result
}
