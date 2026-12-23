//! Where an image is sampled and how (spec 25 section 6.6, FR-RAS-170 to FR-RAS-174, T26.08.01), with the values of the managed
//! `ImageMapping`, `Samplers` and `TexelAddressing`.
//!
//! Texel `i` covers the coordinates `i` to `i + 1`. Coordinates are `f64`; what comes after them is integer arithmetic.

use core::ops::RangeInclusive;

use ps_geom::bounds::Rect;
use ps_geom::matrix::Matrix;
use ps_raster::ImageRef;

use crate::{bicubic, bilinear};

/// Four channels of a pixel, premultiplied.
pub type Pixel = [u8; 4];

/// The largest coordinate that is converted to an integer.
const LIMIT: f64 = 4_194_304.0;

/// How far the edge of a source rectangle may be from a texel boundary without taking in the next texel.
const EDGE_TOLERANCE: f64 = 1e-3;

/// The part of a pixel by which an edge may be longer than a whole number without another pixel.
const TARGET_TOLERANCE: f64 = 1e-3;

/// The longest side at which an image is asked for, the default of the managed limit `MaxRenderDimension`.
const MAX_TARGET_SIDE: u32 = 32_768;

/// What is outside the texels.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Outside {
    /// The nearest texel.
    Clamp,
    /// The texels again.
    Wrap,
    /// The texels in the opposite order, then again.
    Mirror,
}

/// The texels of an axis that a sampler may read.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Axis {
    first: i32,
    last: i32,
    outside: Outside,
}

impl Axis {
    /// The texels of a range, which is not empty.
    #[must_use]
    pub const fn new(texels: &RangeInclusive<i32>, outside: Outside) -> Self {
        Self {
            first: *texels.start(),
            last: *texels.end(),
            outside,
        }
    }

    /// All `count` texels.
    #[must_use]
    pub fn whole(count: u32, outside: Outside) -> Self {
        let last = i32::try_from(count).unwrap_or(i32::MAX).saturating_sub(1);
        Self::new(&(0..=last), outside)
    }

    /// The texel that is read for a number.
    #[must_use]
    pub fn resolve(&self, index: i32) -> i32 {
        let Self {
            first,
            last,
            outside,
        } = *self;
        if (first..=last).contains(&index) {
            return index;
        }
        let count = i64::from(last) - i64::from(first) + 1;
        let period = match outside {
            Outside::Clamp => return if index < first { first } else { last },
            Outside::Wrap => count,
            Outside::Mirror => count * 2,
        };
        let offset = (i64::from(index) - i64::from(first)).rem_euclid(period.max(1));
        let offset = if offset >= count {
            period - 1 - offset
        } else {
            offset
        };
        // Within `count` of the first texel.
        first.saturating_add(offset as i32)
    }
}

/// The texels of an image or of a part of it.
#[derive(Debug, Clone, Copy)]
pub struct Texels<'a> {
    /// The image.
    pub image: ImageRef<'a>,
    /// The columns.
    pub columns: Axis,
    /// The rows.
    pub rows: Axis,
}

impl Texels<'_> {
    /// The texel at a column and a row, which may be outside.
    #[must_use]
    pub fn at(&self, column: i32, row: i32) -> Pixel {
        let row = u32::try_from(self.rows.resolve(row)).ok();
        let row = row.and_then(|row| self.image.row(row)).unwrap_or_default();
        let (pixels, _) = row.as_chunks();
        let column = usize::try_from(self.columns.resolve(column)).ok();
        let pixel = column.and_then(|column| pixels.get(column));
        // Both axes stay in the image.
        pixel.copied().unwrap_or_default()
    }
}

/// How the color between texels is found.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Sampling {
    /// The texel that contains the place.
    Nearest,
    /// The four texels around it.
    Bilinear,
    /// The sixteen texels around it.
    Bicubic,
}

/// How an image is drawn.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Interpolation {
    /// [`Sampling::Bilinear`].
    Bilinear,
    /// [`Sampling::Nearest`].
    Nearest,
    /// [`Sampling::Bicubic`].
    Bicubic,
    /// [`Sampling::Bicubic`] in a smaller copy of the image ([`crate::mip`]) when it is drawn at less than half its size.
    HighQuality,
}

impl Interpolation {
    /// How texels are read.
    #[must_use]
    pub const fn sampling(self) -> Sampling {
        match self {
            Self::Nearest => Sampling::Nearest,
            Self::Bilinear => Sampling::Bilinear,
            Self::Bicubic | Self::HighQuality => Sampling::Bicubic,
        }
    }
}

/// The lengths of the edges of the unit square under a matrix.
#[must_use]
pub fn edge_lengths(matrix: &Matrix) -> [f64; 2] {
    let [m11, m12, m21, m22, ..] = matrix.0.map(f64::from);
    [
        ((m11 * m11) + (m12 * m12)).sqrt(),
        ((m21 * m21) + (m22 * m22)).sqrt(),
    ]
}

