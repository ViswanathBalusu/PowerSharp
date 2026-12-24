//! Images as paints (FR-RAS-138, T26.07.06), as the managed `ImagePaintShader`.
//!
//! The image has its natural size times the scale of the paint and is placed by the alignment in the box of what is drawn,
//! which is first brought to the space of the paint. Place and texel are computed in `f64`.

use ps_geom::bounds::Rect;
use ps_geom::matrix::Matrix;
use ps_image::{Axis, Outside, Sampling, Texels};
use ps_raster::simd::Kernels;
use ps_raster::{ImageRef, Shader};

use crate::space::PaintSpace;

/// How an image repeats.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum TileMode {
    /// Not at all.
    None,
    /// As it is.
    Tile,
    /// Every second column mirrored.
    FlipX,
    /// Every second row mirrored.
    FlipY,
    /// Both.
    FlipXy,
}

/// What decides the size of a tile.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Natural {
    /// The size in pixels, or in points when there is no resolution.
    pub size: [f64; 2],
    /// The resolution of each axis in pixels per inch.
    pub dpi: Option<[f32; 2]>,
    /// The part of the image that is shown.
    pub crop: [f32; 2],
    /// The scale of the paint.
    pub scale: [f32; 2],
}

const POINTS_PER_INCH: f64 = 72.0;
const DEFAULT_DPI: f64 = 96.0;

impl Natural {
    /// The size of a tile in the space of the paint.
    #[must_use]
    pub fn tile(&self) -> [f64; 2] {
        let Self {
            size: [width, height],
            dpi,
            crop: [crop_x, crop_y],
            scale: [scale_x, scale_y],
        } = *self;
        let [dpi_x, dpi_y] = match dpi {
            Some([x, y]) => [Some(x), Some(y)],
            None => [None, None],
        };
        let side = |size: f64, crop: f32, dpi: Option<f32>, scale: f32| {
            let size = size * f64::from(crop);
            let size = match dpi {
                Some(dpi) if dpi > 0.0 => size * POINTS_PER_INCH / f64::from(dpi),
                Some(_) => size * POINTS_PER_INCH / DEFAULT_DPI,
                None => size,
            };
            // Rounded to `f32` before the scale.
            f64::from(size as f32) * f64::from(scale)
        };
        [
            side(width, crop_x, dpi_x, scale_x),
            side(height, crop_y, dpi_y, scale_y),
        ]
    }
}

/// The transform of the unit square of a tile to the device, without its place; `None` when it has no inverse.
#[must_use]
pub fn tile_to_device(space: &PaintSpace, [width, height]: [f64; 2]) -> Option<Matrix> {
    let [m11, m12, m21, m22, ..] = space.to_device().0.map(f64::from);
    let matrix = Matrix([
        (m11 * width) as f32,
        (m12 * width) as f32,
        (m21 * height) as f32,
        (m22 * height) as f32,
        0.0,
        0.0,
    ]);
    matrix.inverse().map(|_| matrix)
}

/// Where the tiles are.
#[derive(Debug, Clone, Copy)]
pub struct ImagePaint {
    mode: TileMode,
    to_device: [f64; 6],
    determinant: f64,
    origin: [f64; 2],
    tile: [f64; 2],
}

impl ImagePaint {
    /// The tiles of the given size for a box in the current space. `alignment` counts the nine places from the top left, row by
    /// row. `None` when nothing is drawn.
    #[must_use]
    pub fn new(
        space: &PaintSpace,
        paint: &Matrix,
        area: &Rect,
        tile: [f64; 2],
        mode: TileMode,
        alignment: u8,
    ) -> Option<Self> {
        let area = area.transformed(&paint.inverse()?);
        if !area.is_finite() {
            return None;
        }
        let to_device = space.to_device().0.map(f64::from);
        let [m11, m12, m21, m22, ..] = to_device;
        let [width, height] = tile;
        let place = |start: f32, length: f32, tile: f64, step: u8| {
            f64::from(start) + ((f64::from(length) - tile) * f64::from(step) / 2.0)
        };
        Some(Self {
            mode,
            to_device,
            determinant: (m11 * m22) - (m12 * m21),
            origin: [
                place(area.x, area.width, width, alignment % 3),
                place(area.y, area.height, height, alignment / 3),
            ],
            tile,
        })
    }

    /// The paint with the pixels of its image, or of a smaller copy.
    #[must_use]
    pub fn shader<'a>(&self, image: ImageRef<'a>, sampling: Sampling) -> ImageShader<'a> {
        let outside = |is_mirrored: bool| match self.mode {
            TileMode::None => Outside::Clamp,
            _ if is_mirrored => Outside::Mirror,
            _ => Outside::Wrap,
        };
        let mirrors_columns = matches!(self.mode, TileMode::FlipX | TileMode::FlipXy);
        let mirrors_rows = matches!(self.mode, TileMode::FlipY | TileMode::FlipXy);
        ImageShader {
            paint: *self,
            size: [f64::from(image.width()), f64::from(image.height())],
            texels: Texels {
                image,
                columns: Axis::whole(image.width(), outside(mirrors_columns)),
                rows: Axis::whole(image.height(), outside(mirrors_rows)),
            },
            sampling,
        }
    }
}

/// Draws an [`ImagePaint`].
#[derive(Debug, Clone, Copy)]
pub struct ImageShader<'a> {
    paint: ImagePaint,
    size: [f64; 2],
    texels: Texels<'a>,
    sampling: Sampling,
}

impl Shader for ImageShader<'_> {
    fn shade(&self, kernels: &Kernels, x: i32, y: i32, pixels: &mut [[u8; 4]]) {
        let ImagePaint {
            mode,
            to_device: [m11, m12, m21, m22, move_x, move_y],
            determinant,
            origin: [origin_x, origin_y],
            tile: [width, height],
        } = self.paint;
        let repeats = mode != TileMode::None;
        let [columns, rows] = self.size;
        let dy = f64::from(y) + 0.5 - move_y;
        let place = |x: i32| {
            let dx = f64::from(x) + 0.5 - move_x;
            let mut column = ((((dx * m22) - (dy * m21)) / determinant) - origin_x) / width;
            let mut row = ((((dy * m11) - (dx * m12)) / determinant) - origin_y) / height;
            let is_inside = (0.0..1.0).contains(&column) && (0.0..1.0).contains(&row);
            if !column.is_finite() || !row.is_finite() || !(repeats || is_inside) {
                return None;
            }
            if repeats {
                // Every mode has a period of two tiles, so texel numbers stay small however far a tile is.
                column -= 2.0 * (column / 2.0).floor();
                row -= 2.0 * (row / 2.0).floor();
            }
            Some([column * columns, row * rows])
        };
        let places = (x..).map(place);
        self.sampling.row(kernels, &self.texels, places, pixels);
    }
}
