//! The Gaussian blur (T26.08.05, T26.09.04, FR-NAT-070), of premultiplied RGBA8 in place and of planes of 16-bit samples, with the arithmetic of the managed `BlurPlan` and
//! `BlurPasses` (spec 25 FR-RAS-231, open question 8, T25.14.05).
//!
//! The samples have 16 bits and the kernel of an axis has `ceil(3 sigma)` samples to each side, whose weights are integers that
//! sum to 65,536. Above a sigma of 8 the kernel runs on samples that are 2, 4, 8 and so on pixels apart: one level takes every
//! second sample after the filter (1, 4, 6, 4, 1) / 16, and the same filter leads back, which is the cubic B-spline. The variances
//! of the filters add up, so the kernel has what the two filters of each level leave of sigma. The sample `i` of a level lies on
//! the sample `2 i` of the one below, and those of level 0 are the pixels with the numbers of the box, so what a pixel gets does
//! not depend on the boxes. Outside the image everything is transparent.
//!
//! The rows are reduced and then the columns, the kernel runs over the rows and then over the columns, and the columns and then
//! the rows are enlarged.

use ps_geom::budget::{Budget, BudgetError};
use ps_geom::buffer::Buffer;
use ps_geom::math;
use ps_raster::bands::{Crew, HEAVY, Lane, bands_mut, share};
use ps_raster::{Cancel, PixelBox, Plane, RasterError, SurfaceMut};
use ps_simd::Kernels;

/// The largest standard deviation of a kernel: above it the blur works on reduced samples.
pub const LARGEST_SIGMA: f64 = 8.0;

/// The largest standard deviation that an axis uses.
const MAX_SIGMA: f64 = 65_536.0;

const WEIGHT_ONE: u32 = 65_536;

const HALF: u32 = 32_768;

/// The most samples of the kernel to one side of its centre.
const MAX_REACH: usize = 24;

/// The most levels, for [`MAX_SIGMA`], and the pixels.
const LEVELS: usize = 14;

/// The rows of the filter of a level.
const TAPS: usize = 5;

/// The filter of an axis.
#[derive(Debug, Clone, Copy)]
struct Plan {
    /// How many times the samples are halved before the kernel and doubled after it.
    levels: usize,
    /// How many samples the kernel reaches to each side.
    reach: usize,
    weights: [u32; (2 * MAX_REACH) + 1],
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

impl Plan {
    /// The plan of a standard deviation. One of 0, below it or NaN gives a kernel of one weight, which changes nothing.
    fn new(sigma: f64) -> Self {
        let mut reduced = if sigma > 0.0 {
            sigma.min(MAX_SIGMA)
        } else {
            0.0
        };
        let mut levels = 0;
        let mut squared = 1.0;
        while reduced > LARGEST_SIGMA {
            reduced /= 2.0;
            squared /= 4.0;
            levels += 1;
        }
        if levels > 0 {
            reduced = ((reduced * reduced) - (2.0 * (1.0 - squared) / 3.0)).sqrt();
        }
        let reach = ((3.0 * reduced).ceil() as usize).min(MAX_REACH);
        let sides = side_weights(reduced, reach);
        let mut weights = [0_u32; (2 * MAX_REACH) + 1];
        for (index, weight) in weights.iter_mut().enumerate().take((2 * reach) + 1) {
            *weight = sides
                .get(index.abs_diff(reach))
                .and_then(|&side| u32::try_from(side).ok())
                .unwrap_or(0);
        }
        Self {
            levels,
            reach,
            weights,
        }
    }

    fn kernel(&self) -> &[u32] {
        self.weights
            .get(..=(2 * self.reach))
            .unwrap_or(&self.weights)
    }

    /// How many pixels away from a pixel the blur still reads.
    const fn support(&self) -> usize {
        (self.reach << self.levels) + (4 * ((1 << self.levels) - 1))
    }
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

/// How far a blur carries a pixel: three standard deviations, rounded up.
#[must_use]
pub fn half_width(sigma: f64) -> i32 {
    if sigma > 0.0 {
        (3.0 * sigma.min(MAX_SIGMA)).ceil() as i32
    } else {
        0
    }
}

/// How many pixels away from a pixel the blur still reads. Above a standard deviation of [`LARGEST_SIGMA`] that is more than
/// [`half_width`], by pixels that count for less than a step of 8 bits.
#[must_use]
pub fn support(sigma: f64) -> i32 {
    i32::try_from(Plan::new(sigma).support()).unwrap_or(i32::MAX)
}

/// `value` as an index; 0 below that.
fn index(value: i64) -> usize {
    usize::try_from(value).unwrap_or(0)
}

/// The samples from a number to the one before another.
#[derive(Debug, Clone, Copy, Default)]
struct Span {
    start: i64,
    end: i64,
}

impl Span {
    fn new(start: i32, end: i32) -> Self {
        Self {
            start: i64::from(start),
            end: i64::from(end),
        }
    }

