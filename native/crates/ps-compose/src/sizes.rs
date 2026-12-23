//! The pixel sizes that a page asks for: images, pattern tiles and shape gradients. The walk before a call and the executor
//! both use these functions, so an image that the walk requested has the size that the executor looks for.

use ps_dl::{DisplayList, Image, PaintSource, Rect};
use ps_geom::bounds::Rect as Area;
use ps_geom::matrix::Matrix;
use ps_image::sample::{Mapping, target_size};
use ps_paint::PaintSpace;
use ps_paint::image_paint::{Natural, tile_to_device};
use ps_paint::pattern::{Layout, MAX_TILE_PIXELS};
use ps_paint::shape::{MAX_SIDE, Placement, bounds_of, place};

use crate::caches::ImageKey;
use crate::executor::entry;

/// A rectangle of the list.
pub(crate) const fn area([x, y, width, height]: Rect) -> Area {
    Area {
        x,
        y,
        width,
        height,
    }
}

/// The pixel size of the image record, 0 for a vector image, which has none.
const fn intrinsic(image: &Image) -> [u32; 2] {
    if image.vector.is_some() {
        [0, 0]
    } else {
        [image.width, image.height]
    }
}

const fn key(image: &Image, [width, height]: [u32; 2]) -> ImageKey {
    ImageKey {
        image: image.handle,
        width,
        height,
    }
}

/// What a `DrawImage` under a transform to the device asks for; `None` when it draws nothing.
#[must_use]
pub fn drawn_image(
    image: &Image,
    device: &Matrix,
    source: Rect,
    max_pixels: u64,
) -> Option<ImageKey> {
    let source = area(source);
    if !Mapping::is_drawable(device, &source) {
        return None;
    }
    let part = [source.width, source.height];
    Some(key(
        image,
        target_size(device, part, intrinsic(image), max_pixels),
    ))
}

/// The size of a tile of an image paint in the space of the paint.
#[must_use]
pub fn natural_tile(image: &Image, scale: [f32; 2]) -> [f64; 2] {
    let [_, _, crop_width, crop_height] = image.crop;
    let (size, dpi) = match image.vector {
        Some(vector) => (vector.size.map(f64::from), None),
        None => (
            [f64::from(image.width), f64::from(image.height)],
            Some(image.dpi),
        ),
    };
    Natural {
        size,
        dpi,
        crop: [crop_width, crop_height],
        scale,
    }
    .tile()
}

/// What an image paint asks for, and the transform of the unit square of its tile; `None` when it draws nothing.
#[must_use]
pub fn painted_image(
    image: &Image,
    scale: [f32; 2],
    space: &PaintSpace,
    max_pixels: u64,
) -> Option<(ImageKey, Matrix)> {
    let device = tile_to_device(space, natural_tile(image, scale))?;
    let size = target_size(&device, [1.0, 1.0], intrinsic(image), max_pixels);
    Some((key(image, size), device))
}

/// What a pattern with an image as its tile asks for.
#[must_use]
pub const fn tile_image(image: &Image, layout: &Layout) -> ImageKey {
    key(image, [layout.width, layout.height])
}

/// Whether the core draws a tile of this size; the managed backend draws larger ones reduced or in parts.
#[must_use]
pub const fn is_tile_small(layout: &Layout) -> bool {
    layout.pixels() <= MAX_TILE_PIXELS && layout.width <= MAX_SIDE && layout.height <= MAX_SIDE
}

/// Whether the core draws the paint with this transform to the device. Only a shape gradient that covers too many pixels is
/// refused here.
#[must_use]
pub fn is_shape_small(
    list: &DisplayList,
    source: &PaintSource,
    device: &Matrix,
    max_pixels: u64,
) -> bool {
    let PaintSource::Shape { boundary, .. } = *source else {
        return true;
    };
    let Some(path) = entry(&list.paths, boundary) else {
        return true;
    };
    let (bounds, is_empty) = bounds_of(list.segments(path));
    !matches!(
        place(&bounds, is_empty, device, max_pixels),
        Placement::TooLarge
    )
}

/// The transform that draws the sub-list of a vector image into the unit square and on by `matrix`, as the managed
/// `VectorImage.DestinationTransform`.
#[must_use]
pub fn vector_transform(image: &Image, size: [f32; 2], source: Rect, matrix: &Matrix) -> Matrix {
    let [crop_x, crop_y, crop_width, crop_height] = image.crop.map(f64::from);
    let [width, height] = size.map(f64::from);
    let [source_x, source_y, source_width, source_height] = source.map(f64::from);
    let (shown_width, shown_height) = (crop_width * width, crop_height * height);
    let scale_x = 1.0 / (source_width * shown_width);
    let scale_y = 1.0 / (source_height * shown_height);
    let x = -((crop_x * width) + (source_x * shown_width)) * scale_x;
    let y = -((crop_y * height) + (source_y * shown_height)) * scale_y;
    let [m11, m12, m21, m22, dx, dy] = matrix.0.map(f64::from);
    Matrix(
        [
            scale_x * m11,
            scale_x * m12,
            scale_y * m21,
            scale_y * m22,
            (x * m11) + (y * m21) + dx,
            (x * m12) + (y * m22) + dy,
        ]
        .map(|value| value as f32),
    )
}
