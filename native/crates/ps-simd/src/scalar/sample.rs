//! The means of texels: bilinear with 8-bit weights, as the managed `Samplers.Bilinear`, and Catmull-Rom with 14-bit weights, as
//! the managed `BicubicSampler` (FR-RAS-172).

use crate::kernels::Pixel;

/// 1 as a weight.
const ONE: i64 = 1 << 14;
/// The bits that a sum over a row loses, so that the sum over the columns fits `i32`.
pub(crate) const ROW_SHIFT: i32 = 7;
pub(crate) const COLUMN_SHIFT: i32 = 14 + 14 - ROW_SHIFT;

/// The weights of four texels for a place that is `phase` / 256 after the second. They add up to [`ONE`]: the largest, the
/// first one of several, takes the rounding error.
const fn weights(phase: i64) -> [i16; 4] {
    let t = phase;
    let t2 = t * t;
    let t3 = t2 * t;
    // Each numerator is the weight times 2 x 256^3, exactly, and 2^14 / (2 x 256^3) is 1 / 2,048.
    let first = (-t3 + (2 * 256 * t2) - (65_536 * t) + 1024) >> 11;
    let mut second = ((3 * t3) - (5 * 256 * t2) + (2 * 16_777_216) + 1024) >> 11;
    let mut third = ((-3 * t3) + (4 * 256 * t2) + (65_536 * t) + 1024) >> 11;
    let fourth = (t3 - (256 * t2) + 1024) >> 11;
    let error = ONE - (first + second + third + fourth);
    // The outer weights are never above 0.
    if third > second {
        third += error;
    } else {
        second += error;
    }
    [first as i16, second as i16, third as i16, fourth as i16]
}

/// The weights of each phase.
pub static BICUBIC_WEIGHTS: [[i16; 4]; 256] = {
    let mut table = [[0; 4]; 256];
    let mut rest: &mut [[i16; 4]] = &mut table;
    let mut phase = 0;
    while let Some((entry, after)) = rest.split_first_mut() {
        *entry = weights(phase);
        phase += 1;
        rest = after;
    }
    table
};

/// The weights of a phase.
pub(crate) fn weights_of(phase: u8) -> [i16; 4] {
    BICUBIC_WEIGHTS
        .get(usize::from(phase))
        .copied()
        .unwrap_or_default()
}

/// The mean of four texels (top left, top right, bottom left, bottom right) with weights of the right and the bottom ones in
/// 1/256, 0 to 256.
#[must_use]
pub fn bilinear_pixel(
    [top_left, top_right, low_left, low_right]: [Pixel; 4],
    [fx, fy]: [u16; 2],
) -> Pixel {
    let (fx, fy) = (u32::from(fx), u32::from(fy));
    let across = |left: Pixel, right: Pixel| {
        let [r, g, b, a] = left.map(|value| u32::from(value) * (256 - fx));
        let [r1, g1, b1, a1] = right.map(|value| u32::from(value) * fx);
        [r + r1, g + g1, b + b1, a + a1]
    };
    let [r, g, b, a] = across(top_left, top_right).map(|value| value * (256 - fy));
    let [r1, g1, b1, a1] = across(low_left, low_right).map(|value| value * fy);
    // A mean of bytes is a byte.
    [r + r1, g + g1, b + b1, a + a1].map(|sum| ((sum + 32_768) >> 16) as u8)
}

pub(super) fn bilinear(texels: &[[Pixel; 4]], weights: &[[u16; 2]], pixels: &mut [Pixel]) {
    for ((pixel, &texels), &weights) in pixels.iter_mut().zip(texels).zip(weights) {
        *pixel = bilinear_pixel(texels, weights);
    }
}

/// The color at a phase among four rows of four texels.
#[must_use]
pub fn bicubic_pixel(texels: &[Pixel; 16], [phase_x, phase_y]: [u8; 2]) -> Pixel {
    let (weights_x, weights_y) = (weights_of(phase_x), weights_of(phase_y));
    let mut sums = [0_i32; 4];
    let (rows, _) = texels.as_chunks::<4>();
    for (weight_y, row) in weights_y.into_iter().zip(rows) {
        let mut across = [0_i32; 4];
        for (weight_x, texel) in weights_x.into_iter().zip(row) {
            for (sum, &value) in across.iter_mut().zip(texel) {
                *sum += i32::from(value) * i32::from(weight_x);
            }
        }
        for (sum, across) in sums.iter_mut().zip(across) {
            *sum += ((across + (1 << (ROW_SHIFT - 1))) >> ROW_SHIFT) * i32::from(weight_y);
        }
    }
    let [red, green, blue, alpha] =
        sums.map(|sum| (sum + (1 << (COLUMN_SHIFT - 1))) >> COLUMN_SHIFT);
    let alpha = alpha.clamp(0, 255);
    [red, green, blue, alpha].map(|value| value.clamp(0, alpha) as u8)
}

pub(super) fn bicubic(texels: &[[Pixel; 16]], phases: &[[u8; 2]], pixels: &mut [Pixel]) {
    for ((pixel, texels), &phases) in pixels.iter_mut().zip(texels).zip(phases) {
        *pixel = bicubic_pixel(texels, phases);
    }
}
