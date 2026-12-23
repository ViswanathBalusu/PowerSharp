//! The pairs of pixels of `blend.txt` and `operators.txt`, as `Pair` in `KernelFixtureWriter.Layers.cs` makes them.

use ps_dl::BlendMode;

/// The number of pairs of a mode.
pub const PAIRS: usize = 4096;

/// The modes in the order of their numbers.
pub const MODES: [BlendMode; 16] = [
    BlendMode::Normal,
    BlendMode::Multiply,
    BlendMode::Screen,
    BlendMode::Overlay,
    BlendMode::Darken,
    BlendMode::Lighten,
    BlendMode::ColorDodge,
    BlendMode::ColorBurn,
    BlendMode::HardLight,
    BlendMode::SoftLight,
    BlendMode::Difference,
    BlendMode::Exclusion,
    BlendMode::Hue,
    BlendMode::Saturation,
    BlendMode::Color,
    BlendMode::Luminosity,
];

/// SplitMix64.
pub struct Sequence(pub u64);

impl Sequence {
    pub fn below(&mut self, bound: u64) -> u64 {
        self.0 = self.0.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mut z = self.0;
        z = (z ^ (z >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        z = (z ^ (z >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        (z ^ (z >> 31)) % bound
    }

    fn alpha(&mut self) -> u8 {
        let edges = [0, 1, 2, 127, 128, 254, 255, 255];
        if self.below(3) == 0 {
            edges[self.below(8) as usize]
        } else {
            self.below(256) as u8
        }
    }

    fn channel(&mut self, alpha: u8) -> u8 {
        match self.below(6) {
            0 => 0,
            1 => alpha,
            _ => self.below(u64::from(alpha) + 1) as u8,
        }
    }

    fn pixel(&mut self) -> [u8; 4] {
        let alpha = self.alpha();
        [
            self.channel(alpha),
            self.channel(alpha),
            self.channel(alpha),
            alpha,
        ]
    }

    /// Two premultiplied pixels and the alpha under the second one, which is more than its own in a group.
    pub fn pair(&mut self, is_group: bool) -> ([u8; 4], [u8; 4], u8) {
        let first = self.pixel();
        let mut second = self.pixel();
        let full = second[3];
        if is_group && self.below(3) == 0 {
            second[3] = self.below(u64::from(full) + 1) as u8;
        }
        (first, second, full)
    }
}
