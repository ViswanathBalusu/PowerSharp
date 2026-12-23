//! Source-over compositing of a color or a shader through spans of coverage and a clip mask (spec 25 section 6.4, FR-RAS-045
//! and FR-RAS-046, T26.05.06): d = s + div255(d * (255 - a)) for each channel of the premultiplied source s with alpha a.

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

    /// The color of a pixel.
    #[must_use]
    pub const fn from_premultiplied(bytes: [u8; BYTES_PER_PIXEL]) -> Self {
        Self(bytes)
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

/// The pixels that a [`Shader`] gives at a time; enough for most runs and little to clear for a short one.
const SEGMENT: usize = 256;

/// A paint whose color depends on the place.
pub trait Shader {
    /// Replaces `pixels` by the premultiplied colors at the centers of the pixels from (`x`, `y`) to the right. What a pixel
    /// gets depends on its place only and not on the length of the row.
    fn shade(&self, x: i32, y: i32, pixels: &mut [[u8; BYTES_PER_PIXEL]]);
}

/// What is drawn through coverage.
#[derive(Clone, Copy)]
pub enum Source<'a> {
    /// One color.
    Solid(PixelColor),
    /// A color for each place.
    Shader(&'a dyn Shader),
}

impl From<PixelColor> for Source<'_> {
    fn from(color: PixelColor) -> Self {
        Self::Solid(color)
    }
}

impl core::fmt::Debug for Source<'_> {
    fn fmt(&self, formatter: &mut core::fmt::Formatter<'_>) -> core::fmt::Result {
        match self {
            Self::Solid(color) => formatter.debug_tuple("Solid").field(color).finish(),
            Self::Shader(_) => formatter.write_str("Shader"),
        }
    }
}

impl Source<'_> {
    /// Whether drawing changes nothing wherever it is.
    #[must_use]
    pub const fn is_transparent(&self) -> bool {
        match self {
            Self::Solid(color) => color.is_transparent(),
            Self::Shader(_) => false,
        }
    }

    /// Draws over the pixels from (`x`, `y`) to the right through one coverage.
    fn draw(&self, pixels: &mut [u8], x: i32, y: i32, coverage: u8) {
        if coverage == 0 {
            return;
        }
        match self {
            Self::Solid(color) if coverage == u8::MAX => color.draw(pixels),
            Self::Solid(color) => color.scaled(coverage).draw(pixels),
            Self::Shader(shader) => {
                let (pixels, _) = pixels.as_chunks_mut::<BYTES_PER_PIXEL>();
                let mut x = x;
                for pixels in pixels.chunks_mut(SEGMENT) {
                    let mut shaded = [[0; BYTES_PER_PIXEL]; SEGMENT];
                    let shaded = shaded.get_mut(..pixels.len()).unwrap_or_default();
                    shader.shade(x, y, shaded);
                    for (pixel, &color) in pixels.iter_mut().zip(shaded.iter()) {
                        PixelColor(color).scaled(coverage).blend(pixel);
                    }
                    x = x.saturating_add(SEGMENT as i32);
                }
            }
        }
    }
}

/// Draws over the pixels of a row that the spans cover, through a mask when there is one. `row` holds the pixels from column 0
/// on, and what lies outside it is ignored.
pub fn draw_spans(
    row: &mut [u8],
    y: i32,
    spans: &[Span],
    mask: Option<&Mask>,
    source: &Source<'_>,
) {
    for span in spans {
        draw_span(row, y, span, mask, source);
    }
}

/// [`draw_spans`] for one span.
pub fn draw_span(row: &mut [u8], y: i32, span: &Span, mask: Option<&Mask>, source: &Source<'_>) {
    // The spans lie in the clip box, which starts at 0 or right of it.
    let Ok(first) = usize::try_from(span.x) else {
        return;
    };
    let start = first.saturating_mul(BYTES_PER_PIXEL).min(row.len());
    let length = (span.length as usize).saturating_mul(BYTES_PER_PIXEL);
    let end = start.saturating_add(length).min(row.len());
    let Some(pixels) = row.get_mut(start..end) else {
        return;
    };
    let Some(mask) = mask else {
        source.draw(pixels, span.x, y, span.coverage);
        return;
    };
    let mut rest = pixels;
    let mut x = span.x;
    let coverage = mask.cut(y, span.x);
    let coverage = coverage.get(..span.length as usize).unwrap_or(coverage);
    for run in coverage.chunk_by(|a, b| a == b) {
        let length = run.len().saturating_mul(BYTES_PER_PIXEL).min(rest.len());
        let (pixels, after) = rest.split_at_mut(length);
        if let Some(&value) = run.first() {
            source.draw(pixels, x, y, multiply(span.coverage, value));
        }
        x = x.saturating_add_unsigned(u32::try_from(run.len()).unwrap_or(u32::MAX));
        rest = after;
    }
}
