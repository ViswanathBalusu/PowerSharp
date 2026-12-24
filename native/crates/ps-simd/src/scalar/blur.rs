//! The passes of a blur over 16-bit samples (FR-RAS-231).

use crate::kernels::MAX_LANES;

pub(super) fn add_weighted(sums: &mut [u32], samples: &[u16], weight: u32) {
    for (sum, &sample) in sums.iter_mut().zip(samples) {
        *sum = sum.wrapping_add(weight.wrapping_mul(u32::from(sample)));
    }
}

pub(crate) fn mean(line: &[u16], output: &mut [u16], lanes: usize, (left, right): (usize, usize)) {
    let size = (left as u64) + (right as u64) + 1;
    let half = size / 2;
    // The quotient of a sum of `size` samples: with 46 bits after the point the product is exact enough for sizes below 2^15
    // and stays below 2^63.
    let inverse = (size < 1 << 15).then(|| (1_u64 << 46).div_ceil(size));
    let mut sums = [0_u64; MAX_LANES];
    let sums = sums.get_mut(..lanes).unwrap_or_default();
    let lanes = lanes.max(1);
    let mut entering = line.chunks_exact(lanes);
    let mut leaving = line.chunks_exact(lanes);
    for pixel in entering.by_ref().take(right) {
        for (sum, &value) in sums.iter_mut().zip(pixel) {
            *sum += u64::from(value);
        }
    }
    for (x, target) in output.chunks_exact_mut(lanes).enumerate() {
        if let Some(pixel) = entering.next() {
            for (sum, &value) in sums.iter_mut().zip(pixel) {
                *sum += u64::from(value);
            }
        }
        match inverse {
            Some(inverse) => {
                for (value, &sum) in target.iter_mut().zip(sums.iter()) {
                    *value = ((sum + half).wrapping_mul(inverse) >> 46) as u16;
                }
            }
            None => {
                for (value, &sum) in target.iter_mut().zip(sums.iter()) {
                    *value = ((sum + half) / size) as u16;
                }
            }
        }
        if x >= left
            && let Some(pixel) = leaving.next()
        {
            for (sum, &value) in sums.iter_mut().zip(pixel) {
                *sum -= u64::from(value);
            }
        }
    }
}