    const fn is_empty(self) -> bool {
        self.end <= self.start
    }

    fn len(self) -> usize {
        index(self.end - self.start)
    }

    fn intersect(self, start: i64, end: i64) -> Self {
        Self {
            start: self.start.max(start),
            end: self.end.min(end),
        }
    }

    /// The samples of the level below that make these.
    const fn under(self) -> Self {
        Self {
            start: (2 * self.start) - 2,
            end: (2 * self.end) + 1,
        }
    }
}

/// The filter of an axis and the samples that its passes read and write at each level.
#[derive(Debug)]
struct Axis {
    plan: Plan,
    /// The samples that are read and that the source can make different from 0.
    read: [Span; LEVELS],
    /// The samples of the result that are computed.
    written: [Span; LEVELS],
}

impl Axis {
    fn new(sigma: f64, source: Span, output: Span) -> Self {
        let plan = Plan::new(sigma);
        let mut read = [source; LEVELS];
        let mut written = [output; LEVELS];
        let mut below = source;
        for span in read.iter_mut().skip(1) {
            // The samples that those of the level below change.
            *span = Span {
                start: (below.start - 1) >> 1,
                end: ((below.end + 1) >> 1) + 1,
            };
            below = *span;
        }
        below = output;
        for span in written.iter_mut().skip(1) {
            // The samples that those of the level below are made of.
            *span = Span {
                start: (below.start >> 1) - 1,
                end: ((below.end - 1) >> 1) + 2,
            };
            below = *span;
        }
        let kernel = written.get(plan.levels).copied().unwrap_or_default();
        let reach = plan.reach as i64;
        let mut needed = Span {
            start: kernel.start - reach,
            end: kernel.end + reach,
        };
        for span in read.iter_mut().take(plan.levels + 1).rev() {
            *span = span.intersect(needed.start, needed.end);
            needed = span.under();
        }
        Self {
            plan,
            read,
            written,
        }
    }

    fn read(&self, level: usize) -> Span {
        self.read.get(level).copied().unwrap_or_default()
    }

    fn written(&self, level: usize) -> Span {
        self.written.get(level).copied().unwrap_or_default()
    }

    /// The most pixels that a line of the passes has.
    fn longest(&self) -> usize {
        let levels = self.plan.levels;
        let read = (1..=levels).map(|level| self.read(level).under().len());
        let written = (0..levels).map(|level| self.written(level).len() + 2);
        let padded = self.written(levels).len() + (2 * self.plan.reach);
        read.chain(written).max().unwrap_or(0).max(padded)
    }
}

/// The columns and the rows of a plane.
fn box_of(columns: Span, rows: Span) -> PixelBox {
    let number =
        |value: i64| i32::try_from(value).unwrap_or(if value < 0 { i32::MIN } else { i32::MAX });
    PixelBox {
        left: number(columns.start),
        top: number(rows.start),
        right: number(columns.end),
        bottom: number(rows.end),
    }
}

/// The buffers of one thread for a blur of samples of `N` channels.
struct Passes<'b, const N: usize> {
    budget: &'b Budget,
    kernels: &'static Kernels,
    line: Buffer<[u16; N]>,
    spare: Buffer<[u16; N]>,
    even: Buffer<[u16; N]>,
    odd: Buffer<[u16; N]>,
    /// The last rows of the first reduction of the columns, each at its number modulo [`TAPS`].
    ring: Buffer<[u16; N]>,
}

impl<const N: usize> Drop for Passes<'_, N> {
    fn drop(&mut self) {
        self.line.release(self.budget);
        self.spare.release(self.budget);
        self.even.release(self.budget);
        self.odd.release(self.budget);
        self.ring.release(self.budget);
    }
}

/// Opens the [`Passes`] of the other threads.
struct Others<'b, const N: usize> {
    budget: &'b Budget,
    kernels: &'static Kernels,
    /// The pixels of a line and those of the rows that are kept.
    line: usize,
    ring: usize,
}

impl<'b, const N: usize> Lane for Others<'b, N> {
    type Scratch = Passes<'b, N>;

