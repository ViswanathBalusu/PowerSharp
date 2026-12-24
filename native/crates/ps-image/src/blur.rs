//! The Gaussian blur (T26.08.05, T26.09.04, FR-NAT-070), of premultiplied RGBA8 in place and of planes of 16-bit samples, with the arithmetic of the managed `GaussianBlur` and
//! `BoxBlurApproximation` (spec 25 FR-RAS-231, open question 8).
//!
//! Each axis goes to 16-bit samples: up to a sigma of 8 with a kernel of `ceil(3 sigma)` samples to each side, whose weights are
//! integers that sum to 65,536, and above it with three box filters. Outside the image everything is transparent.

use std::sync::{Mutex, PoisonError};

use ps_geom::budget::{Budget, BudgetError};
use ps_geom::buffer::Buffer;
use ps_geom::math;
use ps_raster::bands::{Crew, HEAVY, Lane, bands_mut, share};
use ps_raster::{Cancel, PixelBox, Plane, RasterError, SurfaceMut};
use ps_simd::Kernels;
use ps_simd::kernels::MAX_LANES;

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

/// The columns that the vertical boxes filter at a time.
const COLUMNS: usize = 16;

// The kernel takes four channels of each.
const _: () = assert!(4 * COLUMNS <= MAX_LANES);

/// `value` as an index; 0 below that.
fn index(value: i64) -> usize {
    usize::try_from(value).unwrap_or(0)
}

/// The items that the buffers of a thread need.
#[derive(Debug, Clone, Copy, Default)]
struct Room {
    line: usize,
    sums: usize,
    block: usize,
}

/// The buffers of one thread for a blur of samples of `N` channels.
struct Passes<'b, const N: usize> {
    budget: &'b Budget,
    kernels: &'static Kernels,
    line: Buffer<[u16; N]>,
    spare: Buffer<[u16; N]>,
    sums: Buffer<[u32; N]>,
    block: Buffer<[[u16; N]; COLUMNS]>,
    spare_block: Buffer<[[u16; N]; COLUMNS]>,
}

impl<const N: usize> Drop for Passes<'_, N> {
    fn drop(&mut self) {
        self.line.release(self.budget);
        self.spare.release(self.budget);
        self.sums.release(self.budget);
        self.block.release(self.budget);
        self.spare_block.release(self.budget);
    }
}

/// Opens the [`Passes`] of the other threads.
struct Others<'b, const N: usize> {
    budget: &'b Budget,
    kernels: &'static Kernels,
    room: Room,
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

impl<'b, const N: usize> Passes<'b, N> {
    fn new(others: &Others<'b, N>) -> Result<Self, BudgetError> {
        let Others {
            budget,
            kernels,
            room,
        } = *others;
        let mut passes = Self {
            budget,
            kernels,
            line: Buffer::new(),
            spare: Buffer::new(),
            sums: Buffer::new(),
            block: Buffer::new(),
            spare_block: Buffer::new(),
        };
        passes.line.reserve(budget, room.line)?;
        passes.spare.reserve(budget, room.line)?;
        passes.sums.reserve(budget, room.sums)?;
        passes.block.reserve(budget, room.block)?;
        passes.spare_block.reserve(budget, room.block)?;
        Ok(passes)
    }

    /// Blurs the rows of a band; `top` is the number of its first row and `left` that of its first column.
    fn rows(
        &mut self,
        filter: &Filter,
        source: &Plane<'_, [u16; N]>,
        (left, top): (i32, i32),
        (band, width): (&mut [[u16; N]], usize),
    ) -> Result<(), BudgetError> {
        // The last row that was filtered, and where its result is. Rows that repeat are common, as in the shadow of a rectangle.
        let mut before: Option<(&[[u16; N]], usize)> = None;
        for (index, y) in (top..).take(band.len() / width.max(1)).enumerate() {
            let samples = source.row(y);
            if samples.as_flattened().iter().all(|&value| value == 0) {
                // A row without a sample stays transparent.
                continue;
            }
            let start = index.saturating_mul(width);
            let Some((done, rest)) = band.split_at_mut_checked(start) else {
                break;
            };
            let target = rest.get_mut(..width).unwrap_or_default();
            if let Some((_, at)) = before.filter(|&(known, _)| known == samples) {
                let done = done.get(at..).unwrap_or_default();
                for (value, &blurred) in target.iter_mut().zip(done) {
                    *value = blurred;
                }
            } else {
                self.row(filter, (source.pixels().left, samples), (left, target))?;
                before = Some((samples, start));
            }
        }
        Ok(())
    }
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
                    (self.kernels.add_weighted)(
                        sums.as_flattened_mut(),
                        samples.as_flattened(),
                        weight,
                    );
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
                let mean = self.kernels.mean;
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

