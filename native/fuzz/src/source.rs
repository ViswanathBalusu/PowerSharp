//! The choices of a generator, read from the bytes of an input. An input that is too short is followed by zeros, so every input
//! means something and a shorter one means something simpler.

/// Reads choices from an input.
#[derive(Debug)]
pub struct Source<'a> {
    bytes: &'a [u8],
}

impl<'a> Source<'a> {
    /// The choices of an input.
    #[must_use]
    pub const fn new(bytes: &'a [u8]) -> Self {
        Self { bytes }
    }

    /// The next byte.
    pub fn byte(&mut self) -> u8 {
        self.bytes.split_off_first().copied().unwrap_or(0)
    }

    /// Whether to do something; not when the input is at its end.
    pub fn flag(&mut self) -> bool {
        self.byte() & 1 != 0
    }

    /// A number below a limit of 1 to 256.
    pub fn below(&mut self, limit: usize) -> usize {
        usize::from(self.byte()) % limit.max(1)
    }

    /// The next four bytes.
    pub fn word(&mut self) -> u32 {
        u32::from_le_bytes([self.byte(), self.byte(), self.byte(), self.byte()])
    }

    /// A number from 0 to 1, with both ends.
    pub fn unit(&mut self) -> f32 {
        f32::from(self.byte()) / 255.0
    }

    /// Any number: mostly one of [`Source::number`], sometimes one that is not finite or a negative zero.
    pub fn any_number(&mut self) -> f32 {
        match self.below(16) {
            12 => f32::NAN,
            13 => f32::INFINITY,
            14 => f32::NEG_INFINITY,
            15 => f32::from_bits(self.word()),
            _ => self.number(),
        }
    }

    /// The size that a caller gives a struct: mostly the right one, else a larger, a smaller or any one.
    pub fn struct_size(&mut self, right: usize) -> u32 {
        let right = right as u32;
        match self.below(8) {
            0..=4 => right,
            5 => right + 1 + u32::from(self.byte()),
            6 => u32::from(self.byte()) % right,
            _ => self.word(),
        }
    }

    /// A finite number: mostly one on or near the page, sometimes any at all.
    pub fn number(&mut self) -> f32 {
        let kind = self.byte();
        match kind {
            0..=175 => f32::from(self.byte()) + (f32::from(kind % 16) / 16.0),
            176..=207 => (f32::from(self.byte()) - 128.0) / 16.0,
            208..=231 => (f32::from(self.byte()) - 128.0) * 37.0,
            232..=239 => (f32::from(self.byte()) - 128.0) * 1e5,
            240..=247 => (f32::from(self.byte()) - 128.0) * 1e-5,
            _ => {
                let value = f32::from_bits(self.word());
                if value.is_finite() { value } else { 0.0 }
            }
        }
    }

    /// A finite number of at least 0.
    pub fn length(&mut self) -> f32 {
        self.number().abs()
    }

    /// A finite number greater than 0.
    pub fn positive(&mut self) -> f32 {
        let value = self.length();
        if value > 0.0 { value } else { 1.0 }
    }

    /// A finite number other than 0.
    pub fn factor(&mut self) -> f32 {
        let value = self.number() / 64.0;
        if value == 0.0 { -1.0 } else { value }
    }

    /// A transform: mostly none, else a scale, a rotation or six numbers.
    pub fn matrix(&mut self) -> [f32; 6] {
        match self.below(8) {
            0..=2 => [1.0, 0.0, 0.0, 1.0, 0.0, 0.0],
            3 => [1.0, 0.0, 0.0, 1.0, self.number(), self.number()],
            4 => {
                let (x, y) = (self.factor(), self.factor());
                [x, 0.0, 0.0, y, self.number(), self.number()]
            }
            5 | 6 => {
                let (sin, cos) = (self.unit() * core::f32::consts::TAU).sin_cos();
                [cos, sin, -sin, cos, self.number(), self.number()]
            }
            _ => core::array::from_fn(|_| self.number()),
        }
    }
}
