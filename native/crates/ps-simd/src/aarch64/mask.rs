//! The product of a coverage and a mask.

use core::arch::aarch64::*;

use super::{load_u8x16, multiply, store_u8x16};
use crate::scalar;

#[target_feature(enable = "neon")]
pub(super) fn mask(target: &mut [u8], outer: &[u8], coverage: u8) {
    let factor = vdupq_n_u8(coverage);
    let length = target.len().min(outer.len());
    let (target, _) = target.split_at_mut(length);
    let (outer, _) = outer.split_at(length);
    let ((chunks, tail), (outer_chunks, outer_tail)) =
        (target.as_chunks_mut::<16>(), outer.as_chunks::<16>());
    for (chunk, outer) in chunks.iter_mut().zip(outer_chunks) {
        store_u8x16(chunk, multiply(load_u8x16(outer), factor));
    }
    (scalar::KERNELS.mask)(tail, outer_tail, coverage);
}
