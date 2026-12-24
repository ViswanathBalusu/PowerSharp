//! Masks of the pixels at a distance from the content, as the managed `AlphaMorphology`: 65,535 inside and 0 outside.

use ps_image::edt::{DistanceTransform, INFINITY};
use ps_raster::bands::LIGHT;
use ps_raster::{PixelBox, Plane, RasterError};

use super::{Content, Steps};

/// A mask with one channel.
pub(crate) type Mask16<'a> = Plane<'a, [u16; 1]>;

/// The pixels from which a dilation by `distance` can bring content.
pub(crate) fn dilation_reach(distance: f64) -> i32 {
    if distance > 1.0 {
        (distance.min(super::MAX_RADIUS).ceil() as i32).saturating_sub(1)
    } else {
        0
    }
}

/// The squared distances from each pixel of `area` to the nearest one that `is_source` picks by its alpha, those outside the content
/// having the alpha 0; then the mask of the distances that `is_inside` accepts, for the pixels of `output`.
fn mask<'a>(
    content: &Content<'_>,
    area: &PixelBox,
    output: &PixelBox,
    is_source: impl Fn(u8) -> bool + Sync,
    is_inside: impl Fn(i64) -> bool + Sync,
    steps: &Steps<'a>,
) -> Result<Mask16<'a>, RasterError> {
    let (budget, cancel) = (steps.budget, steps.cancel);
    let threads = (steps.crew, LIGHT);
    let outside = if is_source(0) { 0 } else { INFINITY };
    let mut grid = Plane::new(budget, *area, outside)?;
    let pixels = content.pixels().intersect(area);
    grid.each_row(&pixels, threads, cancel, |y, distances| {
        let row = content.cut(y, pixels.left, pixels.right);
        for (&[.., alpha], distance) in row.iter().zip(distances) {
            *distance = if is_source(alpha) { 0 } else { INFINITY };
        }
    })?;
    let mut transform = DistanceTransform::new();
    let width = area.width();
    let done = transform.grid(grid.values_mut(), width, budget, steps.crew, cancel);
    transform.release(budget);
    done?;
    let mut mask = Plane::new(budget, *output, [0])?;
    mask.each_row(output, threads, cancel, |y, row| {
        let distances = grid.cut(y, output.left, output.right);
        for (value, &distance) in row.iter_mut().zip(distances) {
            if is_inside(distance) {
                *value = [u16::MAX];
            }
        }
    })?;
    Ok(mask)
}

/// The pixels of the content that are further than `distance` from every transparent one; all around the content is transparent.
pub(crate) fn eroded<'a>(
    content: &Content<'_>,
    distance: f64,
    steps: &Steps<'a>,
) -> Result<Mask16<'a>, RasterError> {
    let limit = distance * distance;
    // Of the pixels around the content, those next to it are the nearest.
    let area = content.pixels().grown(1);
    mask(
        content,
        &area,
        content.pixels(),
        |alpha| alpha == 0,
        |squared| squared as f64 > limit,
        steps,
    )
}

/// The pixels of `output` that are nearer than `distance` to one of the content.
pub(crate) fn dilated<'a>(
    content: &Content<'_>,
    distance: f64,
    output: &PixelBox,
    steps: &Steps<'a>,
) -> Result<Mask16<'a>, RasterError> {
    let limit = distance * distance;
    mask(
        content,
        output,
        output,
        |alpha| alpha != 0,
        |squared| squared != INFINITY && (squared as f64) < limit,
        steps,
    )
}
