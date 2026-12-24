//! The inner shadow (T26.09.05): what lies outside the content, moved, blurred, colored and drawn within the content.

use ps_image::blur::{blur_plane, half_width};
use ps_raster::bands::HEAVY;
use ps_raster::{Plane, RasterError};

use super::frame::{Frame, Sampler};
use super::{Content16, ONE, Steps, divide, wide_color};

/// An inner shadow of the list.
#[derive(Debug, Clone, Copy)]
pub(crate) struct InnerShadow {
    pub(crate) color: [f32; 4],
    pub(crate) blur_radius: f32,
    pub(crate) distance: f32,
    pub(crate) direction: f32,
}

impl InnerShadow {
    /// Draws the shadow into the content; whether it may have changed.
    pub(crate) fn apply(
        &self,
        content: &mut Content16<'_>,
        frame: &Frame,
        steps: &Steps<'_>,
    ) -> Result<bool, RasterError> {
        let [red, green, blue, opacity] = wide_color(self.color);
        let [offset_x, offset_y] = frame.offset(self.distance, self.direction);
        if opacity == 0 || !offset_x.is_finite() || !offset_y.is_finite() {
            return Ok(false);
        }
        let sigma = steps.radius(self.blur_radius) / 2.0;
        let pixels = *content.pixels();
        let grown = pixels.grown(half_width(sigma));
        let mut shadow = Plane::new(steps.budget, grown, [0])?;
        let sampler = Sampler(content);
        let threads = (steps.crew, HEAVY);
        shadow.each_row(&grown, threads, steps.cancel, |y, row| {
            let center_y = f64::from(y) + 0.5 - offset_y;
            for (x, value) in (grown.left..).zip(row) {
                let center_x = f64::from(x) + 0.5 - offset_x;
                let sample = sampler.sample([center_x, center_y]);
                let alpha = sample.map_or(0, |[.., alpha]| alpha);
                *value = [u16::MAX - alpha];
            }
        })?;
        if grown != pixels {
            shadow = blur_plane(
                &shadow,
                pixels,
                (sigma, sigma),
                steps.budget,
                steps.crew,
                steps.cancel,
            )?;
        }
        content.each_row(&pixels, threads, steps.cancel, |y, row| {
            for (pixel, &[coverage]) in row.iter_mut().zip(shadow.row(y)) {
                let [.., inside] = pixel.map(u32::from);
                let coverage = u32::from(coverage);
                if inside == 0 || coverage == 0 {
                    continue;
                }
                let keep = ONE - divide(opacity * coverage);
                for (value, color) in pixel.iter_mut().zip([red, green, blue]) {
                    let shadow = divide(divide(color * coverage) * inside);
                    let sum = shadow + divide(u32::from(*value) * keep);
                    *value = sum.min(inside) as u16;
                }
            }
        })?;
        Ok(true)
    }
}
