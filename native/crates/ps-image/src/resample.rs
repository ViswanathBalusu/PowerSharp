//! Resampling of premultiplied RGBA8 to another size (T26.08.04, FR-NAT-070), with the arithmetic of the managed `Resampler` (spec 14):
//! two separable passes with 14-bit weights over 15-bit intermediate samples. The weights of a pixel are normalized over the source
//! samples that exist, and their support grows with the reduction.

use ps_geom::budget::{Budget, BudgetError};
use ps_geom::buffer::Buffer;
use ps_geom::math;
use ps_raster::{Cancel, ImageRef, RasterError, SurfaceMut};

const WEIGHT_BITS: u32 = 14;
const WEIGHT_ONE: i32 = 1 << WEIGHT_BITS;

/// An intermediate sample is a byte times 128.
const INTERMEDIATE_BITS: u32 = 7;
const INTERMEDIATE_MAX: i32 = 255 << INTERMEDIATE_BITS;

/// The filters in the order of `ResampleFilter`.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Filter {
    /// The source pixel at the centre.
    Nearest,
    /// The mean of the covered pixels.
    Box,
    /// Linear interpolation.
    Triangle,
    /// The cubic through the samples.
    CatmullRom,
    /// The cubic with B = C = 1/3.
    MitchellNetravali,
    /// The sinc with three lobes.
    Lanczos3,
}

impl Filter {
    /// The filter of an ABI value.
    #[must_use]
    pub const fn from_abi(value: u32) -> Option<Self> {
        Some(match value {
            0 => Self::Nearest,
            1 => Self::Box,
            2 => Self::Triangle,
            3 => Self::CatmullRom,
            4 => Self::MitchellNetravali,
            5 => Self::Lanczos3,
            _ => return None,
        })
    }

    /// Twice the reach of the kernel, in samples.
    const fn doubled_radius(self) -> i128 {
        match self {
            Self::Nearest => 0,
            Self::Box => 1,
            Self::Triangle => 2,
            Self::CatmullRom | Self::MitchellNetravali => 4,
            Self::Lanczos3 => 6,
        }
    }

    fn weight(self, x: f64) -> f64 {
        let x = x.abs();
        match self {
            Self::Nearest | Self::Box if x < 0.5 => 1.0,
            Self::Triangle if x < 1.0 => 1.0 - x,
            Self::CatmullRom if x < 1.0 => (((1.5 * x) - 2.5) * x * x) + 1.0,
            Self::CatmullRom if x < 2.0 => (((((-0.5 * x) + 2.5) * x) - 4.0) * x) + 2.0,
            Self::MitchellNetravali if x < 1.0 => {
                ((((7.0 * x) - 12.0) * x * x) + (16.0 / 3.0)) / 6.0
            }
            Self::MitchellNetravali if x < 2.0 => {
                (((((((-7.0 / 3.0) * x) + 12.0) * x) - 20.0) * x) + (32.0 / 3.0)) / 6.0
            }
            Self::Lanczos3 if x == 0.0 => 1.0,
            Self::Lanczos3 if x < 3.0 => {
                let angle = core::f64::consts::PI * x;
                3.0 * math::sin(angle) * math::sin(angle / 3.0) / (angle * angle)
            }
            _ => 0.0,
        }
    }
}

/// The source sample under the centre of a destination sample.
fn nearest(index: u32, source: u32, destination: u32) -> u32 {
    let at = ((2 * u128::from(index)) + 1) * u128::from(source);
    (at / (2 * u128::from(destination.max(1)))) as u32
}

/// The weights of a destination sample, for the source samples from `start` on.
#[derive(Debug, Clone, Copy)]
struct Range {
    start: usize,
    /// The place of the first weight.
    first: usize,
    count: usize,
}

/// The weights of an axis.
#[derive(Debug, Default)]
struct Table {
    ranges: Buffer<Range>,
    weights: Buffer<i32>,
    values: Buffer<f64>,
    quantized: Buffer<i32>,
}

