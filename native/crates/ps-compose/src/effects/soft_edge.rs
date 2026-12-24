//! The soft edge (T26.09.04): the content fades out toward its edge.

use ps_image::blur::blur_plane;
use ps_raster::RasterError;
use ps_raster::bands::HEAVY;
use ps_raster::div255::multiply;

use super::morphology::eroded;
use super::{Content, Steps};

/// How far the content is taken back, in relation to the radius, and the half pixel from the center of a pixel to its side.
const EROSION: f64 = 0.885;
const PIXEL_EDGE: f64 = 0.5;

/// The standard deviation in relation to the radius.
const SIGMA: f64 = 1.0 / 3.0;

/// Multiplies the content by its feathered mask.
pub(crate) fn apply(
    content: &mut Content<'_>,
    radius: f32,
    steps: &Steps<'_>,
) -> Result<(), RasterError> {
    let radius = steps.radius(radius);
    if radius <= 0.0 {
        return Ok(());
    }
    let mask = eroded(content, (radius * EROSION) + PIXEL_EDGE, steps)?;
    let sigma = radius * SIGMA;
    let mask = blur_plane(
        &mask,
        *content.pixels(),
        (sigma, sigma),
        steps.budget,
        steps.crew,
        steps.cancel,
    )?;
    let (pixels, threads) = (*content.pixels(), (steps.crew, HEAVY));
    content.each_row(&pixels, threads, steps.cancel, |y, row| {
        for (pixel, &[coverage]) in row.iter_mut().zip(mask.row(y)) {
            let coverage = narrow(coverage);
            if coverage != u8::MAX {
                *pixel = pixel.map(|channel| multiply(channel, coverage));
            }
        }
    })?;
    Ok(())
}

/// A 16-bit sample at 8 bits.
pub(crate) const fn narrow(value: u16) -> u8 {
    (((value as u32 * 255) + 32_767) / 65_535) as u8
}
