//! The color table of a gradient (FR-RAS-135, FR-RAS-136, T26.07.01), as the managed `GradientLut`.
//!
//! A table has 1,024 premultiplied colors for t = 0, 1/1023, ... 1. The stops are interpolated in `f32`, in the sRGB values or
//! in linear light, and with the colors multiplied by their alpha or not. Where two stops have the same offset the later one
//! holds from there on. Nothing is dithered (FR-RAS-139).

use ps_geom::budget::{Budget, BudgetError};
use ps_geom::buffer::Buffer;
use ps_geom::math::pow;

/// The number of colors.
pub const SIZE: usize = 1024;

/// The index of the last color.
pub const LAST_INDEX: u16 = 1023;

/// A color of a gradient.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Stop {
    /// Where it is, 0 to 1, not below the stop before it.
    pub offset: f32,
    /// Red, green, blue and straight alpha.
    pub color: [f32; 4],
}

/// How stops are interpolated.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Interpolation {
    /// In linear light and not in the sRGB values.
    pub linear: bool,
    /// With the colors multiplied by their alpha.
    pub premultiplied: bool,
}

/// The colors.
#[derive(Debug, Default)]
pub struct GradientTable {
    entries: Buffer<[u8; 4]>,
}

fn clamp_unit(value: f64) -> f64 {
    if value > 0.0 { value.min(1.0) } else { 0.0 }
}

/// sRGB to linear light, as the managed `SrgbTransfer.Decode`.
fn decode(value: f32) -> f32 {
    let value = clamp_unit(f64::from(value));
    let linear = if value <= 0.04045 {
        value / 12.92
    } else if value >= 1.0 {
        1.0
    } else {
        clamp_unit(pow((value + 0.055) / 1.055, 2.4))
    };
    linear as f32
}

/// Linear light to sRGB, as the managed `SrgbTransfer.Encode`.
fn encode(value: f32) -> f32 {
    let value = clamp_unit(f64::from(value));
    let encoded = if value <= 0.003_130_8 {
        12.92 * value
    } else if value >= 1.0 {
        1.0
    } else {
        clamp_unit((1.055 * pow(value, 1.0 / 2.4)) - 0.055)
    };
    encoded as f32
}

/// Halves up; the cast saturates.
fn quantize(value: f32) -> u8 {
    ((value * 255.0) + 0.5) as u8
}

/// Between 0 and a limit; NaN becomes 0.
fn clamp(value: f32, limit: f32) -> f32 {
    if value > 0.0 { value.min(limit) } else { 0.0 }
}

impl Interpolation {
    fn enter(self, [red, green, blue, alpha]: [f32; 4]) -> [f32; 4] {
        let [red, green, blue] = [red, green, blue].map(|value| {
            let value = if self.linear { decode(value) } else { value };
            if self.premultiplied {
                value * alpha
            } else {
                value
            }
        });
        [red, green, blue, alpha]
    }

    /// The premultiplied pixel of the color of a stop.
    #[must_use]
    pub fn pixel(self, color: [f32; 4]) -> [u8; 4] {
        self.leave(self.enter(color))
    }

    /// The premultiplied pixel of an interpolated color.
    fn leave(self, [red, green, blue, alpha]: [f32; 4]) -> [u8; 4] {
        if alpha.is_nan() || alpha <= 0.0 {
            return [0; 4];
        }
        let alpha = alpha.min(1.0);
        let [red, green, blue] = [red, green, blue].map(|value| {
            if self.premultiplied && !self.linear {
                // It is the premultiplied color already.
                return clamp(value, alpha);
            }
            let value = if self.premultiplied {
                value / alpha
            } else {
                value
            };
            let value = if self.linear { encode(value) } else { value };
            clamp(value, 1.0) * alpha
        });
        [red, green, blue, alpha].map(quantize)
    }
}

fn blend(from: &Stop, to: &Stop, fraction: f32) -> [f32; 4] {
    let rest = 1.0 - fraction;
    let [r0, g0, b0, a0] = from.color.map(|value| value * rest);
    let [r1, g1, b1, a1] = to.color.map(|value| value * fraction);
    [r0 + r1, g0 + g1, b0 + b1, a0 + a1]
}

/// The index of the color for a parameter: round(t x 1023), halves up.
#[must_use]
pub fn index_of(t: f32) -> u16 {
    if t >= 1.0 {
        LAST_INDEX
    } else if t > 0.0 {
        ((t * f32::from(LAST_INDEX)) + 0.5) as u16
    } else {
        0
    }
}

impl GradientTable {
    /// The colors of stops, of which there is at least one. The owner releases the table.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn new(
        stops: impl IntoIterator<Item = Stop>,
        interpolation: Interpolation,
        budget: &Budget,
    ) -> Result<Self, BudgetError> {
        let mut working = Buffer::new();
        let mut entries = Buffer::new();
        let result = stops
            .into_iter()
            .try_for_each(|stop| {
                let color = interpolation.enter(stop.color);
                working.push(budget, Stop { color, ..stop })
            })
            .and_then(|()| entries.fill(budget, SIZE, [0_u8; 4]));
        if result.is_ok() {
            write(&working, interpolation, &mut entries);
        }
        working.release(budget);
        // A buffer that did not grow has nothing to give back.
        result.map(|()| Self { entries })
    }

    /// The color at an index up to [`LAST_INDEX`].
    #[must_use]
    pub fn at(&self, index: u16) -> [u8; 4] {
        self.entries
            .get(usize::from(index))
            .copied()
            .unwrap_or_default()
    }

    /// The color for a parameter.
    #[must_use]
    pub fn color(&self, t: f32) -> [u8; 4] {
        self.at(index_of(t))
    }

    /// Every color.
    #[must_use]
    pub fn entries(&self) -> &[[u8; 4]] {
        &self.entries
    }

    /// Frees the memory.
    pub fn release(mut self, budget: &Budget) {
        self.entries.release(budget);
    }
}

fn write(stops: &[Stop], interpolation: Interpolation, entries: &mut [[u8; 4]]) {
    let Some((mut from, rest)) = stops.split_first() else {
        return;
    };
    let mut rest = rest.iter();
    let mut to = rest.next();
    let first = from.offset;
    for (index, entry) in (0..=LAST_INDEX).zip(entries) {
        let t = f32::from(index) / f32::from(LAST_INDEX);
        let color = if t < first {
            blend(from, from, 0.0)
        } else {
            // The parameter only grows, so a segment that it left never comes back.
            while let Some(stop) = to.filter(|stop| stop.offset <= t) {
                from = stop;
                to = rest.next();
            }
            match to {
                Some(to) => {
                    let fraction = (t - from.offset) / (to.offset - from.offset);
                    blend(from, to, fraction)
                }
                None => blend(from, from, 0.0),
            }
        };
        *entry = interpolation.leave(color);
    }
}
