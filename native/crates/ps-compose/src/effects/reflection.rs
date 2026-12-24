//! The reflection (T26.09.05): the content with an opacity that changes along a direction, blurred and transformed.

use ps_image::blur::{blur_plane, half_width};
use ps_raster::bands::HEAVY;
use ps_raster::{PixelBox, Plane, RasterError};

use super::frame::{Placement, Projection, Sampler};
use super::{Content16, Framed, ONE, Steps, divide, draw_over};

/// A reflection of the list.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Reflection {
    pub(crate) blur_radius: f32,
    /// At the start and at the end.
    pub(crate) opacity: [f32; 2],
    pub(crate) position: [f32; 2],
    pub(crate) fade_direction: f32,
    pub(crate) placement: Placement,
}

/// The opacity at a place between the start and the end of the ramp.
fn ramp(place: f64, opacity: [f32; 2], position: [f32; 2]) -> f64 {
    let ([start_opacity, end_opacity], [start, end]) =
        (opacity.map(f64::from), position.map(f64::from));
    if start == end {
        return if place < start {
            start_opacity
        } else {
            end_opacity
        };
    }
    let share = (place - start) / (end - start);
    if share.is_nan() || share <= 0.0 {
        start_opacity
    } else if share >= 1.0 {
        end_opacity
    } else {
        start_opacity + ((end_opacity - start_opacity) * share)
    }
}

impl Reflection {
    fn sigma(&self, steps: &Steps<'_>) -> f64 {
        steps.radius(self.blur_radius) / 2.0
    }

    /// The pixels of `clip` that the reflection reaches.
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

    /// Draws the reflection over `target`.
    pub(crate) fn draw(
        &self,
        target: &mut Content16<'_>,
        source: &Framed<'_, '_>,
        steps: &Steps<'_>,
    ) -> Result<(), RasterError> {
        let Some(projection) = Projection::new(source.frame, &self.placement) else {
            return Ok(());
        };
        let sigma = self.sigma(steps);
        let pixels = *source.content.pixels();
        let blurred = pixels.grown(half_width(sigma));
        let output = projection.reach(&blurred, target.pixels());
        if output.is_empty() {
            return Ok(());
        }
        let mut faded = self.faded(source, &projection, steps)?;
        if blurred != pixels {
            faded = blur_plane(
                &faded,
                blurred,
                (sigma, sigma),
                steps.budget,
                steps.crew,
                steps.cancel,
            )?;
        }
        let sampler = Sampler(&faded);
        let threads = (steps.crew, HEAVY);
        target.each_row(&output, threads, steps.cancel, |y, row| {
            for (x, pixel) in (output.left..).zip(row) {
                if let Some(color) = sampler.sample(projection.source(x, y))
                    && let [.., alpha] = color
                    && alpha != 0
                {
                    draw_over(pixel, color.map(u32::from));
                }
            }
        })?;
        Ok(())
    }

    fn faded<'a>(
        &self,
        source: &Framed<'_, '_>,
        projection: &Projection,
        steps: &Steps<'a>,
    ) -> Result<Content16<'a>, RasterError> {
        let [unit_x, unit_y] = source.frame.direction(self.fade_direction);
        // The place of a point of the content along the direction, after the transform.
        let forward = projection.forward;
        let [anchor_x, anchor_y] = projection.anchor;
        let along_x = (unit_x * forward.a) + (unit_y * forward.c);
        let along_y = (unit_x * forward.b) + (unit_y * forward.d);
        let (mut low, mut high) = (f64::INFINITY, f64::NEG_INFINITY);
        for [x, y] in source.frame.corners() {
            let place = (along_x * (x - anchor_x)) + (along_y * (y - anchor_y));
            // A place that is not a number makes the extent one that is not used.
            if place.is_nan() {
                low = f64::NAN;
                break;
            }
            low = low.min(place);
            high = high.max(place);
        }
        let extent = high - low;
        let has_extent = extent > 0.0 && extent.is_finite();
        let pixels = *source.content.pixels();
        let mut faded = Plane::new(steps.budget, pixels, [0; 4])?;
        let threads = (steps.crew, HEAVY);
        faded.each_row(&pixels, threads, steps.cancel, |y, row| {
            let content = source.content.row(y);
            let y = f64::from(y) + 0.5 - anchor_y;
            for ((x, value), &pixel) in (pixels.left..).zip(row).zip(content) {
                let [.., alpha] = pixel;
                if alpha == 0 {
                    continue;
                }
                let x = f64::from(x) + 0.5 - anchor_x;
                let place = if has_extent {
                    (((along_x * x) + (along_y * y)) - low) / extent
                } else {
                    0.0
                };
                let opacity = ramp(place, self.opacity, self.position);
                let factor = ((opacity * f64::from(ONE)) + 0.5) as u32;
                *value = pixel.map(|channel| divide(u32::from(channel) * factor) as u16);
            }
        })?;
        Ok(faded)
    }
}