    fn open(&self) -> Option<Self::Scratch> {
        Passes::new(self).ok()
    }

    fn close(&self, scratch: Self::Scratch) {
        drop(scratch);
    }
}

/// The pixels from `start` on.
fn from<const N: usize>(line: &[[u16; N]], start: usize) -> &[u16] {
    line.get(start..).unwrap_or_default().as_flattened()
}

fn copy<const N: usize>(target: &mut [[u16; N]], source: &[[u16; N]]) {
    for (value, &sample) in target.iter_mut().zip(source) {
        *value = sample;
    }
}

impl<'b, const N: usize> Passes<'b, N> {
    fn new(others: &Others<'b, N>) -> Result<Self, BudgetError> {
        let Others {
            budget,
            kernels,
            line,
            ring,
        } = *others;
        let mut passes = Self {
            budget,
            kernels,
            line: Buffer::new(),
            spare: Buffer::new(),
            even: Buffer::new(),
            odd: Buffer::new(),
            ring: Buffer::new(),
        };
        passes.line.reserve(budget, line)?;
        passes.spare.reserve(budget, line)?;
        passes.even.reserve(budget, (line / 2) + 1)?;
        passes.odd.reserve(budget, (line / 2) + 1)?;
        passes.ring.reserve(budget, ring)?;
        Ok(passes)
    }

    /// Takes a row, whose first sample is at `left`, to the highest level of its axis.
    fn reduce_line(
        &mut self,
        columns: &Axis,
        (left, samples): (i32, &[[u16; N]]),
        target: &mut [[u16; N]],
    ) -> Result<(), BudgetError> {
        let read = columns.read(0);
        let samples = samples
            .get(index(read.start - i64::from(left))..)
            .unwrap_or_default();
        let samples = samples.get(..read.len()).unwrap_or(samples);
        let levels = columns.plan.levels;
        if levels == 0 {
            copy(target, samples);
            return Ok(());
        }
        let under = columns.read(1).under();
        self.line.fill(self.budget, under.len(), [0; N])?;
        let start = index(read.start - under.start);
        copy(self.line.get_mut(start..).unwrap_or_default(), samples);
        for level in 1..=levels {
            // The samples with even and with odd numbers apart, from the one two before the first.
            let read = columns.read(level);
            let count = read.len();
            self.even.fill(self.budget, count + 2, [0; N])?;
            self.odd.fill(self.budget, count + 1, [0; N])?;
            let (pairs, last) = self.line.as_chunks::<2>();
            let halves = self.even.iter_mut().zip(self.odd.iter_mut());
            for ((even, odd), &[first, second]) in halves.zip(pairs) {
                *even = first;
                *odd = second;
            }
            if let (Some(even), Some(&last)) = (self.even.last_mut(), last.first()) {
                *even = last;
            }
            let output = if level < levels {
                let under = columns.read(level + 1).under();
                self.spare.fill(self.budget, under.len(), [0; N])?;
                let start = index(read.start - under.start);
                let output = self.spare.get_mut(start..).unwrap_or_default();
                output.get_mut(..count).unwrap_or_default()
            } else {
                &mut *target
            };
            let (even, odd) = (&self.even, &self.odd);
            let taps = [
                from(even, 0),
                from(odd, 0),
                from(even, 1),
                from(odd, 1),
                from(even, 2),
            ];
            (self.kernels.halve)(output.as_flattened_mut(), taps);
            core::mem::swap(&mut self.line, &mut self.spare);
        }
        Ok(())
    }

    /// Takes the row of the highest level in `line` to the pixels.
    fn enlarge_line(&mut self, columns: &Axis, target: &mut [[u16; N]]) -> Result<(), BudgetError> {
        for level in (0..columns.plan.levels).rev() {
            let written = columns.written(level);
            let count = index(((written.end - 1) >> 1) - (written.start >> 1) + 1);
            self.even.fill(self.budget, count, [0; N])?;
            self.odd.fill(self.budget, count, [0; N])?;
            let line = &self.line;
            let taps = [from(line, 0), from(line, 1), from(line, 2)];
            (self.kernels.double_even)(self.even.as_flattened_mut(), taps);
            let taps = [from(line, 1), from(line, 2)];
            (self.kernels.double_odd)(self.odd.as_flattened_mut(), taps);
            self.spare.fill(self.budget, 2 * count, [0; N])?;
            let halves = self.even.iter().zip(self.odd.iter());
            for (pair, (&even, &odd)) in self.spare.as_chunks_mut::<2>().0.iter_mut().zip(halves) {
                *pair = [even, odd];
            }
            // A span that begins with an odd number begins with the second of a pair.
            let first = index(written.start & 1);
            if level == 0 {
                copy(target, self.spare.get(first..).unwrap_or_default());
            } else {
                self.line.fill(self.budget, written.len(), [0; N])?;
                copy(&mut self.line, self.spare.get(first..).unwrap_or_default());
            }
        }
        Ok(())
    }

