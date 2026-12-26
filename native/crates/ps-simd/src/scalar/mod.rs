//! The kernels without SIMD instructions, which define what every other version gives.

pub(crate) mod blend;
pub(crate) mod blur;
pub(crate) mod gradient;
mod sample;

use crate::Level;
use crate::kernels::{Kernels, Pixel};

pub use blend::evaluate;
pub use gradient::{extend, index_of, map, parameter};
pub use sample::{BICUBIC_WEIGHTS, bicubic_pixel, bilinear_pixel};

#[cfg(any(
    target_arch = "x86_64",
    all(target_arch = "aarch64", target_endian = "little")
))]
pub(crate) use sample::{COLUMN_SHIFT, ROW_SHIFT, weights_of};

/// The table.
pub static KERNELS: Kernels = Kernels {
    level: Level::Scalar,
    color_over,
    colors_over,
    layer_over,
    mask,
    linear: gradient::linear,
    bilinear: sample::bilinear,
    bicubic: sample::bicubic,
    convolve: blur::convolve,
    halve: blur::halve,
    double_even: blur::double_even,
    double_odd: blur::double_odd,
    blend: blend::blend,
};

/// `x` / 255 rounded to the nearest integer, exact for the products of two bytes, 0 to 65,025.
#[must_use]
pub const fn div255(x: u32) -> u32 {
    let y = x + 128;
    (y + (y >> 8)) >> 8
}

/// The product of two values in 1/255.
#[must_use]
pub const fn multiply(a: u8, b: u8) -> u8 {
    div255(a as u32 * b as u32) as u8
}

fn color_over(pixels: &mut [Pixel], color: Pixel) {
    let [.., alpha] = color;
    let rest = u32::from(u8::MAX - alpha);
    for pixel in pixels {
        for (value, source) in pixel.iter_mut().zip(color) {
            *value = source.saturating_add(div255(u32::from(*value) * rest) as u8);
        }
    }
}

fn colors_over(pixels: &mut [Pixel], colors: &[Pixel], coverage: u8) {
    for (pixel, color) in pixels.iter_mut().zip(colors) {
        let color = color.map(|channel| multiply(channel, coverage));
        let [.., alpha] = color;
        let rest = u32::from(u8::MAX - alpha);
        for (value, source) in pixel.iter_mut().zip(color) {
            *value = source.saturating_add(div255(u32::from(*value) * rest) as u8);
        }
    }
}

/// A pixel of a layer over one under it.
fn layer_pixel(pixel: &mut Pixel, source: Pixel, opacity: u8, coverage: u8) {
    let source = source.map(|channel| multiply(multiply(channel, opacity), coverage));
    let [.., alpha] = source;
    let rest = u32::from(255 - alpha);
    for (value, source) in pixel.iter_mut().zip(source) {
        *value = source.wrapping_add(div255(u32::from(*value) * rest) as u8);
    }
}

fn layer_over(pixels: &mut [Pixel], layer: &[Pixel], opacity: u8, coverage: Option<&[u8]>) {
    let pixels = pixels.iter_mut().zip(layer);
    match coverage {
        None => {
            for (pixel, &source) in pixels {
                layer_pixel(pixel, source, opacity, u8::MAX);
            }
        }
        Some(coverage) => {
            for ((pixel, &source), &coverage) in pixels.zip(coverage) {
                layer_pixel(pixel, source, opacity, coverage);
            }
        }
    }
}

fn mask(target: &mut [u8], outer: &[u8], coverage: u8) {
    for (value, &outer) in target.iter_mut().zip(outer) {
        *value = multiply(outer, coverage);
    }
}
