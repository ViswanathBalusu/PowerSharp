//! The 24.8 fixed-point format of the coverage steps (spec 25 section 6.3 step 1, FR-RAS-041).

/// The number of fractional bits.
pub const FRACTION_BITS: u32 = 8;

/// One pixel.
pub const ONE: i64 = 1 << FRACTION_BITS;

/// The largest device coordinate, 2^23 pixels (FR-RAS-044); what lies beyond is clipped before the conversion.
pub const MAX_COORDINATE: f64 = 8_388_608.0;

/// Converts a coordinate in pixels: value * 256 rounded to the nearest integer, halves to even, saturated to the range of
/// `i32`. NaN gives 0, but the callers have refused it before.
#[must_use]
pub fn to_fixed(value: f64) -> i32 {
    // Exact, and so are the floor and the difference to it.
    let scaled = value * 256.0;
    let floor = scaled.floor();
    let rest = scaled - floor;
    let half_of_floor = floor * 0.5;
    let floor_is_odd = half_of_floor.floor() != half_of_floor;
    if rest > 0.5 || (rest == 0.5 && floor_is_odd) {
        (floor + 1.0) as i32
    } else {
        floor as i32
    }
}

/// The pixel that a fixed-point coordinate lies in.
#[must_use]
pub const fn cell_of(fixed: i64) -> i64 {
    fixed >> FRACTION_BITS
}