    /// Rows of the first level, from `top` on, each from five rows of the source, whose columns are reduced first.
    fn reduce_rows(
        &mut self,
        (columns, rows): (&Axis, &Axis),
        source: &Plane<'_, [u16; N]>,
        (top, band): (i32, &mut [[u16; N]]),
    ) -> Result<(), BudgetError> {
        let width = columns.read(columns.plan.levels).len();
        let read = rows.read(0);
        let left = source.pixels().left;
        let slot = |y: i64| index(y.rem_euclid(TAPS as i64)) * width;
        let mut ring = core::mem::take(&mut self.ring);
        let mut fill = || {
            ring.fill(self.budget, TAPS * width, [0; N])?;
            let mut next = (2 * i64::from(top)) - 2;
            for (i, target) in (i64::from(top)..).zip(band.chunks_mut(width.max(1))) {
                let first = (2 * i) - 2;
                while next < first + (TAPS as i64) {
                    let samples = i32::try_from(next)
                        .ok()
                        .filter(|_| (read.start..read.end).contains(&next))
                        .map_or(&[][..], |y| source.row(y));
                    let before = i32::try_from(next - 1)
                        .ok()
                        .filter(|_| next > first && next > read.start)
                        .map_or(&[][..], |y| source.row(y));
                    let start = slot(next);
                    if !samples.is_empty() && samples == before {
                        // Rows that repeat are common, as in the picture of a rectangle.
                        let from = slot(next - 1);
                        ring.copy_within(from..from + width, start);
                    } else {
                        let kept = ring.get_mut(start..start + width).unwrap_or_default();
                        if samples.iter().all(|sample| *sample == [0; N]) {
                            kept.fill([0; N]);
                        } else {
                            self.reduce_line(columns, (left, samples), kept)?;
                        }
                    }
                    next += 1;
                }
                let row = |offset: i64| {
                    let start = slot(first + offset);
                    let row = ring.get(start..start + width).unwrap_or_default();
                    row.as_flattened()
                };
                let taps = [row(0), row(1), row(2), row(3), row(4)];
                (self.kernels.halve)(target.as_flattened_mut(), taps);
            }
            Ok(())
        };
        let result = fill();
        self.ring = ring;
        result
    }

    /// Rows of a level from those of the one below.
    fn halve_rows(
        &mut self,
        plane: &Plane<'_, [u16; N]>,
        (top, band): (i32, &mut [[u16; N]]),
    ) -> Result<(), BudgetError> {
        let width = plane.pixels().width();
        self.line.fill(self.budget, width, [0; N])?;
        for (i, target) in (top..).zip(band.chunks_mut(width.max(1))) {
            let row = |offset: i32| {
                let row = plane.row((2 * i) - 2 + offset);
                let row = if row.is_empty() { &self.line } else { row };
                row.as_flattened()
            };
            let taps = [row(0), row(1), row(2), row(3), row(4)];
            (self.kernels.halve)(target.as_flattened_mut(), taps);
        }
        Ok(())
    }

    /// The kernel over the rows of a band.
    fn blur_rows(
        &mut self,
        columns: &Axis,
        source: &Plane<'_, [u16; N]>,
        (top, band): (i32, &mut [[u16; N]]),
    ) -> Result<(), BudgetError> {
        let plan = &columns.plan;
        let (read, written) = (columns.read(plan.levels), columns.written(plan.levels));
        let width = written.len();
        let left = i64::from(source.pixels().left);
        // The last row that was filtered, and where its result is.
        let mut before: Option<(&[[u16; N]], usize)> = None;
        for (index_of_row, y) in (top..).take(band.len() / width.max(1)).enumerate() {
            let samples = source.row(y);
            let samples = samples.get(index(read.start - left)..).unwrap_or_default();
            let samples = samples.get(..read.len()).unwrap_or(samples);
            if samples.iter().all(|sample| *sample == [0; N]) {
                // A row without a sample stays transparent.
                continue;
            }
            let start = index_of_row.saturating_mul(width);
            let Some((done, rest)) = band.split_at_mut_checked(start) else {
                break;
            };
            let target = rest.get_mut(..width).unwrap_or_default();
            if let Some((_, at)) = before.filter(|&(known, _)| known == samples) {
                copy(target, done.get(at..).unwrap_or_default());
                continue;
            }
            self.line
                .fill(self.budget, width + (2 * plan.reach), [0; N])?;
            let offset = index(read.start - written.start + (plan.reach as i64));
            copy(self.line.get_mut(offset..).unwrap_or_default(), samples);
            let (target, line) = (target.as_flattened_mut(), self.line.as_flattened());
            (self.kernels.convolve)(target, line, N, plan.kernel(), HALF);
            before = Some((samples, start));
        }
        Ok(())
    }

