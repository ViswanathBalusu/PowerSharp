//! The product of a coverage and a mask.

/// The kernel for the instruction set of the module that uses this.
macro_rules! mask_kernels {
    ($feature:literal) => {
        use super::*;
        use crate::scalar;

        /// The products of bytes / 255, rounded to the nearest: with x the product, (x + 128 + ((x + 128) >> 8)) >> 8, whose sum
        /// stays below 2^16.
        #[inline]
        #[target_feature(enable = $feature)]
        pub(super) fn multiply(a: Integers, b: Integers) -> Integers {
            let zero = zero();
            let low = multiply_u16(low_u8(a, zero), low_u8(b, zero));
            let high = multiply_u16(high_u8(a, zero), high_u8(b, zero));
            pack_u16(divide(low), divide(high))
        }

        #[inline]
        #[target_feature(enable = $feature)]
        fn divide(x: Integers) -> Integers {
            let y = add_u16(x, splat_u16(128));
            shift_right_u16::<8>(add_u16(y, shift_right_u16::<8>(y)))
        }

        #[target_feature(enable = $feature)]
        pub(super) fn mask(target: &mut [u8], outer: &[u8], coverage: u8) {
            let factor = splat_u8(coverage.cast_signed());
            let length = target.len().min(outer.len());
            let (target, _) = target.split_at_mut(length);
            let (outer, _) = outer.split_at(length);
            let ((chunks, tail), (outer_chunks, outer_tail)) =
                (target.as_chunks_mut::<BYTES>(), outer.as_chunks::<BYTES>());
            for (chunk, outer) in chunks.iter_mut().zip(outer_chunks) {
                store_bytes(chunk, multiply(load_bytes(outer), factor));
            }
            (scalar::KERNELS.mask)(tail, outer_tail, coverage);
        }
    };
}
