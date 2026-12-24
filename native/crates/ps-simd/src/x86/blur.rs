//! The passes of a blur over 16-bit samples.

/// The kernels for the instruction set of the module that uses this, which adds `mean` for its numbers of registers.
macro_rules! blur_kernels {
    ($feature:literal) => {
        use super::*;
        use crate::scalar;

        #[target_feature(enable = $feature)]
        pub(super) fn add_weighted(sums: &mut [u32], samples: &[u16], weight: u32) {
            let factor = splat_u32(weight.cast_signed());
            let length = sums.len().min(samples.len());
            let (sums, _) = sums.split_at_mut(length);
            let (samples, _) = samples.split_at(length);
            let ((chunks, tail), (sample_chunks, sample_tail)) =
                (sums.as_chunks_mut::<LANES>(), samples.as_chunks::<LANES>());
            for (chunk, samples) in chunks.iter_mut().zip(sample_chunks) {
                let products = multiply_u32(widen_u16(samples), factor);
                store_u32(chunk, add_u32(load_u32(chunk), products));
            }
            (scalar::KERNELS.add_weighted)(tail, sample_tail, weight);
        }

        /// The samples of a mean, when it is one of several whose sums fit 31 bits.
        fn size_of((left, right): (usize, usize)) -> Option<u32> {
            u32::try_from(left.saturating_add(right).saturating_add(1))
                .ok()
                .filter(|size| (2..1 << 15).contains(size))
        }

        /// The means of lines whose pixels are `N` registers of samples.
        #[target_feature(enable = $feature)]
        pub(in crate::x86) fn mean_of<const N: usize>(
            line: &[u16],
            output: &mut [u16],
            size: u32,
            (left, right): (usize, usize),
        ) {
            // With k = 31 + ceil(log2 size) and m = ceil(2^k / size), which is below 2^32, floor(n / size) is (n m) >> k for
            // every n below 2^31: the error of m is below `size`, so that of the product is below 2^31 size, which is at most
            // 2^k. The sum of `size` samples and a half is below 2^31.
            let bits = u32::BITS - (size - 1).leading_zeros();
            let inverse = (1_u64 << (31 + bits)).div_ceil(u64::from(size));
            let inverse = splat_u32(u32::try_from(inverse).unwrap_or(u32::MAX).cast_signed());
            let half = splat_u32((size / 2).cast_signed());
            // The high halves of the products are shifted by the rest of k.
            let shift = core::arch::x86_64::_mm_cvtsi32_si128((bits - 1).cast_signed());

            let (line, _) = line.as_chunks::<LANES>();
            let (output, _) = output.as_chunks_mut::<LANES>();
            let (line, _) = line.as_chunks::<N>();
            let (output, _) = output.as_chunks_mut::<N>();
            let mut sums = [zero(); N];
            let mut entering = line.iter();
            let mut leaving = line.iter();
            for pixel in entering.by_ref().take(right) {
                for (sum, samples) in sums.iter_mut().zip(pixel) {
                    *sum = add_u32(*sum, widen_u16(samples));
                }
            }
            for (x, target) in output.iter_mut().enumerate() {
                if let Some(pixel) = entering.next() {
                    for (sum, samples) in sums.iter_mut().zip(pixel) {
                        *sum = add_u32(*sum, widen_u16(samples));
                    }
                }
                for (values, &sum) in target.iter_mut().zip(&sums) {
                    let sum = add_u32(sum, half);
                    let even = multiply_even_u32(sum, inverse);
                    let odd = multiply_even_u32(shift_right_u64::<32>(sum), inverse);
                    let high = interleave_u32(shift_right_u64::<32>(even), odd);
                    narrow_u16(values, shift_u32(high, shift));
                }
                if x >= left
                    && let Some(pixel) = leaving.next()
                {
                    for (sum, samples) in sums.iter_mut().zip(pixel) {
                        *sum = sub_u32(*sum, widen_u16(samples));
                    }
                }
            }
        }
    };
}
