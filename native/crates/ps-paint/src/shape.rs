//! Gradients from a rectangle to a path around it (spec 25 section 6.5, FR-RAS-134, T26.07.04), as the managed
//! `ShapeGradientMap`.
//!
//! With the distance f of a pixel center to the focus rectangle and its distance b to the nearest pixel center outside the
//! path, t = f / (f + b), and 0 when both are 0. The path is rasterized over its device bounds and a border of one pixel; a
//! pixel is inside when its coverage is at least 128. A [`ShapeMap`] has the indices into the color table for the pixels that
//! can be drawn.

use ps_geom::bounds::{Rect, path_bounds};
use ps_geom::flatten::flatten;
use ps_geom::matrix::Matrix;
use ps_geom::path::Segment;
use ps_image::edt::{DistanceTransform, INFINITY};
use ps_raster::bands::{Crew, HEAVY, each_row};
use ps_raster::simd::Kernels;
use ps_raster::{
    Budget, BudgetError, Buffer, Cancel, FillOptions, FillRule, PathCoverage, PixelBox,
    RasterError, Shader, Span,
};

use crate::lut::{GradientTable, LAST_INDEX, index_of};

/// The largest distance of the pixels of a path to the origin.
const MAX_OFFSET: f64 = 1_073_741_824.0;

/// The longest side in pixels that the core gives a shape gradient or a pattern tile. It is the lowest preset of the managed
/// limit `MaxRenderDimension`, whose value the core does not know; the managed backend draws what is larger.
pub const MAX_SIDE: u32 = 16_384;

/// The least coverage of a pixel in the path.
const INSIDE: u8 = 128;

/// The pixels of a path.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Placement {
    /// They are not numbers; nothing is drawn.
    NotFinite,
    /// They are too far away or too many.
    TooLarge,
    /// The bounds with the border; empty for an empty path.
    Pixels(PixelBox),
}

/// The pixels of a path with the given bounds.
#[must_use]
pub fn place(bounds: &Rect, is_empty: bool, to_device: &Matrix, max_pixels: u64) -> Placement {
    if is_empty {
        return Placement::Pixels(PixelBox::EMPTY);
    }
    let edges = bounds.transformed_edges(to_device);
    if !edges.iter().all(|edge| edge.is_finite()) {
        return Placement::NotFinite;
    }
    let [left, top, right, bottom] = edges;
    let edges = [
        left.floor() - 1.0,
        top.floor() - 1.0,
        right.ceil() + 1.0,
        bottom.ceil() + 1.0,
    ];
    if edges.iter().any(|edge| edge.abs() > MAX_OFFSET) {
        return Placement::TooLarge;
    }
    let [left, top, right, bottom] = edges.map(|edge| edge as i32);
    let pixels = PixelBox {
        left,
        top,
        right,
        bottom,
    };
    let (width, height) = (left.abs_diff(right), top.abs_diff(bottom));
    let is_too_large =
        width > MAX_SIDE || height > MAX_SIDE || u64::from(width) * u64::from(height) > max_pixels;
    if is_too_large {
        Placement::TooLarge
    } else {
        Placement::Pixels(pixels)
    }
}

/// A rectangle under a transform: the points origin + s a + t b with s and t from 0 to 1.
#[derive(Debug, Clone, Copy)]
struct Focus {
    origin: [f64; 2],
    a: [f64; 2],
    b: [f64; 2],
    determinant: f64,
}

/// The squared distance of a point to the line from `start` to `start` + `line`.
fn segment_squared([x, y]: [f64; 2], [start_x, start_y]: [f64; 2], [dx, dy]: [f64; 2]) -> f64 {
    let (x, y) = (x - start_x, y - start_y);
    let length = (dx * dx) + (dy * dy);
    let part = if length > 0.0 {
        (((x * dx) + (y * dy)) / length).clamp(0.0, 1.0)
    } else {
        0.0
    };
    let (x, y) = (x - (part * dx), y - (part * dy));
    (x * x) + (y * y)
}

impl Focus {
    /// `None` when a number is not finite.
    fn new(focus: &Rect, to_device: &Matrix) -> Option<Self> {
        let [m11, m12, m21, m22, dx, dy] = to_device.0.map(f64::from);
        let (x, y) = (f64::from(focus.x), f64::from(focus.y));
        let (width, height) = (f64::from(focus.width), f64::from(focus.height));
        let origin = [(x * m11) + (y * m21) + dx, (x * m12) + (y * m22) + dy];
        let [ax, ay] = [width * m11, width * m12];
        let [bx, by] = [height * m21, height * m22];
        let determinant = (ax * by) - (ay * bx);
        let numbers = [ax, ay, bx, by, determinant];
        let is_finite = origin.iter().chain(&numbers).all(|value| value.is_finite());
        is_finite.then_some(Self {
            origin,
            a: [ax, ay],
            b: [bx, by],
            determinant,
        })
    }

