//! One color (FR-RAS-130), as the managed `SolidShader`.

use ps_raster::PixelColor;

/// The premultiplied pixel of a color with straight alpha: rounded to 8 bits first and multiplied by the alpha then.
#[must_use]
pub fn pixel(color: [f32; 4]) -> PixelColor {
    PixelColor::from_straight(color)
}
