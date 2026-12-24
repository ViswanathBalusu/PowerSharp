//! What every SIMD path has to do as the scalar one does (FR-NAT-151): random rows of every length up to 257 at every place, and
//! all values where there are few. Each test file runs these for its instruction sets.

#[cfg(target_arch = "x86_64")]
use ps_simd::detect;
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

/// Runs a kernel of a level and that of the reference on copies of a row and compares them. The row is longer than what the
/// kernel may write.
fn same<T: Copy + PartialEq + core::fmt::Debug>(
    level: Level,
    row: &[T],
    length: usize,
    what: &str,
    run: impl Fn(&Kernels, &mut [T]),
) {
    let [expected, actual] = [Level::Scalar, level].map(|level| {
        let kernels = Kernels::of(level).unwrap();
        let mut row = row.to_vec();
        run(kernels, &mut row[..length]);
        row
    });
    assert_eq!(actual, expected, "{level:?} {what}, length {length}");
    assert_eq!(
        actual[length..],
        row[length..],
        "{level:?} {what} beyond the row"
    );
}

/// Runs a test for SSE4.1 and for AVX2. A CPU without a level has no kernels for it, which the output of the test says.
#[cfg(target_arch = "x86_64")]
pub fn on_x86(test: fn(Level)) {
    for (level, bit) in [(Level::Sse41, detect::SSE41), (Level::Avx2, detect::AVX2)] {
        let is_there = detect::features() & bit != 0;
        assert_eq!(Kernels::of(level).is_some(), is_there, "{level:?}");
        if is_there {
            test(level);
        } else {
            println!("Not run: this CPU has no {level:?}.");
        }
    }
}

const LENGTHS: core::ops::RangeInclusive<usize> = 0..=257;

pub fn compositing(level: Level) {
    let mut random = Random(1);
    for length in LENGTHS {
        let row = random.pixels(length + 5);
        let colors = random.pixels(length);
        let coverages = random.bytes(length);
        let (color, coverage, opacity) = (random.pixel(), random.byte(), random.byte());
        same(level, &row, length, "color_over", |kernels, row| {
            (kernels.color_over)(row, color);
        });
        for coverage in [255, coverage] {
            same(level, &row, length, "colors_over", |kernels, row| {
                (kernels.colors_over)(row, &colors, coverage);
            });
        }
        for opacity in [255, opacity] {
            for coverage in [None, Some(&coverages[..])] {
                same(level, &row, length, "layer_over", |kernels, row| {
                    (kernels.layer_over)(row, &colors, opacity, coverage);
                });
            }
        }
    }
}

pub fn the_shortest_slice_ends_a_row(level: Level) {
    let mut random = Random(2);
    let row = random.pixels(40);
    let (colors, coverages) = (random.pixels(23), random.bytes(18));
    let alphas = random.bytes(21);
    same(level, &row, 40, "colors_over", |kernels, row| {
        (kernels.colors_over)(row, &colors, 200);
    });
    same(level, &row, 40, "layer_over", |kernels, row| {
        (kernels.layer_over)(row, &colors, 200, Some(&coverages));
    });
    same(level, &row, 40, "blend", |kernels, row| {
        (kernels.blend)(Separable::Screen, row, &alphas, &colors);
    });
    same(level, &[7_u8; 40], 40, "mask", |kernels, row| {
        (kernels.mask)(row, &coverages, 100);
    });
    same(level, &[7_u32; 40], 40, "add_weighted", |kernels, row| {
        (kernels.add_weighted)(row, &[9; 22], 100);
    });
}

pub fn every_product_of_two_bytes(level: Level) {
    let outer: Vec<u8> = (0..=255).collect();
    for coverage in 0..=255 {
        same(level, &[0; 256], 256, "mask", |kernels, row| {
            (kernels.mask)(row, &outer, coverage);
        });
    }
    let mut random = Random(3);
    for length in LENGTHS {
        let (row, outer) = (random.bytes(length + 5), random.bytes(length));
        let coverage = random.byte();
        same(level, &row, length, "mask", |kernels, row| {
            (kernels.mask)(row, &outer, coverage);
        });
    }
}

pub fn linear_gradients(level: Level) {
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
        same(level, &row, length, "linear", |kernels, row| {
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

pub fn sampling(level: Level) {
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
        same(level, &row, length, "bilinear", |kernels, row| {
            (kernels.bilinear)(&four, &weights, row);
        });
        same(level, &row, length, "bicubic", |kernels, row| {
            (kernels.bicubic)(&sixteen, &phases, row);
        });
    }
}

pub fn every_phase_at_the_extremes_of_the_texels(level: Level) {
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
            level,
            &vec![[0; 4]; phases.len()],
            phases.len(),
            "bicubic",
            |kernels, row| {
                (kernels.bicubic)(&texels, &phases, row);
            },
        );
    }
}