/// The size in pixels at which an image is asked for (FR-RAS-171), when a matrix draws the part of the given size (in the unit
/// square of the image) from the unit square: the edges in whole pixels, divided by the part, and at most the `intrinsic`
/// size, which is 0 when there is none.
#[must_use]
pub fn target_size(
    device: &Matrix,
    [part_x, part_y]: [f32; 2],
    [intrinsic_x, intrinsic_y]: [u32; 2],
    max_pixels: u64,
) -> [u32; 2] {
    let [edge_x, edge_y] = edge_lengths(device);
    let width = target_side(edge_x, part_x, intrinsic_x);
    let height = target_side(edge_y, part_y, intrinsic_y);
    let most = u32::try_from(max_pixels.max(1) / u64::from(width)).unwrap_or(u32::MAX);
    [width, height.min(most.max(1))]
}

/// One side; the cast saturates.
fn target_side(edge: f64, part: f32, intrinsic: u32) -> u32 {
    // The tolerance keeps an exact size from being rounded up by the rounding of the matrix.
    let edge = (edge - TARGET_TOLERANCE).ceil();
    let wanted = ((edge / f64::from(part.min(1.0))) - TARGET_TOLERANCE).ceil();
    let most = match intrinsic {
        0 => MAX_TARGET_SIDE,
        side => side.min(MAX_TARGET_SIDE),
    };
    (wanted.max(1.0) as u32).min(most)
}

fn bound(coordinate: f64) -> f64 {
    if coordinate.is_nan() {
        0.0
    } else {
        coordinate.clamp(-LIMIT, LIMIT)
    }
}

/// The texel whose center is at or before a coordinate, and how far the coordinate is after it in 1/256.
pub(crate) fn split(coordinate: f64) -> (i32, i32) {
    let fixed = ((bound(coordinate) - 0.5) * 256.0).floor() as i32;
    (fixed >> 8, fixed & 255)
}

impl Sampling {
    /// The color at a place.
    #[must_use]
    pub fn sample(self, texels: &Texels<'_>, x: f64, y: f64) -> Pixel {
        match self {
            Self::Nearest => texels.at(bound(x).floor() as i32, bound(y).floor() as i32),
            Self::Bilinear => bilinear::sample(texels, x, y),
            Self::Bicubic => bicubic::sample(texels, x, y),
        }
    }
}

/// The way from device pixels to the texels of a part of an image that a matrix draws from the unit square.
#[derive(Debug, Clone, Copy)]
pub struct Mapping {
    device: [f64; 6],
    determinant: f64,
    /// The corner and the size of the part in texels.
    origin: [f64; 2],
    size: [f64; 2],
}

/// The texels of a part of an axis.
fn texel_range(start: f64, length: f64, size: u32) -> RangeInclusive<i32> {
    let end = f64::from(size) - 1.0;
    let first = (start + EDGE_TOLERANCE).floor().clamp(0.0, end);
    let last = (start + length - EDGE_TOLERANCE).ceil() - 1.0;
    first as i32..=last.clamp(first, end) as i32
}

impl Mapping {
    /// Whether a part of an image has an area on the device.
    #[must_use]
    pub fn is_drawable(device: &Matrix, part: &Rect) -> bool {
        part.is_finite() && !part.is_empty() && device.inverse().is_some()
    }

    /// Maps a part, given in the unit square of the image; `None` when nothing is drawn.
    #[must_use]
    pub fn new(device: &Matrix, part: &Rect, width: u32, height: u32) -> Option<Self> {
        if width == 0 || height == 0 || !Self::is_drawable(device, part) {
            return None;
        }
        let device = device.0.map(f64::from);
        let [a, b, c, d, ..] = device;
        let determinant = (a * d) - (b * c);
        let (width, height) = (f64::from(width), f64::from(height));
        (determinant != 0.0 && determinant.is_finite()).then(|| Self {
            device,
            determinant,
            origin: [f64::from(part.x) * width, f64::from(part.y) * height],
            size: [
                f64::from(part.width) * width,
                f64::from(part.height) * height,
            ],
        })
    }

    /// The columns and the rows of the part in an image of the given size, the only ones that are read (FR-RAS-174).
    #[must_use]
    pub fn texels(&self, width: u32, height: u32) -> [RangeInclusive<i32>; 2] {
        let ([x, y], [part_width, part_height]) = (self.origin, self.size);
        [
            texel_range(x, part_width, width),
            texel_range(y, part_height, height),
        ]
    }

    /// The place in texels of the center of a device pixel.
    #[must_use]
    pub fn map(&self, x: i32, y: i32) -> [f64; 2] {
        let [a, b, c, d, e, f] = self.device;
        let dx = f64::from(x) + 0.5 - e;
        let dy = f64::from(y) + 0.5 - f;
        let u = ((dx * d) - (dy * c)) / self.determinant;
        let v = ((a * dy) - (b * dx)) / self.determinant;
        let ([origin_x, origin_y], [width, height]) = (self.origin, self.size);
        [origin_x + (u * width), origin_y + (v * height)]
    }
}
