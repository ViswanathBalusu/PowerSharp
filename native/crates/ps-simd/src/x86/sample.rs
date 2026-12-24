//! Bilinear and Catmull-Rom sampling, as many pixels at a time as a register has halves of 16 bytes.

/// The kernels for the instruction set of the module that uses this.
macro_rules! sample_kernels {
    ($feature:literal) => {
        use super::*;
        use crate::kernels::Pixel;
        use crate::scalar;

        /// Two values of 16 bits in turn: `first` for the lower eight bytes of each half and `second` for the upper ones.
        #[inline]
        #[target_feature(enable = $feature)]
        fn sides(first: [u16; WIDE], second: [u16; WIDE]) -> Integers {
            let twice = |values: [u16; WIDE]| {
                each_i32(values.map(|value| (u32::from(value) * 0x1_0001).cast_signed()))
            };
            low_u64(twice(first), twice(second))
        }

        #[target_feature(enable = $feature)]
        pub(super) fn bilinear(texels: &[[Pixel; 4]], weights: &[[u16; 2]], pixels: &mut [Pixel]) {
            let length = pixels.len().min(texels.len()).min(weights.len());
            let (pixels, _) = pixels.split_at_mut(length);
            let (texels, texel_tail) = texels.split_at(length).0.as_chunks::<WIDE>();
            let (weights, weight_tail) = weights.split_at(length).0.as_chunks::<WIDE>();
            let (chunks, tail) = pixels.as_chunks_mut::<WIDE>();
            let zero = zero();
            let half = splat_u32(1 << 15);
            for ((chunk, texels), weights) in chunks.iter_mut().zip(texels).zip(weights) {
                let bytes = texels.map(|four| super::bytes_of(&four));
                let texels = join(bytes.each_ref());
                let across = sides(weights.map(|[fx, _]| 256 - fx), weights.map(|[fx, _]| fx));
                let down = sides(weights.map(|[_, fy]| 256 - fy), weights.map(|[_, fy]| fy));
                // Means of bytes in 1/256, which stay below 2^16.
                let top = multiply_u16(low_u8(texels, zero), across);
                let low = multiply_u16(high_u8(texels, zero), across);
                let rows = add_u16(low_u64(top, low), high_u64(top, low));
                // The products of 32 bits from their halves.
                let (lower, upper) = (multiply_u16(rows, down), multiply_high_u16(rows, down));
                let sum = add_u32(low_u16(lower, upper), high_u16(lower, upper));
                *chunk = narrow_pixels(shift_right_u32::<16>(add_u32(sum, half)));
            }
            (scalar::KERNELS.bilinear)(texel_tail, weight_tail, tail);
        }

        /// The weights of two texels next to each other, for each pair of their channels.
        #[inline]
        #[target_feature(enable = $feature)]
        fn pairs(weights: [[i16; 2]; WIDE]) -> Integers {
            each_i32(weights.map(|[first, second]| {
                let (first, second) = (first.cast_unsigned(), second.cast_unsigned());
                (u32::from(first) | (u32::from(second) << 16)).cast_signed()
            }))
        }

        #[target_feature(enable = $feature)]
        pub(super) fn bicubic(texels: &[[Pixel; 16]], phases: &[[u8; 2]], pixels: &mut [Pixel]) {
            // The channels of the first two texels beside each other, and then those of the last two.
            const ORDER: [u8; 16] = [0, 4, 1, 5, 2, 6, 3, 7, 8, 12, 9, 13, 10, 14, 11, 15];
            let length = pixels.len().min(texels.len()).min(phases.len());
            let (pixels, _) = pixels.split_at_mut(length);
            let (texels, texel_tail) = texels.split_at(length).0.as_chunks::<WIDE>();
            let (phases, phase_tail) = phases.split_at(length).0.as_chunks::<WIDE>();
            let (chunks, tail) = pixels.as_chunks_mut::<WIDE>();
            let order = halves(&ORDER);
            let (zero, most) = (zero(), splat_u32(255));
            let row_half = splat_u32(1 << (scalar::ROW_SHIFT - 1));
            let column_half = splat_u32(1 << (scalar::COLUMN_SHIFT - 1));
            for ((chunk, texels), phases) in chunks.iter_mut().zip(texels).zip(phases) {
                let across = phases.map(|[phase, _]| scalar::weights_of(phase));
                let left = pairs(across.map(|[first, second, ..]| [first, second]));
                let right = pairs(across.map(|[.., third, fourth]| [third, fourth]));
                let down = phases.map(|[_, phase]| scalar::weights_of(phase));
                let mut sum = zero;
                for row in 0..4 {
                    let bytes = texels.each_ref().map(|texels| {
                        let row = texels.as_chunks::<4>().0.get(row).copied();
                        super::bytes_of(&row.unwrap_or_default())
                    });
                    let weight = down
                        .map(|weights| i32::from(weights.get(row).copied().unwrap_or_default()));
                    let texels = shuffle_u8(join(bytes.each_ref()), order);
                    let row = add_u32(
                        multiply_add_i16(low_u8(texels, zero), left),
                        multiply_add_i16(high_u8(texels, zero), right),
                    );
                    let row = shift_right_i32::<{ scalar::ROW_SHIFT }>(add_u32(row, row_half));
                    sum = add_u32(sum, multiply_u32(row, each_i32(weight)));
                }
                let sum = shift_right_i32::<{ scalar::COLUMN_SHIFT }>(add_u32(sum, column_half));
                let sum = min_i32(max_i32(sum, zero), most);
                *chunk = narrow_pixels(min_i32(sum, last_u32(sum)));
            }
            (scalar::KERNELS.bicubic)(texel_tail, phase_tail, tail);
        }
    };
}
