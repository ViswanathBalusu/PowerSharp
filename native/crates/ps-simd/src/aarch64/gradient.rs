//! Linear gradients: four parameters at a time, with the operations of the scalar kernel in its order.

use core::arch::aarch64::*;

use super::{load_u32x4, store_u32x4};
use crate::kernels::{Extend, LinearRow, Pixel};
use crate::scalar;

/// The place among the stops, 0 to 1.
#[inline]
#[target_feature(enable = "neon")]
fn extend(mode: Extend, t: float32x4_t) -> float32x4_t {
    let (zero, one) = (vdupq_n_f32(0.0), vdupq_n_f32(1.0));
    let is_inside = vandq_u32(vcgeq_f32(t, zero), vcleq_f32(t, one));
    // The end that is nearer; 0 for NaN.
    let end = vbslq_f32(vcgtq_f32(t, zero), one, zero);
    let folded = match mode {
        Extend::Pad => return vbslq_f32(is_inside, t, end),
        Extend::Repeat => vsubq_f32(t, vrndmq_f32(t)),
        Extend::Reflect => {
            let two = vdupq_n_f32(2.0);
            let periods = vrndmq_f32(vmulq_f32(t, vdupq_n_f32(0.5)));
            let folded = vsubq_f32(t, vmulq_f32(two, periods));
            vbslq_f32(vcleq_f32(folded, one), folded, vsubq_f32(two, folded))
        }
    };
    let is_finite = vcltq_f32(vabsq_f32(t), vdupq_n_f32(f32::INFINITY));
    vbslq_f32(is_inside, t, vbslq_f32(is_finite, folded, end))
}

#[target_feature(enable = "neon")]
pub(super) fn linear(row: &LinearRow<'_>, pixels: &mut [Pixel]) {
    let [m11, m12, m21, m22, dx, dy] = row.from_device;
    let half = vdupq_n_f32(0.5);
    let y = row.y as f32 + 0.5;
    let (y_m21, y_m22) = (vdupq_n_f32(y * m21), vdupq_n_f32(y * m22));
    let ([start_x, start_y], [axis_x, axis_y]) = (
        row.start.map(|v| vdupq_n_f32(v)),
        row.axis.map(|v| vdupq_n_f32(v)),
    );
    let (dx, dy) = (vdupq_n_f32(dx), vdupq_n_f32(dy));
    let length = vdupq_n_f32(row.length_squared);
    let last = vdupq_n_f32(1023.0);
    let steps = vreinterpretq_s32_u32(load_u32x4(&[0, 1, 2, 3]));
    let (chunks, tail) = pixels.as_chunks_mut::<4>();
    let mut first = row.x;
    for chunk in chunks {
        let x = vaddq_f32(vcvtq_f32_s32(vaddq_s32(vdupq_n_s32(first), steps)), half);
        let point_x = vaddq_f32(vaddq_f32(dx, vmulq_n_f32(x, m11)), y_m21);
        let point_y = vaddq_f32(vaddq_f32(dy, vmulq_n_f32(x, m12)), y_m22);
        let along = vaddq_f32(
            vmulq_f32(vsubq_f32(point_x, start_x), axis_x),
            vmulq_f32(vsubq_f32(point_y, start_y), axis_y),
        );
        let t = extend(row.extend, vdivq_f32(along, length));
        let mut indices = [0; 4];
        store_u32x4(
            &mut indices,
            vcvtq_u32_f32(vaddq_f32(vmulq_f32(t, last), half)),
        );
        for (pixel, index) in chunk.iter_mut().zip(indices) {
            // The parameter is at most 1, so the index is in the table.
            *pixel = row.table.get(index as usize).copied().unwrap_or_default();
        }
        first = first.wrapping_add(4);
    }
    (scalar::KERNELS.linear)(&LinearRow { x: first, ..*row }, tail);
}
