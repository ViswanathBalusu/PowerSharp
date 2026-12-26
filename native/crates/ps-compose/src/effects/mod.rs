//! The layer effects (spec 25 section 6.10, spec 26 section 6.6, FR-NAT-070, FR-NAT-072), with the pixels of the managed
//! `EffectPipeline`.
//!
//! - `stack`: the order of the effects of a layer, and the surface that shadows, glow and reflection are drawn on.
//! - `blur`, `soft_edge`: change the 8-bit content; `inner_shadow`, `fill_overlay`: change the content at 16 bits.
//! - `shadow`, `glow`, `reflection`: are drawn under the content.
//! - `frame`: the geometry; `morphology`: masks at a distance from the content.
//!
//! Everything is in the space of the surface around the layer. What an effect gives for a pixel depends on the content and not on
//! which other pixels are asked for, so each step can be cut into tiles.

pub(crate) mod blur;
pub(crate) mod fill_overlay;
pub(crate) mod frame;
pub(crate) mod glow;
pub(crate) mod inner_shadow;
mod morphology;
pub(crate) mod reflection;
pub(crate) mod shadow;
pub(crate) mod soft_edge;
pub(crate) mod stack;

use ps_geom::matrix::Matrix;
use ps_image::blur::blur_plane;
use ps_raster::{Budget, Cancel, Crew, PixelBox, PixelColor, Plane, RasterError};

use frame::Frame;

/// The pixels of a layer.
pub(crate) type Content<'a> = Plane<'a, [u8; 4]>;

/// The pixels of a layer at 16 bits.
pub(crate) type Content16<'a> = Plane<'a, [u16; 4]>;

/// The largest radius in pixels.
pub(crate) const MAX_RADIUS: f64 = 65_536.0;

const ONE: u32 = 65_535;

/// The pixels within a step of the highest level that a blur can have, 2^14.
const GRID: i32 = (1 << 14) - 1;

/// `product` / 65,535, rounded to the nearest.
const fn divide(product: u32) -> u32 {
    product.wrapping_add(32_767) / ONE
}

/// The root of the area that a transform makes of a unit.
#[must_use]
pub fn device_scale(transform: &Matrix) -> f64 {
    let [m11, m12, m21, m22, _, _] = transform.0.map(f64::from);
    ((m11 * m22) - (m12 * m21)).abs().sqrt()
}

/// A radius of a layer effect in pixels, at most `most`.
pub(crate) fn radius(points: f32, scale: f64, most: f64) -> f64 {
    let radius = f64::from(points) * scale;
    if points > 0.0 && radius > 0.0 {
        radius.min(most).min(MAX_RADIUS)
    } else {
        0.0
    }
}

/// What the steps of the effects need.
#[derive(Clone, Copy)]
pub(crate) struct Steps<'a> {
    pub(crate) budget: &'a Budget,
    pub(crate) crew: &'a dyn Crew,
    pub(crate) cancel: Cancel<'a>,
    /// The pixels of a point.
    pub(crate) scale: f64,
    /// The largest radius in pixels.
    pub(crate) most: f64,
    /// The pixel of the page that pixel (0, 0) of the surface around the layer is ([`crate::Execution::grid`]).
    pub(crate) grid: [i32; 2],
}

impl<'a> Steps<'a> {
    /// The blurred pixels of `output`. The reduced samples of a wide blur are counted from the page, so that an island and a mask,
    /// whose surfaces begin elsewhere, have the pixels of the whole page.
    pub(crate) fn blurred<const N: usize>(
        &self,
        source: Plane<'_, [u16; N]>,
        output: PixelBox,
        sigma: f64,
    ) -> Result<Plane<'a, [u16; N]>, RasterError> {
        // Only the place within a step of the highest level matters.
        let [x, y] = self.grid.map(|pixel| pixel & GRID);
        let blurred = blur_plane(
            &source.moved(x, y),
            output.moved(x, y),
            (sigma, sigma),
            self.budget,
            self.crew,
            self.cancel,
        )?;
        Ok(blurred.moved(-x, -y))
    }

    fn radius(&self, points: f32) -> f64 {
        radius(points, self.scale, self.most)
    }
}

/// The content with its frame.
#[derive(Clone, Copy)]
pub(crate) struct Framed<'s, 'a> {
    pub(crate) content: &'s Content16<'a>,
    pub(crate) frame: &'s Frame,
}

/// Draws a premultiplied color over a pixel.
fn draw_over(pixel: &mut [u16; 4], color: [u32; 4]) {
    let [.., alpha] = color;
    if color == [0; 4] {
        return;
    }
    let keep = ONE - alpha;
    for (value, color) in pixel.iter_mut().zip(color) {
        *value = (color + divide(u32::from(*value) * keep)) as u16;
    }
}

/// A premultiplied 8-bit color at 16 bits.
fn wide_color(color: [f32; 4]) -> [u32; 4] {
    PixelColor::from_straight(color)
        .bytes()
        .map(|value| u32::from(value) * 257)
}
