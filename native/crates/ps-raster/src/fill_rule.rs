//! Signed to 8-bit coverage (spec 25 section 6.3 steps 5 and 6, FR-RAS-042).

/// Which pixels are inside a path.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum FillRule {
    /// Those with a winding number other than 0.
    NonZero,
    /// Those with an odd winding number.
    EvenOdd,
}

/// The signed coverage of a pixel that the path covers once.
pub const FULL: u32 = 1 << 17;

impl FillRule {
    /// The 8-bit coverage of a pixel with the signed coverage `signed` / 131,072.
    #[must_use]
    pub fn coverage(self, signed: i32) -> u8 {
        let magnitude = signed.unsigned_abs();
        let folded = match self {
            Self::NonZero => magnitude.min(FULL),
            Self::EvenOdd => {
                let rest = magnitude % (2 * FULL);
                if rest <= FULL {
                    rest
                } else {
                    (2 * FULL) - rest
                }
            }
        };
        // Rounded to the nearest, halves up; the largest result is 255.
        ((folded * 255 + FULL / 2) >> 17) as u8
    }

    /// The coverage of a pixel whose centre has the winding number: 0 or 255.
    #[must_use]
    pub const fn coverage_at_centre(self, winding: i32) -> u8 {
        let is_inside = match self {
            Self::NonZero => winding != 0,
            Self::EvenOdd => winding & 1 != 0,
        };
        if is_inside { u8::MAX } else { 0 }
    }
}