    /// The distance of a point; 0 inside. A focus without area has no inside.
    fn distance(&self, [x, y]: [f64; 2]) -> f64 {
        let [origin_x, origin_y] = self.origin;
        let (x, y) = (x - origin_x, y - origin_y);
        let ([ax, ay], [bx, by]) = (self.a, self.b);
        if self.determinant != 0.0 {
            let s = ((x * by) - (y * bx)) / self.determinant;
            let t = ((ax * y) - (ay * x)) / self.determinant;
            if (0.0..=1.0).contains(&s) && (0.0..=1.0).contains(&t) {
                return 0.0;
            }
        }
        segment_squared([x, y], [0.0, 0.0], self.a)
            .min(segment_squared([x, y], [0.0, 0.0], self.b))
            .min(segment_squared([x, y], self.a, self.b))
            .min(segment_squared([x, y], self.b, self.a))
            .sqrt()
    }
}

/// The index for the two distances.
fn index(to_focus: f64, to_boundary: f64) -> u16 {
    let sum = to_focus + to_boundary;
    if sum > 0.0 {
        index_of((to_focus / sum) as f32)
    } else {
        0
    }
}

/// The buffers that make maps.
#[derive(Debug, Default)]
pub struct ShapeScratch {
    coverage: PathCoverage,
    transform: DistanceTransform,
    distances: Buffer<i64>,
}

impl ShapeScratch {
    /// Empty buffers.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            coverage: PathCoverage::new(),
            transform: DistanceTransform::new(),
            distances: Buffer::new(),
        }
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.coverage.release(budget);
        self.transform.release(budget);
        self.distances.release(budget);
    }
}

/// The colors of a shape gradient by pixel.
#[derive(Debug)]
pub struct ShapeMap {
    focus: Focus,
    /// The pixels that `indices` has.
    window: PixelBox,
    indices: Buffer<u16>,
}

/// Passes the runs of pixels of a row whose coverage is that of the inside.
fn inside_runs(spans: &[Span], width: i32, mut sink: impl FnMut(i32, i32)) {
    let (mut start, mut end) = (0, 0);
    for span in spans.iter().filter(|span| span.coverage >= INSIDE) {
        let from = span.x.max(0);
        let to = span.x.saturating_add_unsigned(span.length).min(width);
        if to <= from {
            continue;
        }
        if from > end {
            sink(start, end);
            start = from;
        }
        end = to;
    }
    sink(start, end);
}

/// Writes the squared distances to the nearest pixel outside the runs of a row of `width` pixels, from the column `left` on.
/// A run at an end of the row has no pixel beyond that end.
fn row_distances(spans: &[Span], width: i32, left: i32, distances: &mut [i64]) {
    distances.fill(0);
    inside_runs(spans, width, |start, end| {
        let before = |x: i32| (start > 0).then(|| i64::from(x) - i64::from(start) + 1);
        let after = |x: i32| (end < width).then(|| i64::from(end) - i64::from(x));
        for (x, distance) in (left..end).zip(distances.iter_mut()) {
            if x >= start {
                let nearest = before(x).into_iter().chain(after(x)).min();
                *distance = nearest.map_or(INFINITY, |nearest| nearest * nearest);
            }
        }
    });
}

