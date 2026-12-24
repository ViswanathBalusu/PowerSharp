//! The glow (T26.09.04): the content widened, blurred and colored.

use ps_image::blur::{blur_plane, half_width};
use ps_raster::bands::HEAVY;
use ps_raster::div255::multiply;
use ps_raster::{PixelBox, PixelColor, RasterError};

use super::morphology::{dilated, dilation_reach};
use super::soft_edge::narrow;
use super::{Content, Content16, Steps, draw_over};

/// How far the content is widened and the standard deviation, in relation to the radius.
const DILATION: f64 = 0.46;
const SIGMA: f64 = 1.0 / 6.0;

/// The pixels that the glow of the content reaches.
pub(crate) fn reach(
    content: &PixelBox,
    visible: &PixelBox,
    radius: f32,
    steps: &Steps<'_>,
) -> PixelBox {
    let radius = steps.radius(radius);
    let reach = dilation_reach(radius * DILATION).saturating_add(half_width(radius * SIGMA));
    content.grown(reach).intersect(visible).union(content)
}

/// Draws the glow over `target`.
pub(crate) fn draw(
    target: &mut Content16<'_>,
    content: &Content<'_>,
    (radius, color): (f32, [f32; 4]),
    steps: &Steps<'_>,
) -> Result<(), RasterError> {
    let radius = steps.radius(radius);
    let color = PixelColor::from_straight(color);
    if radius <= 0.0 || color.is_transparent() {
        return Ok(());
    }
    let distance = radius * DILATION;
    let sigma = radius * SIGMA;
    let area = content.pixels().grown(dilation_reach(distance));
    let mask = dilated(content, distance, &area, steps)?;
    let output = area.grown(half_width(sigma)).intersect(target.pixels());
    let mask = blur_plane(
        &mask,
        output,
        (sigma, sigma),
        steps.budget,
        steps.crew,
        steps.cancel,
    )?;
    let threads = (steps.crew, HEAVY);
    target.each_row(&output, threads, steps.cancel, |y, pixels| {
        for (pixel, &[coverage]) in pixels.iter_mut().zip(mask.row(y)) {
            let coverage = narrow(coverage);
            if coverage != 0 {
                let glow = color.bytes().map(|value| multiply(value, coverage));
                draw_over(pixel, glow.map(|value| u32::from(value) * 257));
            }
        }
    })?;
    Ok(())
}