pub fn weighted_sums(level: Level) {
    let mut random = Random(6);
    for length in LENGTHS {
        let sums: Vec<u32> = (0..length + 5).map(|_| random.next() as u32).collect();
        let samples: Vec<u16> = (0..length).map(|_| random.next() as u16).collect();
        for weight in [0, 1, 65_535, 65_536, random.next() as u32] {
            same(level, &sums, length, "add_weighted", |kernels, sums| {
                (kernels.add_weighted)(sums, &samples, weight);
            });
        }
    }
}

pub fn means(level: Level) {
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
                    same(level, &output, pixels * lanes, "mean", |kernels, output| {
                        (kernels.mean)(&line, output, lanes, (left, right));
                    });
                }
            }
        }
    }
}

pub fn the_largest_boxes(level: Level) {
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
        same(level, &output, line.len(), "mean", |kernels, output| {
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

pub fn blending(level: Level) {
    let mut random = Random(8);
    for mode in MODES {
        for length in LENGTHS {
            let row = random.pixels(length + 3);
            let (alphas, colors) = (random.bytes(length), random.pixels(length));
            same(level, &row, length, "blend", |kernels, row| {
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
        same(level, &row, row.len(), "blend", |kernels, row| {
            (kernels.blend)(mode, row, &alphas, &colors);
        });
    }
}

/// Rows of every length around the largest vector that start at every place within one. What lies before and after a row stays.
pub fn every_place_and_length(level: Level) {
    const PLACES: usize = 33;
    const LONGEST: usize = 70;
    let mut random = Random(9);
    let table: [Pixel; TABLE_SIZE] = core::array::from_fn(|index| (index as u32).to_le_bytes());
    let pixels = random.pixels(PLACES + LONGEST + 9);
    let colors = random.pixels(PLACES + LONGEST);
    let bytes = random.bytes(PLACES + LONGEST + 9);
    let masks = random.bytes(PLACES + LONGEST);
    let sums: Vec<u32> = (0..PLACES + LONGEST + 9)
        .map(|_| random.next() as u32)
        .collect();
    let samples: Vec<u16> = (0..PLACES + LONGEST)
        .map(|_| random.next() as u16)
        .collect();
    for place in 0..PLACES {
        for length in 0..=LONGEST {
            let range = place..place + length;
            let (colors, masks) = (&colors[range.clone()], &masks[range.clone()]);
            let within = |what: &str, run: &dyn Fn(&Kernels, &mut [Pixel])| {
                same_within(level, &pixels, range.clone(), what, run);
            };
            within("color_over", &|kernels, row| {
                (kernels.color_over)(row, [90, 20, 0, 100]);
            });
            within("colors_over", &|kernels, row| {
                (kernels.colors_over)(row, colors, 77);
            });
            within("layer_over", &|kernels, row| {
                (kernels.layer_over)(row, colors, 200, Some(masks));
            });
            within("blend", &|kernels, row| {
                (kernels.blend)(Separable::SoftLight, row, masks, colors);
            });
            within("linear", &|kernels, row| {
                let row_of = LinearRow {
                    from_device: [0.01, 0.0, 0.0, 0.01, 0.0, 0.0],
                    start: [0.1, 0.0],
                    axis: [0.7, 0.1],
                    length_squared: 0.5,
                    extend: Extend::Reflect,
                    table: &table,
                    x: place as i32,
                    y: 3,
                };
                (kernels.linear)(&row_of, row);
            });
            same_within(level, &bytes, range.clone(), "mask", &|kernels, row| {
                (kernels.mask)(row, masks, 200);
            });
            let samples = &samples[range.clone()];
            same_within(level, &sums, range, "add_weighted", &|kernels, row| {
                (kernels.add_weighted)(row, samples, 40_000);
            });
        }
    }
}

/// As [`same`], for a part of a row.
fn same_within<T: Copy + PartialEq + core::fmt::Debug>(
    level: Level,
    row: &[T],
    range: core::ops::Range<usize>,
    what: &str,
    run: &dyn Fn(&Kernels, &mut [T]),
) {
    let [expected, actual] = [Level::Scalar, level].map(|level| {
        let mut row = row.to_vec();
        run(Kernels::of(level).unwrap(), &mut row[range.clone()]);
        row
    });
    assert_eq!(actual, expected, "{level:?} {what} at {range:?}");
    assert_eq!(actual[..range.start], row[..range.start], "{what} before");
    assert_eq!(actual[range.end..], row[range.end..], "{what} after");
}