impl Table {
    fn build(
        &mut self,
        filter: Filter,
        source: u32,
        destination: u32,
        budget: &Budget,
    ) -> Result<(), BudgetError> {
        let step = 2 * i128::from(destination);
        let longest = source.max(destination);
        let reach = filter.doubled_radius() * i128::from(longest);
        let divisor = 2.0 * f64::from(longest);
        for index in 0..destination {
            // In units of a source sample / step, so that the ranges are exact.
            let center =
                (((i128::from(index) * 2) + 1) * i128::from(source)) - i128::from(destination);
            let low = (-(reach - center).div_euclid(step)).max(0);
            let high = (center + reach)
                .div_euclid(step)
                .min(i128::from(source) - 1);
            self.values.clear();
            let mut sum = 0.0;
            for sample in low..=high {
                let distance = ((step * sample) - center) as i64 as f64 / divisor;
                let weight = filter.weight(distance);
                self.values.push(budget, weight)?;
                sum += weight;
            }
            let first = self.weights.len();
            let mut start = low as usize;
            if sum > 0.0 {
                start += self.quantize(sum, budget)?;
            } else {
                start = nearest(index, source, destination) as usize;
                self.weights.push(budget, WEIGHT_ONE)?;
            }
            let count = self.weights.len() - first;
            self.ranges.push(
                budget,
                Range {
                    start,
                    first,
                    count,
                },
            )?;
        }
        Ok(())
    }

    /// Adds the values as integers that sum to [`WEIGHT_ONE`], without the zeros at both ends, and counts those at the start.
    fn quantize(&mut self, sum: f64, budget: &Budget) -> Result<usize, BudgetError> {
        self.quantized.clear();
        let mut total = 0_i32;
        let mut largest = (0, i32::MIN);
        for (index, value) in self.values.iter().enumerate() {
            let weight = (value / sum * f64::from(WEIGHT_ONE)).round() as i32;
            self.quantized.push(budget, weight)?;
            total = total.wrapping_add(weight);
            if weight > largest.1 {
                largest = (index, weight);
            }
        }
        if let Some(weight) = self.quantized.get_mut(largest.0) {
            *weight = weight.wrapping_add(WEIGHT_ONE.wrapping_sub(total));
        }
        let skipped = self
            .quantized
            .iter()
            .take_while(|&&weight| weight == 0)
            .count();
        let trailing = self
            .quantized
            .iter()
            .rev()
            .take_while(|&&weight| weight == 0)
            .count();
        let kept = self.quantized.len().saturating_sub(trailing);
        for &weight in self.quantized.get(skipped..kept).unwrap_or_default() {
            self.weights.push(budget, weight)?;
        }
        Ok(skipped)
    }

    fn weights(&self, range: &Range) -> &[i32] {
        self.weights
            .get(range.first..range.first + range.count)
            .unwrap_or_default()
    }

    /// Whether every sample is the source sample at its place.
    fn is_identity(&self, source: u32, destination: u32) -> bool {
        source == destination
            && self
                .ranges
                .iter()
                .enumerate()
                .all(|(index, range)| range.start == index && range.count == 1)
    }

    /// The most source rows that must be kept at a time.
    fn window(&self) -> usize {
        let mut end = 0;
        let mut window = 1;
        for range in self.ranges.iter() {
            end = end.max(range.start + range.count);
            window = window.max(end - range.start);
        }
        window
    }

    fn release(&mut self, budget: &Budget) {
        self.ranges.release(budget);
        self.weights.release(budget);
        self.values.release(budget);
        self.quantized.release(budget);
    }
}

/// The buffers of a call.
#[derive(Debug, Default)]
struct Scratch {
    columns: Table,
    rows: Table,
    /// The last source rows after the first pass, as a ring.
    ring: Buffer<[u16; 4]>,
    sums: Buffer<[i32; 4]>,
}

fn add(sums: &mut [i32; 4], weight: i32, pixel: [i32; 4]) {
    for (sum, value) in sums.iter_mut().zip(pixel) {
        *sum = sum.wrapping_add(weight.wrapping_mul(value));
    }
}

fn round(sum: i32, shift: u32, max: i32) -> i32 {
    (sum.wrapping_add(1 << (shift - 1)) >> shift).clamp(0, max)
}

