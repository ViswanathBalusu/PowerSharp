//! Source-over compositing of a color through spans of coverage and a clip mask (spec 25 section 6.4, FR-RAS-045 and
//! FR-RAS-046, T26.05.06): d = s + div255(d * (255 - a)) for each channel of the premultiplied source s with alpha a.

use crate::div255::{div255, multiply};
use crate::mask::Mask;
use crate::surface::BYTES_PER_PIXEL;
use crate::sweep::Span;

/// A premultiplied color: red, green, blue, alpha, none above alpha.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct PixelColor([u8; BYTES_PER_PIXEL]);

/// A component of a color as 0 to 255, halves up; NaN is 0.
fn component(value: f32) -> u8 {
    // The conversion saturates, and the product and the sum are exact in f64.
    (f64::from(value) * 255.0 + 0.5) as u8
}

impl PixelColor {
    /// The color with straight alpha, as the managed `SolidShader` converts it: quantized first, then premultiplied.
    #[must_use]
    pub fn from_straight(color: [f32; 4]) -> Self {
        let [red, green, blue, alpha] = color.map(component);
        Self([
            multiply(red, alpha),
            multiply(green, alpha),
            multiply(blue, alpha),
            alpha,
        ])
    }

    /// The bytes.
    #[must_use]
    pub const fn bytes(self) -> [u8; BYTES_PER_PIXEL] {
        self.0
    }

    /// Whether drawing with the color changes nothing.
    #[must_use]
    pub const fn is_transparent(self) -> bool {
        self.alpha() == 0
    }

    const fn alpha(self) -> u8 {
        let [_, _, _, alpha] = self.0;
        alpha
    }

    /// The color times a coverage.
    fn scaled(self, coverage: u8) -> Self {
        Self(self.0.map(|channel| multiply(channel, coverage)))
    }

    /// Draws the color over every pixel of `pixels`.
    pub fn draw(self, pixels: &mut [u8]) {
        match self.alpha() {
            0 => {}
            u8::MAX => self.fill(pixels),
            _ => self.blend(pixels),
        }
    }

    /// [`PixelColor::draw`] for an opaque color.
    fn fill(self, pixels: &mut [u8]) {
        let (pixels, _) = pixels.as_chunks_mut::<BYTES_PER_PIXEL>();
        pixels.fill(self.0);
    }

    /// [`PixelColor::draw`] for every color.
    pub fn blend(self, pixels: &mut [u8]) {
        let rest = u32::from(u8::MAX - self.alpha());
        let (pixels, _) = pixels.as_chunks_mut::<BYTES_PER_PIXEL>();
        for pixel in pixels {
            for (value, source) in pixel.iter_mut().zip(self.0) {
                // At most 255 when the destination is premultiplied; the sum saturates when it is not.
                *value = source.saturating_add(div255(u32::from(*value) * rest) as u8);
            }
        }
    }
}

/// Draws a color over the pixels of a row that the spans cover, through a mask when there is one. `row` holds the pixels
/// from column 0 on, and what lies outside it is ignored.
pub fn draw_spans(row: &mut [u8], y: i32, spans: &[Span], mask: Option<&Mask>, color: PixelColor) {
    for span in spans {
        // The spans lie in the clip box, which starts at 0 or right of it.
        let Ok(start) = usize::try_from(span.x) else {
            continue;
        };
        let start = start.saturating_mul(BYTES_PER_PIXEL).min(row.len());
        let length = (span.length as usize).saturating_mul(BYTES_PER_PIXEL);
        let end = start.saturating_add(length).min(row.len());
        let Some(pixels) = row.get_mut(start..end) else {
            continue;
        };
        let Some(mask) = mask else {
            draw_covered(pixels, span.coverage, color);
            continue;
        };
        let mut rest = pixels;
        let coverage = mask.cut(y, span.x);
        let coverage = coverage.get(..span.length as usize).unwrap_or(coverage);
        for run in coverage.chunk_by(|a, b| a == b) {
            let length = run.len().saturating_mul(BYTES_PER_PIXEL).min(rest.len());
            let (pixels, after) = rest.split_at_mut(length);
            if let Some(&value) = run.first() {
                draw_covered(pixels, multiply(span.coverage, value), color);
            }
            rest = after;
        }
    }
}

fn draw_covered(pixels: &mut [u8], coverage: u8, color: PixelColor) {
    match coverage {
        0 => {}
        u8::MAX => color.draw(pixels),
        _ => color.scaled(coverage).draw(pixels),
    }
}