    /// The kernel over the columns of a band.
    fn blur_columns(
        &self,
        rows: &Axis,
        middle: &Plane<'_, [u16; N]>,
        (top, band): (i32, &mut [[u16; N]]),
    ) {
        let plan = &rows.plan;
        let read = rows.read(plan.levels);
        let width = middle.pixels().width();
        for (y, target) in (i64::from(top)..).zip(band.chunks_mut(width.max(1))) {
            // The weights whose rows are there.
            let first = y - (plan.reach as i64);
            let from_weight = index(read.start - first);
            let to_weight = index(read.end - first).min(plan.kernel().len());
            let weights = plan.kernel().get(from_weight..to_weight);
            let weights = weights.unwrap_or_default();
            let row = index(first - read.start);
            let samples = from(middle.values(), row.saturating_mul(width));
            let target = target.as_flattened_mut();
            (self.kernels.convolve)(target, samples, width * N, weights, HALF);
        }
    }

    /// A row of a level from the plane of the next one.
    fn enlarge_row(&self, plane: &Plane<'_, [u16; N]>, y: i32, target: &mut [[u16; N]]) {
        let row = |offset: i32| plane.row((y >> 1) + offset).as_flattened();
        let target = target.as_flattened_mut();
        if y & 1 == 0 {
            (self.kernels.double_even)(target, [row(-1), row(0), row(1)]);
        } else {
            (self.kernels.double_odd)(target, [row(0), row(1)]);
        }
    }

    /// Rows of the result from the plane of the lowest level that the columns still have.
    fn finish_rows(
        &mut self,
        (columns, rows): (&Axis, &Axis),
        plane: &Plane<'_, [u16; N]>,
        (top, band): (i32, &mut [[u16; N]]),
    ) -> Result<(), BudgetError> {
        let width = columns.written(0).len();
        for (y, target) in (top..).zip(band.chunks_mut(width.max(1))) {
            if columns.plan.levels == 0 {
                self.enlarge_row(plane, y, target);
                continue;
            }
            let mut line = core::mem::take(&mut self.line);
            let filled = line.fill(self.budget, plane.pixels().width(), [0; N]);
            if rows.plan.levels == 0 {
                copy(&mut line, plane.row(y));
            } else {
                self.enlarge_row(plane, y, &mut line);
            }
            self.line = line;
            filled?;
            self.enlarge_line(columns, target)?;
        }
        Ok(())
    }
}

/// The threads and the buffers of a blur.
struct Work<'w, 'b, const N: usize> {
    crew: &'w dyn Crew,
    others: Others<'b, N>,
    passes: Passes<'b, N>,
    cancel: Cancel<'w>,
}

impl<'b, const N: usize> Work<'_, 'b, N> {
    /// A plane whose rows `work` fills in bands.
    fn plane<'a>(
        &mut self,
        budget: &'a Budget,
        pixels: PixelBox,
        work: impl Fn(&mut Passes<'b, N>, (i32, &mut [[u16; N]])) -> Result<(), BudgetError> + Sync,
    ) -> Result<Plane<'a, [u16; N]>, RasterError> {
        self.cancel.check()?;
        let cancel = self.cancel;
        let mut plane = Plane::new(budget, pixels, [0; N])?;
        let (width, count) = (pixels.width(), plane.values().len());
        let lanes = self.crew.lanes(count, HEAVY);
        let bands = bands_mut(plane.values_mut(), width, pixels.top);
        let buffers = (&self.others, &mut self.passes);
        share((self.crew, lanes), buffers, bands, |passes, band| {
            cancel.check()?;
            work(passes, band)?;
            Ok::<(), RasterError>(())
        })?;
        Ok(plane)
    }
}

