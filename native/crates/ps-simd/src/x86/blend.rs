//! The separable blend modes, as many pixels at a time as a register has halves of four channels, with the operations of the
//! scalar kernel in its order. The alpha is computed with integers.

/// The kernel for the instruction set of the module that uses this.
macro_rules! blend_kernels {
    ($feature:literal) => {
        use super::*;
        use crate::kernels::{Pixel, Separable};
        use crate::scalar::{self, div255};

        /// The channels of pixels.
        #[inline]
        #[target_feature(enable = $feature)]
        fn channels(pixels: &[Pixel; WIDE]) -> Floats {
            let mut values = [0; LANES];
            for (value, &channel) in values.iter_mut().zip(pixels.as_flattened()) {
                *value = channel;
            }
            to_f32(widen_u8(values))
        }

        /// Channels without their alpha, at most 1; 0 when the alpha is 0.
        #[inline]
        #[target_feature(enable = $feature)]
        fn straight(channels: Floats, alphas: Floats) -> Floats {
            let quotient = min_f32(divide_f32(channels, alphas), splat_f32(1.0));
            and_not_f32(is_equal(alphas, splat_f32(0.0)), quotient)
        }

        #[inline]
        #[target_feature(enable = $feature)]
        fn screen(backdrop: Floats, source: Floats) -> Floats {
            sub_f32(add_f32(backdrop, source), multiply_f32(backdrop, source))
        }

        #[inline]
        #[target_feature(enable = $feature)]
        fn hard_light(backdrop: Floats, source: Floats) -> Floats {
            let doubled = multiply_f32(splat_f32(2.0), source);
            let low = multiply_f32(backdrop, doubled);
            let high = screen(backdrop, sub_f32(doubled, splat_f32(1.0)));
            select(is_at_most(source, splat_f32(0.5)), low, high)
        }

        /// The quotient where it is below 1, else 1.
        #[inline]
        #[target_feature(enable = $feature)]
        fn at_most_one(quotient: Floats) -> Floats {
            let one = splat_f32(1.0);
            select(is_less(quotient, one), quotient, one)
        }

        #[inline]
        #[target_feature(enable = $feature)]
        fn color_dodge(backdrop: Floats, source: Floats) -> Floats {
            let (zero, one) = (splat_f32(0.0), splat_f32(1.0));
            let quotient = at_most_one(divide_f32(backdrop, sub_f32(one, source)));
            let bright = select(is_at_most(one, source), one, quotient);
            select(is_equal(backdrop, zero), zero, bright)
        }

        #[inline]
        #[target_feature(enable = $feature)]
        fn color_burn(backdrop: Floats, source: Floats) -> Floats {
            let (zero, one) = (splat_f32(0.0), splat_f32(1.0));
            let quotient = at_most_one(divide_f32(sub_f32(one, backdrop), source));
            let dark = select(is_equal(source, zero), zero, sub_f32(one, quotient));
            select(is_at_most(one, backdrop), one, dark)
        }

        #[inline]
        #[target_feature(enable = $feature)]
        fn soft_light(backdrop: Floats, source: Floats) -> Floats {
            let one = splat_f32(1.0);
            let doubled = multiply_f32(splat_f32(2.0), source);
            let dark = multiply_f32(
                multiply_f32(sub_f32(one, doubled), backdrop),
                sub_f32(one, backdrop),
            );
            let dark = sub_f32(backdrop, dark);
            let polynomial = sub_f32(multiply_f32(splat_f32(16.0), backdrop), splat_f32(12.0));
            let polynomial = add_f32(multiply_f32(polynomial, backdrop), splat_f32(4.0));
            let polynomial = multiply_f32(polynomial, backdrop);
            let light = select(
                is_at_most(backdrop, splat_f32(0.25)),
                polynomial,
                sqrt_f32(backdrop),
            );
            let light = add_f32(
                backdrop,
                multiply_f32(sub_f32(doubled, one), sub_f32(light, backdrop)),
            );
            select(is_at_most(source, splat_f32(0.5)), dark, light)
        }

        /// The blend function of a mode.
        #[inline]
        #[target_feature(enable = $feature)]
        fn evaluate(mode: Separable, backdrop: Floats, source: Floats) -> Floats {
            match mode {
                Separable::Normal => source,
                Separable::Multiply => multiply_f32(backdrop, source),
                Separable::Screen => screen(backdrop, source),
                Separable::Overlay => hard_light(source, backdrop),
                Separable::Darken => select(is_less(source, backdrop), source, backdrop),
                Separable::Lighten => select(is_less(backdrop, source), source, backdrop),
                Separable::ColorDodge => color_dodge(backdrop, source),
                Separable::ColorBurn => color_burn(backdrop, source),
                Separable::HardLight => hard_light(backdrop, source),
                Separable::SoftLight => soft_light(backdrop, source),
                Separable::Difference => select(
                    is_at_most(source, backdrop),
                    sub_f32(backdrop, source),
                    sub_f32(source, backdrop),
                ),
                Separable::Exclusion => sub_f32(
                    add_f32(backdrop, source),
                    multiply_f32(multiply_f32(splat_f32(2.0), backdrop), source),
                ),
            }
        }

        #[target_feature(enable = $feature)]
        pub(super) fn blend(
            mode: Separable,
            pixels: &mut [Pixel],
            alphas: &[u8],
            colors: &[Pixel],
        ) {
            let length = pixels.len().min(alphas.len()).min(colors.len());
            let (chunks, tail) = pixels.split_at_mut(length).0.as_chunks_mut::<WIDE>();
            let (alphas, alpha_tail) = alphas.split_at(length).0.as_chunks::<WIDE>();
            let (colors, color_tail) = colors.split_at(length).0.as_chunks::<WIDE>();
            let whole = splat_f32(255.0);
            let one = splat_f32(1.0);
            for ((chunk, alphas), colors) in chunks.iter_mut().zip(alphas).zip(colors) {
                let source_alphas = colors.map(|[.., alpha]| alpha);
                if source_alphas.contains(&0) {
                    // A pixel under nothing stays as it is.
                    (scalar::KERNELS.blend)(mode, chunk, alphas, colors);
                    continue;
                }
                let (source, backdrop) = (channels(colors), channels(chunk));
                let source_of_255 = each_f32(source_alphas.map(f32::from));
                let under_of_255 = each_f32(alphas.map(f32::from));
                let source_alpha = divide_f32(source_of_255, whole);
                let under_alpha = divide_f32(under_of_255, whole);
                let blended = evaluate(
                    mode,
                    straight(backdrop, under_of_255),
                    straight(source, source_of_255),
                );
                let first = multiply_f32(divide_f32(source, whole), sub_f32(one, under_alpha));
                let second = multiply_f32(divide_f32(backdrop, whole), sub_f32(one, source_alpha));
                let third = multiply_f32(multiply_f32(source_alpha, under_alpha), blended);
                let result = add_f32(add_f32(first, second), third);
                let result = truncate_f32(add_f32(multiply_f32(result, whole), splat_f32(0.5)));
                // The color of a group is relative to the alpha of all that lies under it.
                let mut limits = [0; WIDE];
                let mut results = [0; WIDE];
                let source_and_under = source_alphas.iter().zip(alphas).zip(chunk.iter());
                let outputs = limits.iter_mut().zip(&mut results);
                for (((&alpha, &under), &[.., group]), (limit, result)) in
                    source_and_under.zip(outputs)
                {
                    let (alpha, inverse) = (u32::from(alpha), u32::from(255 - alpha));
                    let sum = alpha + div255(u32::from(under) * inverse);
                    *limit = sum.min(255).cast_signed();
                    *result = (alpha + div255(u32::from(group) * inverse)) as u8;
                }
                let result = min_i32(max_i32(result, zero()), each_i32(limits));
                *chunk = narrow_pixels(result);
                for ([.., alpha], result) in chunk.iter_mut().zip(results) {
                    *alpha = result;
                }
            }
            (scalar::KERNELS.blend)(mode, tail, alpha_tail, color_tail);
        }
    };
}
