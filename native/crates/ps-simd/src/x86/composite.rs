//! Source-over of a color, of a row of colors and of a layer.

/// The kernels for the instruction set of the module that uses this.
macro_rules! composite_kernels {
    ($feature:literal) => {
        use super::*;
        use crate::kernels::Pixel;
        use crate::scalar;

        /// Whole pixels as bytes.
        #[inline]
        #[target_feature(enable = $feature)]
        fn load(pixels: &[Pixel; LANES]) -> Integers {
            load_u32(&pixels.map(u32::from_le_bytes))
        }

        #[inline]
        #[target_feature(enable = $feature)]
        fn store(pixels: &mut [Pixel; LANES], register: Integers) {
            let mut items = [0; LANES];
            store_u32(&mut items, register);
            *pixels = items.map(u32::to_le_bytes);
        }

        /// 255 less the alpha of each pixel, for each of its channels.
        #[inline]
        #[target_feature(enable = $feature)]
        fn rest_of(colors: Integers) -> Integers {
            let alphas = halves(&[3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15]);
            invert(shuffle_u8(colors, alphas), splat_u8(-1))
        }

        #[target_feature(enable = $feature)]
        pub(super) fn color_over(pixels: &mut [Pixel], color: Pixel) {
            let source = splat_u32(i32::from_le_bytes(color));
            let rest = rest_of(source);
            let (chunks, tail) = pixels.as_chunks_mut::<LANES>();
            for chunk in chunks {
                let under = mask::multiply(load(chunk), rest);
                store(chunk, add_saturated_u8(source, under));
            }
            (scalar::KERNELS.color_over)(tail, color);
        }

        #[target_feature(enable = $feature)]
        pub(super) fn colors_over(pixels: &mut [Pixel], colors: &[Pixel], coverage: u8) {
            let factor = splat_u8(coverage.cast_signed());
            let length = pixels.len().min(colors.len());
            let (pixels, _) = pixels.split_at_mut(length);
            let (colors, _) = colors.split_at(length);
            let ((chunks, tail), (color_chunks, color_tail)) =
                (pixels.as_chunks_mut::<LANES>(), colors.as_chunks::<LANES>());
            for (chunk, colors) in chunks.iter_mut().zip(color_chunks) {
                let mut source = load(colors);
                if coverage != u8::MAX {
                    source = mask::multiply(source, factor);
                }
                let under = mask::multiply(load(chunk), rest_of(source));
                store(chunk, add_saturated_u8(source, under));
            }
            (scalar::KERNELS.colors_over)(tail, color_tail, coverage);
        }

        #[target_feature(enable = $feature)]
        pub(super) fn layer_over(
            pixels: &mut [Pixel],
            layer: &[Pixel],
            opacity: u8,
            coverage: Option<&[u8]>,
        ) {
            let factor = splat_u8(opacity.cast_signed());
            // The lowest byte of an item of 32 bits, four times.
            let spread = halves(&[0, 0, 0, 0, 4, 4, 4, 4, 8, 8, 8, 8, 12, 12, 12, 12]);
            let length = pixels.len().min(layer.len());
            let length = coverage.map_or(length, |coverage| length.min(coverage.len()));
            let (pixels, _) = pixels.split_at_mut(length);
            let (layer, _) = layer.split_at(length);
            let coverage =
                coverage.map(|coverage| coverage.split_at(length).0.as_chunks::<LANES>());
            let ((chunks, tail), (layer_chunks, layer_tail)) =
                (pixels.as_chunks_mut::<LANES>(), layer.as_chunks::<LANES>());
            let mut covered = coverage.map(|(chunks, _)| chunks.iter());
            for (chunk, layer) in chunks.iter_mut().zip(layer_chunks) {
                let mut source = load(layer);
                if opacity != u8::MAX {
                    source = mask::multiply(source, factor);
                }
                if let Some(&coverage) = covered.as_mut().and_then(Iterator::next) {
                    let coverage = shuffle_u8(widen_u8(coverage), spread);
                    source = mask::multiply(source, coverage);
                }
                let under = mask::multiply(load(chunk), rest_of(source));
                store(chunk, add_u8(source, under));
            }
            let coverage = coverage.map(|(_, tail)| tail);
            (scalar::KERNELS.layer_over)(tail, layer_tail, opacity, coverage);
        }
    };
}
