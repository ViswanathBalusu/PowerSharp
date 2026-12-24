//! The passes of a blur over 16-bit samples.

use core::arch::aarch64::*;

use super::{load_u16x4, load_u32x4, store_u16x4, store_u32x4};
use crate::scalar;

#[target_feature(enable = "neon")]
pub(super) fn add_weighted(sums: &mut [u32], samples: &[u16], weight: u32) {
    let length = sums.len().min(samples.len());
    let (sums, _) = sums.split_at_mut(length);
    let (samples, _) = samples.split_at(length);
    let ((chunks, tail), (sample_chunks, sample_tail)) =
        (sums.as_chunks_mut::<4>(), samples.as_chunks::<4>());
    for (chunk, samples) in chunks.iter_mut().zip(sample_chunks) {
        let samples = vmovl_u16(load_u16x4(samples));
        store_u32x4(chunk, vmlaq_n_u32(load_u32x4(chunk), samples, weight));
    }
    (scalar::KERNELS.add_weighted)(tail, sample_tail, weight);
}

#[target_feature(enable = "neon")]
pub(super) fn mean(line: &[u16], output: &mut [u16], lanes: usize, reach: (usize, usize)) {
    let size = reach.0.saturating_add(reach.1).saturating_add(1);
    // Above this size the sums do not fit 31 bits.
    let size = u32::try_from(size)
        .ok()
        .filter(|size| (2..1 << 15).contains(size));
    match (size, lanes) {
        (Some(size), 4) => mean_of::<1>(line, output, size, reach),
        (Some(size), 16) => mean_of::<4>(line, output, size, reach),
        (Some(size), 64) => mean_of::<16>(line, output, size, reach),
        _ => scalar::mean(line, output, lanes, reach),
    }
}

/// [`mean`] for `N` registers of four samples.
#[target_feature(enable = "neon")]
fn mean_of<const N: usize>(
    line: &[u16],
    output: &mut [u16],
    size: u32,
    (left, right): (usize, usize),
) {
    // With k = 31 + ceil(log2 size) and m = ceil(2^k / size), which is below 2^32, floor(n / size) is (n m) >> k for every n
    // below 2^31: the error of m is below `size`, so that of the product is below 2^31 size, which is at most 2^k. The sum of
    // `size` samples and a half is below 2^31.
    let bits = u32::BITS - (size - 1).leading_zeros();
    let inverse = (1_u64 << (31 + bits)).div_ceil(u64::from(size));
    let inverse = vdup_n_u32(u32::try_from(inverse).unwrap_or(u32::MAX));
    let half = vdupq_n_u32(size / 2);
    // The high halves of the products are shifted by the rest of k.
    let shift = vdupq_n_s32(1 - (bits as i32));

    let (line, _) = line.as_chunks::<4>();
    let (output, _) = output.as_chunks_mut::<4>();
    let (line, _) = line.as_chunks::<N>();
    let (output, _) = output.as_chunks_mut::<N>();
    let mut sums = [vdupq_n_u32(0); N];
    let mut entering = line.iter();
    let mut leaving = line.iter();
    for pixel in entering.by_ref().take(right) {
        for (sum, samples) in sums.iter_mut().zip(pixel) {
            *sum = vaddw_u16(*sum, load_u16x4(samples));
        }
    }
    for (x, target) in output.iter_mut().enumerate() {
        if let Some(pixel) = entering.next() {
            for (sum, samples) in sums.iter_mut().zip(pixel) {
                *sum = vaddw_u16(*sum, load_u16x4(samples));
            }
        }
        for (values, &sum) in target.iter_mut().zip(&sums) {
            let sum = vaddq_u32(sum, half);
            let low = vmull_u32(vget_low_u32(sum), inverse);
            let high = vmull_u32(vget_high_u32(sum), inverse);
            let high = vuzp2q_u32(vreinterpretq_u32_u64(low), vreinterpretq_u32_u64(high));
            store_u16x4(values, vmovn_u32(vshlq_u32(high, shift)));
        }
        if x >= left
            && let Some(pixel) = leaving.next()
        {
            for (sum, samples) in sums.iter_mut().zip(pixel) {
                *sum = vsubw_u16(*sum, load_u16x4(samples));
            }
        }
    }
}
