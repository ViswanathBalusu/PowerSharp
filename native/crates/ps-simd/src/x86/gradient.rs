//! Linear gradients: as many parameters at a time as a register holds, with the operations of the scalar kernel in its order.

/// The kernel for the instruction set of the module that uses this.
macro_rules! gradient_kernels {
    ($feature:literal) => {
        use super::*;
        use crate::kernels::{Extend, LinearRow, Pixel};
        use crate::scalar;

        /// The place among the stops, 0 to 1.
        #[inline]
        #[target_feature(enable = $feature)]
        fn extend(mode: Extend, t: Floats) -> Floats {
            let (zero, one) = (splat_f32(0.0), splat_f32(1.0));
            // A comparison with NaN is false.
            let is_inside = and_f32(is_at_most(zero, t), is_at_most(t, one));
            // The end that is nearer; 0 for NaN.
            let end = select(is_less(zero, t), one, zero);
            let folded = match mode {
                Extend::Pad => return select(is_inside, t, end),
                Extend::Repeat => sub_f32(t, floor_f32(t)),
                Extend::Reflect => {
                    let two = splat_f32(2.0);
                    let periods = floor_f32(multiply_f32(t, splat_f32(0.5)));
                    let folded = sub_f32(t, multiply_f32(two, periods));
                    select(is_at_most(folded, one), folded, sub_f32(two, folded))
                }
            };
            let size = and_not_f32(splat_f32(-0.0), t);
            let is_finite = is_less(size, splat_f32(f32::INFINITY));
            select(is_inside, t, select(is_finite, folded, end))
        }

        #[target_feature(enable = $feature)]
        pub(super) fn linear(row: &LinearRow<'_>, pixels: &mut [Pixel]) {
            let [m11, m12, m21, m22, dx, dy] = row.from_device;
            let half = splat_f32(0.5);
            let y = row.y as f32 + 0.5;
            let (y_m21, y_m22) = (splat_f32(y * m21), splat_f32(y * m22));
            let ([start_x, start_y], [axis_x, axis_y]) = (row.start, row.axis);
            let (start_x, start_y) = (splat_f32(start_x), splat_f32(start_y));
            let (axis_x, axis_y) = (splat_f32(axis_x), splat_f32(axis_y));
            let (m11, m12) = (splat_f32(m11), splat_f32(m12));
            let (dx, dy) = (splat_f32(dx), splat_f32(dy));
            let length = splat_f32(row.length_squared);
            let last = splat_f32(1023.0);
            let steps = load_u32(&core::array::from_fn(|index| index as u32));
            let (chunks, tail) = pixels.as_chunks_mut::<LANES>();
            let mut first = row.x;
            for chunk in chunks {
                let x = add_f32(to_f32(add_u32(splat_u32(first), steps)), half);
                let point_x = add_f32(add_f32(dx, multiply_f32(x, m11)), y_m21);
                let point_y = add_f32(add_f32(dy, multiply_f32(x, m12)), y_m22);
                let along = add_f32(
                    multiply_f32(sub_f32(point_x, start_x), axis_x),
                    multiply_f32(sub_f32(point_y, start_y), axis_y),
                );
                let t = extend(row.extend, divide_f32(along, length));
                let mut indices = [0; LANES];
                store_u32(
                    &mut indices,
                    truncate_f32(add_f32(multiply_f32(t, last), half)),
                );
                for (pixel, index) in chunk.iter_mut().zip(indices) {
                    // The parameter is 0 to 1, so the index is in the table.
                    *pixel = row.table.get(index as usize).copied().unwrap_or_default();
                }
                first = first.wrapping_add(LANES as i32);
            }
            (scalar::KERNELS.linear)(&LinearRow { x: first, ..*row }, tail);
        }
    };
}