/// The blurred pixels of `output`. The source is transparent outside its box. A standard deviation of 0, below it or NaN leaves its
/// axis as it is. What a pixel gets depends on the source only and not on the other pixels of `output`.
///
/// # Errors
///
/// [`RasterError`]; the flag is polled between the passes and every 64 rows. Whether the budget refuses does not depend on the
/// threads.
pub fn blur_plane<'a, const N: usize>(
    source: &Plane<'_, [u16; N]>,
    output: PixelBox,
    (sigma_x, sigma_y): (f64, f64),
    budget: &'a Budget,
    crew: &dyn Crew,
    cancel: Cancel<'_>,
) -> Result<Plane<'a, [u16; N]>, RasterError> {
    let pixels = source.pixels();
    let columns = Axis::new(
        sigma_x,
        Span::new(pixels.left, pixels.right),
        Span::new(output.left, output.right),
    );
    let rows = Axis::new(
        sigma_y,
        Span::new(pixels.top, pixels.bottom),
        Span::new(output.top, output.bottom),
    );
    let (across, down) = (columns.plan.levels, rows.plan.levels);
    let (read_columns, read_rows) = (columns.read(across), rows.read(down));
    if output.is_empty() || read_columns.is_empty() || read_rows.is_empty() {
        return Ok(Plane::new(budget, output, [0; N])?);
    }
    let others = Others {
        budget,
        kernels: crew.kernels(),
        line: columns.longest(),
        ring: if down == 0 {
            0
        } else {
            TAPS.saturating_mul(read_columns.len())
        },
    };
    let passes = Passes::new(&others)?;
    let mut work = Work {
        crew,
        others,
        passes,
        cancel,
    };
    let axes = (&columns, &rows);

    // To the highest level.
    let mut reduced = None;
    if down > 0 {
        let pixels = box_of(read_columns, rows.read(1));
        let mut plane = work.plane(budget, pixels, |passes, band| {
            passes.reduce_rows(axes, source, band)
        })?;
        for level in 2..=down {
            let pixels = box_of(read_columns, rows.read(level));
            plane = work.plane(budget, pixels, |passes, band| {
                passes.halve_rows(&plane, band)
            })?;
        }
        reduced = Some(plane);
    } else if across > 0 {
        let pixels = box_of(read_columns, read_rows);
        let width = pixels.width();
        reduced = Some(work.plane(budget, pixels, |passes, (top, band)| {
            for (y, target) in (top..).zip(band.chunks_mut(width.max(1))) {
                let row = (source.pixels().left, source.row(y));
                passes.reduce_line(&columns, row, target)?;
            }
            Ok(())
        })?);
    }

    // The kernels.
    let pixels = box_of(columns.written(across), read_rows);
    let middle = work.plane(budget, pixels, |passes, band| {
        passes.blur_rows(&columns, reduced.as_ref().unwrap_or(source), band)
    })?;
    drop(reduced);
    let pixels = box_of(columns.written(across), rows.written(down));
    let mut plane = work.plane(budget, pixels, |passes, band| {
        passes.blur_columns(&rows, &middle, band);
        Ok(())
    })?;
    drop(middle);

    // Back to the pixels.
    if across > 0 || down > 0 {
        for level in (1..down).rev() {
            let pixels = box_of(columns.written(across), rows.written(level));
            let width = pixels.width();
            plane = work.plane(budget, pixels, |passes, (top, band)| {
                for (y, target) in (top..).zip(band.chunks_mut(width.max(1))) {
                    passes.enlarge_row(&plane, y, target);
                }
                Ok(())
            })?;
        }
        plane = work.plane(budget, output, |passes, band| {
            passes.finish_rows(axes, &plane, band)
        })?;
    }
    cancel.check()?;
    Ok(plane)
}

/// Blurs premultiplied pixels in place. A standard deviation of 0, below it or NaN leaves its axis as it is. The image is written
/// only when the call succeeds.
///
/// # Errors
///
/// [`RasterError`]; the flag is polled between the passes and every 64 rows.
pub fn blur(
    image: &mut SurfaceMut<'_>,
    sigma_x: f64,
    sigma_y: f64,
    budget: &Budget,
    crew: &dyn Crew,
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
    let blurred = blur_plane(&source, pixels, (sigma_x, sigma_y), budget, crew, cancel)?;
    for (row, (_, wide)) in image.rows_mut().zip(blurred.rows()) {
        for (pixel, &value) in row.as_chunks_mut().0.iter_mut().zip(wide) {
            *pixel = narrow(value);
        }
    }
    Ok(())
}