    /// A row of the vertical filter with weights.
    fn weighted_row(
        &mut self,
        (weights, reach): (&[u32], usize),
        source: &Plane<'_, [u16; N]>,
        (y, row): (i32, &mut [[u16; N]]),
    ) -> Result<(), BudgetError> {
        self.sums.fill(self.budget, row.len(), [32_768; N])?;
        let first = i64::from(y) - (reach as i64);
        for (y, &weight) in (first..).zip(weights.iter().take((2 * reach) + 1)) {
            let samples = i32::try_from(y).map_or(&[][..], |y| source.row(y));
            let sums = self.sums.as_flattened_mut();
            (self.kernels.add_weighted)(sums, samples.as_flattened(), weight);
        }
        for (pixel, sums) in row.iter_mut().zip(self.sums.iter()) {
            *pixel = sums.map(|sum| (sum >> 16) as u16);
        }
        Ok(())
    }

    /// The vertical boxes for up to [`COLUMNS`] columns from `left` on. The result of row `y` of `output` is item y - top + reach of
    /// `spare_block`.
    fn boxed_columns(
        &mut self,
        (boxes, reach): (&[(usize, usize); 3], usize),
        source: &Plane<'_, [u16; N]>,
        output: &PixelBox,
        (left, right): (i32, i32),
    ) -> Result<(), BudgetError> {
        let count = output.height().saturating_add(2 * reach);
        if self.spare_block.len() != count {
            self.spare_block
                .fill(self.budget, count, [[0; N]; COLUMNS])?;
        }
        self.block.fill(self.budget, count, [[0; N]; COLUMNS])?;
        let first = i64::from(source.pixels().top) - i64::from(output.top) + (reach as i64);
        let block = self.block.get_mut(index(first)..).unwrap_or_default();
        let rows = source.rows().skip(index(-first));
        for (block, (y, _)) in block.iter_mut().zip(rows) {
            for (value, &sample) in block.iter_mut().zip(source.cut(y, left, right)) {
                *value = sample;
            }
        }
        let [first_box, second_box, third_box] = *boxes;
        let mean = self.kernels.mean;
        let block = self.block.as_flattened_mut().as_flattened_mut();
        let spare = self.spare_block.as_flattened_mut().as_flattened_mut();
        mean(block, spare, N * COLUMNS, first_box);
        mean(spare, block, N * COLUMNS, second_box);
        mean(block, spare, N * COLUMNS, third_box);
        Ok(())
    }
}

