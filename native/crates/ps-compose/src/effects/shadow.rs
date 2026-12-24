//! The outer shadow (T26.09.05): the blurred alpha of the content, transformed and colored.

use ps_image::blur::{blur_plane, half_width};
use ps_raster::bands::{HEAVY, LIGHT};
use ps_raster::{PixelBox, Plane, RasterError};

use super::frame::{Placement, Projection, Sampler};
use super::{Content16, Framed, Steps, divide, draw_over, wide_color};

/// An outer shadow of the list.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Shadow {
    pub(crate) color: [f32; 4],
    pub(crate) blur_radius: f32,
    pub(crate) placement: Placement,
}

impl Shadow {
    fn sigma(&self, steps: &Steps<'_>) -> f64 {
        steps.radius(self.blur_radius) / 2.0
    }

    /// The pixels of `clip` that the shadow reaches.
    pub(crate) fn reach(
        &self,
        source: &Framed<'_, '_>,
        clip: &PixelBox,
        steps: &Steps<'_>,
    ) -> PixelBox {
        let blurred = source.content.pixels().grown(half_width(self.sigma(steps)));
        Projection::new(source.frame, &self.placement).map_or(PixelBox::EMPTY, |projection| {
            projection.reach(&blurred, clip)
        })
    }

    /// Draws the shadow over `target`.
    pub(crate) fn draw(
        &self,
        target: &mut Content16<'_>,
        source: &Framed<'_, '_>,
        steps: &Steps<'_>,
    ) -> Result<(), RasterError> {
        let color = wide_color(self.color);
        let [.., opacity] = color;
        let projection = Projection::new(source.frame, &self.placement);
        let Some(projection) = projection.filter(|_| opacity != 0) else {
            return Ok(());
        };
        let sigma = self.sigma(steps);
        let content = source.content;
        let blurred = content.pixels().grown(half_width(sigma));
        let output = projection.reach(&blurred, target.pixels());
        if output.is_empty() {
            return Ok(());
        }
        let mut alpha = Plane::new(steps.budget, *content.pixels(), [0])?;
        let (pixels, threads) = (*content.pixels(), (steps.crew, LIGHT));
        alpha.each_row(&pixels, threads, steps.cancel, |y, row| {
            for (value, &[.., content]) in row.iter_mut().zip(content.row(y)) {
                *value = [content];
            }
        })?;
        if blurred != *content.pixels() {
            alpha = blur_plane(
                &alpha,
                blurred,
                (sigma, sigma),
                steps.budget,
                steps.crew,
                steps.cancel,
            )?;
        }
        let sampler = Sampler(&alpha);
        let threads = (steps.crew, HEAVY);
        target.each_row(&output, threads, steps.cancel, |y, row| {
            for (x, pixel) in (output.left..).zip(row) {
                if let Some([alpha]) = sampler.sample(projection.source(x, y))
                    && alpha != 0
                {
                    draw_over(pixel, color.map(|value| divide(value * u32::from(alpha))));
                }
            }
        })?;
        Ok(())
    }
}
