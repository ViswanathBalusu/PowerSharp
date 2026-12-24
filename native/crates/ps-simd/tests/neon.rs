//! Every NEON kernel gives the bytes of the scalar one (T26.11.04, FR-NAT-151): random rows of every length up to 257, and all
//! values where there are few.
#![cfg(all(target_arch = "aarch64", target_endian = "little"))]
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]

use ps_simd::kernels::{Extend, LinearRow, Pixel, Separable, TABLE_SIZE};
use ps_simd::{Kernels, Level};

/// `xorshift64*`.
struct Random(u64);

impl Random {
    fn next(&mut self) -> u64 {
        self.0 ^= self.0 >> 12;
        self.0 ^= self.0 << 25;
        self.0 ^= self.0 >> 27;
        self.0.wrapping_mul(0x2545_F491_4F6C_DD1D)
    }

    fn below(&mut self, limit: u64) -> u64 {
        (self.next() >> 32) % limit
    }

    /// A byte, often one of the ends.
    fn byte(&mut self) -> u8 {
        match self.below(6) {
            0 => 0,
            1 => 255,
            _ => self.below(256) as u8,
        }
    }

    fn bytes(&mut self, count: usize) -> Vec<u8> {
        (0..count).map(|_| self.byte()).collect()
    }

    /// A pixel, mostly a premultiplied one.
    fn pixel(&mut self) -> Pixel {
        let alpha = self.byte();
        if self.below(8) == 0 {
            return [self.byte(), self.byte(), self.byte(), alpha];
        }
        let mut channel = || self.below(u64::from(alpha) + 1) as u8;
        [channel(), channel(), channel(), alpha]
    }

    fn pixels(&mut self, count: usize) -> Vec<Pixel> {
        (0..count).map(|_| self.pixel()).collect()
    }

    fn float(&mut self, reach: f32) -> f32 {
        ((self.below(1 << 24) as f32 / (1 << 23) as f32) - 1.0) * reach
    }
}

fn tables() -> [&'static Kernels; 2] {
    [Level::Scalar, Level::Neon].map(|level| Kernels::of(level).unwrap())
}

/// Runs a kernel of both tables on copies of a row and compares them. The row is longer than what the kernel may write.
fn same<T: Copy + PartialEq + core::fmt::Debug>(
    row: &[T],
    length: usize,
    what: &str,
    run: impl Fn(&Kernels, &mut [T]),
) {
    let [expected, actual] = tables().map(|kernels| {
        let mut row = row.to_vec();
        run(kernels, &mut row[..length]);
        row
    });
    assert_eq!(actual, expected, "{what}, length {length}");
    assert_eq!(actual[length..], row[length..], "{what} beyond the row");
}

const LENGTHS: core::ops::RangeInclusive<usize> = 0..=257;

#[test]
fn compositing() {
    let mut random = Random(1);
    for length in LENGTHS {
        let row = random.pixels(length + 5);
        let colors = random.pixels(length);
        let coverages = random.bytes(length);
        let (color, coverage, opacity) = (random.pixel(), random.byte(), random.byte());
        same(&row, length, "color_over", |kernels, row| {
            (kernels.color_over)(row, color);
        });
        for coverage in [255, coverage] {
            same(&row, length, "colors_over", |kernels, row| {
                (kernels.colors_over)(row, &colors, coverage);
            });
        }
        for opacity in [255, opacity] {
            for coverage in [None, Some(&coverages[..])] {
                same(&row, length, "layer_over", |kernels, row| {
                    (kernels.layer_over)(row, &colors, opacity, coverage);
                });
            }
        }
    }
}

#[test]
fn the_shortest_slice_ends_a_row() {
    let mut random = Random(2);
    let row = random.pixels(40);
    let (colors, coverages) = (random.pixels(23), random.bytes(18));
    let alphas = random.bytes(21);
    same(&row, 40, "colors_over", |kernels, row| {
        (kernels.colors_over)(row, &colors, 200);
    });
    same(&row, 40, "layer_over", |kernels, row| {
        (kernels.layer_over)(row, &colors, 200, Some(&coverages));
    });
    same(&row, 40, "blend", |kernels, row| {
        (kernels.blend)(Separable::Screen, row, &alphas, &colors);
    });
    same(&[7_u8; 40], 40, "mask", |kernels, row| {
        (kernels.mask)(row, &coverages, 100);
    });
    same(&[7_u32; 40], 40, "add_weighted", |kernels, row| {
        (kernels.add_weighted)(row, &[9; 22], 100);
    });
}