impl ShapeMap {
    /// The map for a focus and a path with the given pixels ([`place`]), of the pixels of a surface of the given size. `None`
    /// when a coordinate is not finite. The owner releases it.
    ///
    /// # Errors
    ///
    /// [`RasterError`].
    pub fn new(
        focus: &Rect,
        path: impl IntoIterator<Item = Segment>,
        to_device: &Matrix,
        pixels: &PixelBox,
        surface: &PixelBox,
        scratch: &mut ShapeScratch,
        (budget, crew, cancel): (&Budget, &dyn Crew, Cancel<'_>),
    ) -> Result<Option<Self>, RasterError> {
        let Some(focus) = Focus::new(focus, to_device) else {
            return Ok(None);
        };
        let mut map = Self {
            focus,
            window: pixels.intersect(surface),
            indices: Buffer::new(),
        };
        if pixels.is_empty() {
            return Ok(Some(map));
        }
        // The path is rasterized with its box at the origin, so that it stays in the range of the fixed-point coordinates.
        let [m11, m12, m21, m22, dx, dy] = to_device.0;
        let moved = |value: f32, by: i32| (f64::from(value) - f64::from(by)) as f32;
        let (dx, dy) = (moved(dx, pixels.left), moved(dy, pixels.top));
        let local = Matrix([m11, m12, m21, m22, dx, dy]);
        scratch.coverage.begin();
        flatten(path, &local, |edge| scratch.coverage.add_edge(edge, budget))?;
        if scratch.coverage.has_non_finite() {
            return Ok(None);
        }
        if !map.window.is_empty() {
            let done = map.write(pixels, scratch, (budget, crew, cancel));
            if done.is_err() {
                map.release(budget);
                return done.map(|()| None);
            }
        }
        Ok(Some(map))
    }

    fn write(
        &mut self,
        pixels: &PixelBox,
        scratch: &mut ShapeScratch,
        (budget, crew, cancel): (&Budget, &dyn Crew, Cancel<'_>),
    ) -> Result<(), RasterError> {
        let ShapeScratch {
            coverage,
            transform,
            distances,
        } = scratch;
        let window = self.window;
        let (width, columns) = (pixels.right - pixels.left, window.width());
        let left = window.left - pixels.left;
        let (top, bottom) = (window.top - pixels.top, window.bottom - pixels.top);
        let height = pixels.bottom - pixels.top;
        let options = FillOptions {
            clip: PixelBox {
                left: 0,
                top: 0,
                right: width,
                bottom: height,
            },
            rule: FillRule::NonZero,
            antialias: true,
        };
        // No row that is farther from the window than the largest distance along a row of it can be nearer, so only a band of
        // rows takes part.
        let mut largest = 0;
        distances.fill(budget, columns, 0)?;
        coverage.spans(&options, budget, cancel, |y, spans| {
            if (top..bottom).contains(&y) {
                row_distances(spans, width, left, distances);
                largest = distances.iter().copied().fold(largest, i64::max);
            }
            Ok(())
        })?;
        let reach = if largest == INFINITY {
            height
        } else {
            (largest as f64).sqrt().ceil().min(f64::from(height)) as i32
        };
        let band_top = (top - reach).max(0);
        let band_bottom = bottom.saturating_add(reach).min(height);
        let band = usize::try_from(band_bottom - band_top).unwrap_or(0);
        let cells = columns.checked_mul(band).ok_or(BudgetError::Overflow)?;
        distances.fill(budget, cells, 0)?;
        coverage.spans(&options, budget, cancel, |y, spans| {
            let row = usize::try_from(y - band_top).ok().filter(|&row| row < band);
            if let Some(row) = row.and_then(|row| distances.chunks_mut(columns.max(1)).nth(row)) {
                row_distances(spans, width, left, row);
            }
            Ok(())
        })?;
        transform.columns(distances, columns, budget, crew, cancel)?;

        let count = columns
            .checked_mul(window.height())
            .ok_or(BudgetError::Overflow)?;
        self.indices.fill(budget, count, 0)?;
        let above = usize::try_from(top - band_top).unwrap_or(0);
        let skipped = above.saturating_mul(columns);
        let distances = distances.get(skipped..).unwrap_or_default();
        let focus = self.focus;
        let threads = (crew, HEAVY);
        let indices = &mut *self.indices;
        each_row(threads, indices, columns, window.top, cancel, |y, row| {
            let line = usize::try_from(y - window.top).unwrap_or(usize::MAX);
            let start = line.saturating_mul(columns);
            let distances = distances.get(start..).unwrap_or_default();
            for ((x, entry), &squared) in (window.left..).zip(row).zip(distances) {
                let to_boundary = if squared == INFINITY {
                    f64::INFINITY
                } else {
                    (squared as f64).sqrt()
                };
                let to_focus = focus.distance([f64::from(x) + 0.5, f64::from(y) + 0.5]);
                *entry = index(to_focus, to_boundary);
            }
        })?;
        Ok(())
    }

    /// The index into the color table for a pixel. Outside the pixels of the map every pixel is outside the path.
    #[must_use]
    pub fn index_at(&self, x: i32, y: i32) -> u16 {
        let Self { window, .. } = self;
        let is_inside =
            (window.left..window.right).contains(&x) && (window.top..window.bottom).contains(&y);
        let known = if is_inside {
            let cell = |value: i32, from: i32| usize::try_from(value - from).unwrap_or(0);
            let row = cell(y, window.top).saturating_mul(window.width());
            self.indices.get(row.saturating_add(cell(x, window.left)))
        } else {
            None
        };
        known.copied().unwrap_or_else(|| {
            let distance = self
                .focus
                .distance([f64::from(x) + 0.5, f64::from(y) + 0.5]);
            if distance > 0.0 { LAST_INDEX } else { 0 }
        })
    }

    /// The bytes of the map.
    #[must_use]
    pub fn bytes(&self) -> usize {
        size_of_val::<[u16]>(&self.indices)
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.indices.release(budget);
    }
}

/// The bounds of a path for [`place`] and whether it is empty.
#[must_use]
pub fn bounds_of(path: impl IntoIterator<Item = Segment> + Clone) -> (Rect, bool) {
    let is_empty = path.clone().into_iter().next().is_none();
    (path_bounds(path), is_empty)
}

/// Draws a [`ShapeMap`].
#[derive(Debug, Clone, Copy)]
pub struct ShapeShader<'a> {
    /// The indices.
    pub map: &'a ShapeMap,
    /// The colors.
    pub table: &'a GradientTable,
}

impl Shader for ShapeShader<'_> {
    fn shade(&self, _: &Kernels, x: i32, y: i32, pixels: &mut [[u8; 4]]) {
        for (x, pixel) in (x..).zip(pixels) {
            *pixel = self.table.at(self.map.index_at(x, y));
        }
    }
}
