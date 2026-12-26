//! The passes of a blur over 16-bit samples (FR-RAS-231).
//!
//! The loops are written so that the compiler makes vectors of them: the tables of the other levels hold the same functions,
//! compiled for their instruction sets. Integers give the same samples with all of them.

/// The samples that [`convolve`] sums side by side.
const BLOCK: usize = 16;

#[inline(always)]
pub(crate) fn convolve(
    output: &mut [u16],
    samples: &[u16],
    stride: usize,
    weights: &[u32],
    start: u32,
) {
    let (blocks, rest) = output.as_chunks_mut::<BLOCK>();
    for (index, block) in blocks.iter_mut().enumerate() {
        let mut sums = [start; BLOCK];
        let mut at = index * BLOCK;
        for &weight in weights {
            let taps = samples.get(at..).and_then(<[u16]>::first_chunk::<BLOCK>);
            for (sum, &sample) in sums.iter_mut().zip(taps.into_iter().flatten()) {
                *sum = sum.wrapping_add(weight.wrapping_mul(u32::from(sample)));
            }
            at = at.saturating_add(stride);
        }
        *block = sums.map(|sum| (sum >> 16) as u16);
    }
    let first = blocks.len() * BLOCK;
    for (index, value) in rest.iter_mut().enumerate() {
        let samples = samples.get(first + index..).unwrap_or_default();
        let taps = samples.iter().step_by(stride.max(1));
        let sum = weights
            .iter()
            .zip(taps)
            .fold(start, |sum, (&weight, &sample)| {
                sum.wrapping_add(weight.wrapping_mul(u32::from(sample)))
            });
        *value = (sum >> 16) as u16;
    }
}

#[inline(always)]
pub(crate) fn halve(output: &mut [u16], [a, b, c, d, e]: [&[u16]; 5]) {
    let outer = a.iter().zip(e);
    let inner = b.iter().zip(c).zip(d);
    for (value, ((&a, &e), ((&b, &c), &d))) in output.iter_mut().zip(outer.zip(inner)) {
        let [a, b, c, d, e] = [a, b, c, d, e].map(u32::from);
        *value = ((a + e + (4 * (b + d)) + (6 * c) + 8) >> 4) as u16;
    }
}

#[inline(always)]
pub(crate) fn double_even(output: &mut [u16], [a, b, c]: [&[u16]; 3]) {
    for (value, ((&a, &b), &c)) in output.iter_mut().zip(a.iter().zip(b).zip(c)) {
        let [a, b, c] = [a, b, c].map(u32::from);
        *value = ((a + (6 * b) + c + 4) >> 3) as u16;
    }
}

#[inline(always)]
pub(crate) fn double_odd(output: &mut [u16], [a, b]: [&[u16]; 2]) {
    for (value, (&a, &b)) in output.iter_mut().zip(a.iter().zip(b)) {
        *value = ((u32::from(a) + u32::from(b) + 1) >> 1) as u16;
    }
}