#[test]
fn every_product_of_two_bytes() {
    let outer: Vec<u8> = (0..=255).collect();
    for coverage in 0..=255 {
        same(&[0; 256], 256, "mask", |kernels, row| {
            (kernels.mask)(row, &outer, coverage);
        });
    }
    let mut random = Random(3);
    for length in LENGTHS {
        let (row, outer) = (random.bytes(length + 5), random.bytes(length));
        let coverage = random.byte();
        same(&row, length, "mask", |kernels, row| {
            (kernels.mask)(row, &outer, coverage);
        });
    }
}

#[test]
fn linear_gradients() {
    let mut random = Random(4);
    let table: [Pixel; TABLE_SIZE] = core::array::from_fn(|index| (index as u32).to_le_bytes());
    let row = [[9; 4]; 262];
    let check = |values: [f32; 11], extend, x, length| {
        let [
            m11,
            m12,
            m21,
            m22,
            dx,
            dy,
            start_x,
            start_y,
            axis_x,
            axis_y,
            length_squared,
        ] = values;
        let gradient = LinearRow {
            from_device: [m11, m12, m21, m22, dx, dy],
            start: [start_x, start_y],
            axis: [axis_x, axis_y],
            length_squared,
            extend,
            table: &table,
            x,
            y: 77 - x,
        };
        same(&row, length, "linear", |kernels, row| {
            (kernels.linear)(&gradient, row);
        });
    };
    for extend in [Extend::Pad, Extend::Repeat, Extend::Reflect] {
        for length in LENGTHS {
            for reach in [0.01, 1.0, 50.0, 1e4] {
                let mut values = [0.0; 11].map(|_: f32| random.float(reach));
                values[10] = values[10].abs() + 0.001;
                let x = random.below(4000) as i32 - 100;
                check(values, extend, x, length);
            }
        }
        // Parameters that are exact, on the ends, tiny, huge, infinite and no numbers.
        let ramp = |offset: f32, step: f32, length: f32| {
            [step, 0.0, 0.0, 0.0, offset, 0.0, 0.0, 0.0, 1.0, 0.0, length]
        };
        for (offset, step, length) in [
            (-4.5, 1.0, 1.0),
            (-4.5, 0.25, 1.0),
            (0.0, 1.0, 1023.0),
            (-1e-9, 0.0, 1.0),
            (-4.0, 1.0, 1e-40),
            (1e30, 1e36, 1e-6),
            (f32::MAX, f32::MAX, 1.0),
            (f32::NEG_INFINITY, 0.0, 1.0),
            (f32::NAN, 0.0, 1.0),
            (0.0, 0.0, 0.0),
        ] {
            check(ramp(offset, step, length), extend, 0, 257);
        }
    }
}

#[test]
fn sampling() {
    let mut random = Random(5);
    for length in LENGTHS {
        let row = random.pixels(length + 3);
        let four: Vec<[Pixel; 4]> = (0..length)
            .map(|_| [(); 4].map(|()| random.pixel()))
            .collect();
        let sixteen: Vec<[Pixel; 16]> = (0..length)
            .map(|_| [(); 16].map(|()| random.pixel()))
            .collect();
        let weights: Vec<_> = (0..length)
            .map(|_| [(); 2].map(|()| random.below(257) as u16))
            .collect();
        let phases: Vec<_> = (0..length)
            .map(|_| [random.byte(), random.byte()])
            .collect();
        same(&row, length, "bilinear", |kernels, row| {
            (kernels.bilinear)(&four, &weights, row);
        });
        same(&row, length, "bicubic", |kernels, row| {
            (kernels.bicubic)(&sixteen, &phases, row);
        });
    }
}

