//! What a gradient does outside its stops (spec 25 section 6.5), as the managed `ExtendMapping`.

/// The mode.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Extend {
    /// The color of the nearest end.
    Pad,
    /// The stops again.
    Repeat,
    /// The stops in the opposite order, then again.
    Reflect,
}

impl Extend {
    /// The place among the stops, 0 to 1. An infinite parameter goes to its end, and NaN to 0.
    #[must_use]
    pub fn map(self, t: f32) -> f32 {
        if (0.0..=1.0).contains(&t) {
            return t;
        }
        match self {
            Self::Repeat if t.is_finite() => t - t.floor(),
            Self::Reflect if t.is_finite() => {
                let folded = t - (2.0 * (t * 0.5).floor());
                if folded <= 1.0 { folded } else { 2.0 - folded }
            }
            _ if t > 0.0 => 1.0,
            _ => 0.0,
        }
    }
}
