//! Source-over of a color, of a row of colors and of a layer.

use core::arch::aarch64::*;

use super::{load_pixels, load_u8x16, multiply, rest_of, store_pixels};
use crate::kernels::Pixel;
use crate::scalar;

#[target_feature(enable = "neon")]
pub(super) fn color_over(pixels: &mut [Pixel], color: Pixel) {
    let source = vreinterpretq_u8_u32(vdupq_n_u32(u32::from_le_bytes(color)));
    let rest = rest_of(source);
    let (chunks, tail) = pixels.as_chunks_mut::<4>();
    for chunk in chunks {
        let under = multiply(load_pixels(chunk), rest);
        store_pixels(chunk, vqaddq_u8(source, under));
    }
    (scalar::KERNELS.color_over)(tail, color);
}

#[target_feature(enable = "neon")]
pub(super) fn colors_over(pixels: &mut [Pixel], colors: &[Pixel], coverage: u8) {
    let factor = vdupq_n_u8(coverage);
    let length = pixels.len().min(colors.len());
    let (pixels, _) = pixels.split_at_mut(length);
    let (colors, _) = colors.split_at(length);
    let ((chunks, tail), (color_chunks, color_tail)) =
        (pixels.as_chunks_mut::<4>(), colors.as_chunks::<4>());
    for (chunk, colors) in chunks.iter_mut().zip(color_chunks) {
        let mut source = load_pixels(colors);
        if coverage != u8::MAX {
            source = multiply(source, factor);
        }
        let under = multiply(load_pixels(chunk), rest_of(source));
        store_pixels(chunk, vqaddq_u8(source, under));
    }
    (scalar::KERNELS.colors_over)(tail, color_tail, coverage);
}

/// One coverage for the four channels of a pixel.
const SPREAD: [u8; 16] = [0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3];

#[target_feature(enable = "neon")]
pub(super) fn layer_over(
    pixels: &mut [Pixel],
    layer: &[Pixel],
    opacity: u8,
    coverage: Option<&[u8]>,
) {
    let factor = vdupq_n_u8(opacity);
    let spread = load_u8x16(&SPREAD);
    let length = pixels.len().min(layer.len());
    let length = coverage.map_or(length, |coverage| length.min(coverage.len()));
    let (pixels, _) = pixels.split_at_mut(length);
    let (layer, _) = layer.split_at(length);
    let coverage = coverage.map(|coverage| coverage.split_at(length).0.as_chunks::<4>());
    let ((chunks, tail), (layer_chunks, layer_tail)) =
        (pixels.as_chunks_mut::<4>(), layer.as_chunks::<4>());
    let mut covered = coverage.map(|(chunks, _)| chunks.iter());
    for (chunk, layer) in chunks.iter_mut().zip(layer_chunks) {
        let mut source = load_pixels(layer);
        if opacity != u8::MAX {
            source = multiply(source, factor);
        }
        if let Some(&coverage) = covered.as_mut().and_then(Iterator::next) {
            let coverage = vreinterpretq_u8_u32(vdupq_n_u32(u32::from_le_bytes(coverage)));
            source = multiply(source, vqtbl1q_u8(coverage, spread));
        }
        let under = multiply(load_pixels(chunk), rest_of(source));
        store_pixels(chunk, vaddq_u8(source, under));
    }
    let coverage = coverage.map(|(_, tail)| tail);
    (scalar::KERNELS.layer_over)(tail, layer_tail, opacity, coverage);
}