/// The vertical filter.
fn columns<'b, const N: usize>(
    filter: &Filter,
    source: &Plane<'_, [u16; N]>,
    target: &mut Plane<'_, [u16; N]>,
    (crew, lanes): (&dyn Crew, usize),
    (others, passes): (&Others<'b, N>, &mut Passes<'b, N>),
    cancel: Cancel<'_>,
) -> Result<(), RasterError> {
    let pixels = *target.pixels();
    let (reach, width) = (filter.reach(), pixels.width());
    let boxes = match filter {
        Filter::Kernel { weights, .. } => {
            let bands = bands_mut(target.values_mut(), width, pixels.top);
            return share((crew, lanes), (others, passes), bands, |passes, band| {
                cancel.check()?;
                let (top, band) = band;
                for row in (top..).zip(band.chunks_mut(width.max(1))) {
                    passes.weighted_row((weights, reach), source, row)?;
                }
                Ok(())
            });
        }
        Filter::Boxes(boxes) => boxes,
    };
    // The columns of a thread are no slice of their own, so each writes its result in turn. That is little of the work.
    let target = Mutex::new(target);
    let parts = (pixels.left..pixels.right).step_by(COLUMNS);
    share((crew, lanes), (others, passes), parts, |passes, left| {
        cancel.check()?;
        let right = left.saturating_add(COLUMNS as i32).min(pixels.right);
        passes.boxed_columns((boxes, reach), source, &pixels, (left, right))?;
        let blurred = passes.spare_block.get(reach..).unwrap_or_default();
        let mut target = target.lock().unwrap_or_else(PoisonError::into_inner);
        for (y, block) in (pixels.top..pixels.bottom).zip(blurred) {
            let row = target.cut_mut(y, left, right);
            for (pixel, &value) in row.iter_mut().zip(block) {
                *pixel = value;
            }
        }
        Ok(())
    })
}

/// The blurred pixels of `output`. The source is transparent outside its box. A standard deviation of 0, below it or NaN leaves its
/// axis as it is. What a pixel gets depends on the source only and not on the other pixels of `output`.
///
/// # Errors
///
/// [`RasterError`]; the flag is polled between the passes and every 64 rows or 16 columns. Whether the budget refuses does not
/// depend on the threads.
pub fn blur_plane<'a, const N: usize>(
    source: &Plane<'_, [u16; N]>,
    output: PixelBox,
    (sigma_x, sigma_y): (f64, f64),
    budget: &'a Budget,
    crew: &dyn Crew,
    cancel: Cancel<'_>,
) -> Result<Plane<'a, [u16; N]>, RasterError> {
    let kernels = crew.kernels();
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
    let (width, lanes) = (rows.width(), |pixels: &PixelBox| {
        crew.lanes(pixels.width().saturating_mul(pixels.height()), HEAVY)
    });
    let room = match &horizontal {
        Some(Filter::Kernel { .. }) => Room {
            sums: width,
            ..Room::default()
        },
        Some(boxes @ Filter::Boxes(_)) => Room {
            line: width.saturating_add(2 * boxes.reach()),
            ..Room::default()
        },
        None => Room::default(),
    };
    {
        let others = Others {
            budget,
            kernels,
            room,
        };
        let mut passes = Passes::new(&others)?;
        let bands = bands_mut(middle.values_mut(), width, rows.top);
        let crew = (crew, lanes(&rows));
        share(crew, (&others, &mut passes), bands, |passes, band| {
            cancel.check()?;
            let (top, band) = band;
            if let Some(filter) = &horizontal {
                passes.rows(filter, source, (rows.left, top), (band, width))?;
                return Ok(());
            }
            let first = index(i64::from(from.left) - i64::from(rows.left));
            for (y, row) in (top..).zip(band.chunks_mut(width.max(1))) {
                let samples = source.cut(y, output.left, output.right);
                let row = row.get_mut(first..).unwrap_or_default();
                for (value, &sample) in row.iter_mut().zip(samples) {
                    *value = sample;
                }
            }
            Ok::<(), RasterError>(())
        })?;
    }
    cancel.check()?;
    if vertical.is_none() && rows == output {
        return Ok(middle);
    }
    let mut result = Plane::new(budget, output, [0; N])?;
    match &vertical {
        Some(filter) => {
            let room = match filter {
                Filter::Kernel { .. } => Room {
                    sums: output.width(),
                    ..Room::default()
                },
                Filter::Boxes(_) => Room {
                    block: output.height().saturating_add(2 * filter.reach()),
                    ..Room::default()
                },
            };
            let others = Others {
                budget,
                kernels,
                room,
            };
            let mut passes = Passes::new(&others)?;
            let crew = (crew, lanes(&output));
            let passes = (&others, &mut passes);
            columns(filter, &middle, &mut result, crew, passes, cancel)?;
        }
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
