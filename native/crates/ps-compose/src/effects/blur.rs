//! The blur of the content (T26.09.04): the standard deviation is half the radius.

use ps_image::blur::{blur_plane, half_width, narrow, widen};
use ps_raster::bands::LIGHT;
use ps_raster::{PixelBox, Plane, RasterError};

use super::{Content, Content16, Steps};

/// The content at 16 bits.
pub(crate) fn wide<'a>(
    content: &Content<'_>,
    steps: &Steps<'a>,
) -> Result<Content16<'a>, RasterError> {
    let mut result = Plane::new(steps.budget, *content.pixels(), [0; 4])?;
    let threads = (steps.crew, LIGHT);
    result.each_row(content.pixels(), threads, steps.cancel, |y, row| {
        for (value, &pixel) in row.iter_mut().zip(content.row(y)) {
            *value = widen(pixel);
        }
    })?;
    Ok(result)
}

/// The content at 8 bits.
pub(crate) fn narrowed<'a>(
    content: &Content16<'_>,
    steps: &Steps<'a>,
) -> Result<Content<'a>, RasterError> {
    let mut result = Plane::new(steps.budget, *content.pixels(), [0; 4])?;
    let threads = (steps.crew, LIGHT);
    result.each_row(content.pixels(), threads, steps.cancel, |y, row| {
        for (value, &pixel) in row.iter_mut().zip(content.row(y)) {
            *value = narrow(pixel);
        }
    })?;
    Ok(result)
}

/// The blurred content, or `None` when the blur changes nothing. With `grow` it takes the pixels of `visible` that the blur reaches,
/// and otherwise those of the content.
pub(crate) fn apply<'a>(
    content: &Content<'_>,
    (radius, grow): (f32, bool),
    visible: &PixelBox,
    steps: &Steps<'a>,
) -> Result<Option<Content<'a>>, RasterError> {
    let sigma = steps.radius(radius) / 2.0;
    let reach = half_width(sigma);
    let mut output = *content.pixels();
    if grow {
        output = output.grown(reach).intersect(visible);
    }
    if reach == 0 || output.is_empty() {
        return Ok(None);
    }
    let source = wide(content, steps)?;
    let blurred = blur_plane(
        &source,
        output,
        (sigma, sigma),
        steps.budget,
        steps.crew,
        steps.cancel,
    )?;
    drop(source);
    narrowed(&blurred, steps).map(Some)
}