#[test]
fn every_phase_at_the_extremes_of_the_texels() {
    // The largest and the smallest sums that the weights can give.
    let texels = [0b0110_1001_1001_0110_u16, 0b1001_0110_0110_1001, 0, 0xFFFF].map(|bits| {
        core::array::from_fn(|index| {
            let value = if bits >> index & 1 == 1 { 255 } else { 0 };
            [value, 255 - value, 128, value]
        })
    });
    let phases: Vec<_> = (0..=255)
        .flat_map(|x| (0..=255).map(move |y| [x, y]))
        .collect();
    for texels in texels {
        let texels: Vec<[Pixel; 16]> = vec![texels; phases.len()];
        same(
            &vec![[0; 4]; phases.len()],
            phases.len(),
            "bicubic",
            |kernels, row| {
                (kernels.bicubic)(&texels, &phases, row);
            },
        );
    }
}

#[test]
fn weighted_sums() {
    let mut random = Random(6);
    for length in LENGTHS {
        let sums: Vec<u32> = (0..length + 5).map(|_| random.next() as u32).collect();
        let samples: Vec<u16> = (0..length).map(|_| random.next() as u16).collect();
        for weight in [0, 1, 65_535, 65_536, random.next() as u32] {
            same(&sums, length, "add_weighted", |kernels, sums| {
                (kernels.add_weighted)(sums, &samples, weight);
            });
        }
    }
}

#[test]
fn means() {
    let mut random = Random(7);
    for lanes in [1, 3, 4, 16, 64] {
        for (left, right) in [
            (0, 0),
            (1, 0),
            (0, 1),
            (2, 1),
            (7, 7),
            (8, 7),
            (40, 41),
            (300, 3),
        ] {
            for pixels in [0, 1, 2, 9, 50] {
                // White makes the largest sums.
                for is_white in [false, true] {
                    let line: Vec<u16> = (0..pixels * lanes)
                        .map(|_| {
                            if is_white {
                                65_535
                            } else {
                                random.next() as u16
                            }
                        })
                        .collect();
                    let output = vec![3; pixels * lanes + 7];
                    same(&output, pixels * lanes, "mean", |kernels, output| {
                        (kernels.mean)(&line, output, lanes, (left, right));
                    });
                }
            }
        }
    }
}

#[test]
fn the_largest_boxes() {
    // From 2^15 samples on the sums need more than 31 bits.
    let line: Vec<u16> = (0..70_000_u32 * 4)
        .map(|index| {
            if index < 200_000 {
                65_535
            } else {
                index as u16
            }
        })
        .collect();
    let output = vec![0; line.len()];
    for size in [16_384_usize, 32_766, 32_767, 32_768, 32_769, 60_000] {
        same(&output, line.len(), "mean", |kernels, output| {
            (kernels.mean)(&line, output, 4, (size / 2, size - 1 - (size / 2)));
        });
    }
}

const MODES: [Separable; 12] = [
    Separable::Normal,
    Separable::Multiply,
    Separable::Screen,
    Separable::Overlay,
    Separable::Darken,
    Separable::Lighten,
    Separable::ColorDodge,
    Separable::ColorBurn,
    Separable::HardLight,
    Separable::SoftLight,
    Separable::Difference,
    Separable::Exclusion,
];

#[test]
fn blending() {
    let mut random = Random(8);
    for mode in MODES {
        for length in LENGTHS {
            let row = random.pixels(length + 3);
            let (alphas, colors) = (random.bytes(length), random.pixels(length));
            same(&row, length, "blend", |kernels, row| {
                (kernels.blend)(mode, row, &alphas, &colors);
            });
        }
        // Every pair of a source and a backdrop, opaque.
        let row: Vec<Pixel> = (0..=65_535_u32)
            .map(|pair| [(pair >> 8) as u8, pair as u8, 128, 255])
            .collect();
        let colors: Vec<Pixel> = (0..=65_535_u32)
            .map(|pair| [pair as u8, (pair >> 8) as u8, pair as u8, 255])
            .collect();
        let alphas = vec![255; row.len()];
        same(&row, row.len(), "blend", |kernels, row| {
            (kernels.blend)(mode, row, &alphas, &colors);
        });
    }
}
