//! The rounded division by 255 that every 8-bit product uses (spec 25 section 6.4, FR-RAS-046).

/// `x` / 255 rounded to the nearest integer, exact for the products of two bytes, 0 to 65,025.
#[must_use]
pub const fn div255(x: u32) -> u32 {
    let y = x + 128;
    (y + (y >> 8)) >> 8
}

/// The product of two values in 1/255.
#[must_use]
pub const fn multiply(a: u8, b: u8) -> u8 {
    div255(a as u32 * b as u32) as u8
}