impl Scratch {
    fn resample(
        &mut self,
        source: &ImageRef<'_>,
        target: &mut SurfaceMut<'_>,
        filter: Filter,
        budget: &Budget,
        cancel: Cancel<'_>,
    ) -> Result<(), RasterError> {
        let (from, to) = (
            (source.width(), source.height()),
            (target.width(), target.height()),
        );
        if filter == Filter::Nearest {
            return copy_nearest(source, target, cancel);
        }
        self.columns.build(filter, from.0, to.0, budget)?;
        self.rows.build(filter, from.1, to.1, budget)?;
        if self.columns.is_identity(from.0, to.0) && self.rows.is_identity(from.1, to.1) {
            return copy_nearest(source, target, cancel);
        }
        let width = self.columns.ranges.len();
        let capacity = self.rows.window();
        let pixels = width
            .checked_mul(capacity)
            .ok_or(BudgetError::OutOfMemory)?;
        self.ring.fill(budget, pixels, [0; 4])?;
        self.sums.fill(budget, width, [0; 4])?;

        let first = self.rows.ranges.iter().map(|range| range.start).min();
        let mut produced = first.unwrap_or(0);
        for ((y, range), output) in (0_u32..)
            .zip(self.rows.ranges.iter())
            .zip(target.rows_mut())
        {
            cancel.check_row(y)?;
            while produced < range.start + range.count {
                let row = u32::try_from(produced)
                    .ok()
                    .and_then(|row| source.row(row))
                    .unwrap_or_default();
                let place = (produced % capacity) * width;
                if let Some(ring) = self.ring.get_mut(place..place + width) {
                    horizontal(&self.columns, row.as_chunks().0, ring);
                }
                produced += 1;
            }
            self.sums.fill_with(|| [0; 4]);
            for (row, &weight) in (range.start..).zip(self.rows.weights(range)) {
                let place = (row % capacity) * width;
                let ring = self.ring.get(place..place + width).unwrap_or_default();
                for (sums, pixel) in self.sums.iter_mut().zip(ring) {
                    add(sums, weight, pixel.map(i32::from));
                }
            }
            for (pixel, sums) in output
                .as_chunks_mut::<4>()
                .0
                .iter_mut()
                .zip(self.sums.iter())
            {
                let [red, green, blue, alpha] =
                    sums.map(|sum| round(sum, WEIGHT_BITS + INTERMEDIATE_BITS, 255));
                // A color above its alpha is not premultiplied.
                *pixel = [red.min(alpha), green.min(alpha), blue.min(alpha), alpha]
                    .map(|value| value as u8);
            }
        }
        Ok(())
    }
}

fn horizontal(columns: &Table, source: &[[u8; 4]], output: &mut [[u16; 4]]) {
    for (pixel, range) in output.iter_mut().zip(columns.ranges.iter()) {
        let samples = source.get(range.start..).unwrap_or_default();
        let mut sums = [0; 4];
        for (sample, &weight) in samples.iter().zip(columns.weights(range)) {
            add(&mut sums, weight, sample.map(i32::from));
        }
        *pixel =
            sums.map(|sum| round(sum, WEIGHT_BITS - INTERMEDIATE_BITS, INTERMEDIATE_MAX) as u16);
    }
}

fn copy_nearest(
    source: &ImageRef<'_>,
    target: &mut SurfaceMut<'_>,
    cancel: Cancel<'_>,
) -> Result<(), RasterError> {
    let (width, height) = (target.width(), target.height());
    for (y, output) in (0_u32..).zip(target.rows_mut()) {
        cancel.check_row(y)?;
        let row = source.row(nearest(y, source.height(), height));
        let row = row.unwrap_or_default().as_chunks::<4>().0;
        for (x, pixel) in (0_u32..).zip(output.as_chunks_mut().0) {
            let sample = row.get(nearest(x, source.width(), width) as usize);
            *pixel = sample.copied().unwrap_or_default();
        }
    }
    Ok(())
}

/// Fills `target` with `source` in the size of the target. An empty source leaves the target as it is.
///
/// # Errors
///
/// [`RasterError`]; the flag is polled every 64 rows. A part of the target may be written then.
pub fn resample(
    source: &ImageRef<'_>,
    target: &mut SurfaceMut<'_>,
    filter: Filter,
    budget: &Budget,
    cancel: Cancel<'_>,
) -> Result<(), RasterError> {
    if source.geometry().is_empty() || target.geometry().is_empty() {
        return Ok(());
    }
    let mut scratch = Scratch::default();
    let result = scratch.resample(source, target, filter, budget, cancel);
    scratch.columns.release(budget);
    scratch.rows.release(budget);
    scratch.ring.release(budget);
    scratch.sums.release(budget);
    result
}
