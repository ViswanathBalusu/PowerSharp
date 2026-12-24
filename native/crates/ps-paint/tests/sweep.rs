//! Sweep gradients (T26.19.01, FR-RAS-141): `sweep.txt` has the gradients of the conformance scenes, and others with the center on
//! that of a pixel, equal angles, a start above the end and transforms, as the managed rasterizer and the reference evaluator color
//! them.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

mod support;

use ps_paint::extend::Extend;
use ps_paint::space::PaintSpace;
use ps_paint::sweep::{SweepGradient, SweepShader};
use ps_raster::simd::Kernels;
use ps_raster::{Budget, Shader};
use support::{
    cases, extend, fixture, floats, interpolation, matrix, ruler, shade, stops, sum_pixels, table,
};

const SIDE: usize = 100;

/// SplitMix64, as the writer of the file.
struct Sequence(u64);

impl Sequence {
    fn below(&mut self, bound: u64) -> u64 {
        self.0 = self.0.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mut z = self.0;
        z = (z ^ (z >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        z = (z ^ (z >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        (z ^ (z >> 31)) % bound
    }
}

/// Runs of 100 pixels that begin anywhere within 4,096 pixels.
fn distant(shader: &impl Shader, seed: u64) -> String {
    let mut random = Sequence(seed);
    let mut pixels = Vec::new();
    for _ in 0..100 {
        let x = random.below(8192) as i32 - 4096;
        let y = random.below(8192) as i32 - 4096;
        let mut run = [[0; 4]; 100];
        shader.shade(Kernels::best(), x, y, &mut run);
        pixels.extend(run.concat());
    }
    sum_pixels(&pixels)
}

/// The rows of the square, `threads` of them at a time.
fn rows(shader: &SweepShader<'_>, threads: usize) -> Vec<[u8; 4]> {
    let mut pixels = vec![[0; 4]; SIDE * SIDE];
    std::thread::scope(|scope| {
        for (part, band) in pixels.chunks_mut((SIDE / threads) * SIDE).enumerate() {
            scope.spawn(move || {
                for (y, row) in band.chunks_mut(SIDE).enumerate() {
                    shader.shade(
                        Kernels::best(),
                        0,
                        (part * (SIDE / threads) + y) as i32,
                        row,
                    );
                }
            });
        }
    });
    pixels
}

#[test]
fn every_case_is_that_of_the_managed_shader_and_close_to_the_reference() {
    let budget = Budget::new(1 << 24);
    let text = fixture("sweep.txt");
    let (mut count, mut samples) = (0, 0);
    for (fields, expected) in cases(&text, "sweep.") {
        let name = fields[0];
        let expected: Vec<_> = expected.split(' ').collect();
        let mode = extend(fields[1]);
        let space = PaintSpace::new(&matrix(&fields[5..11]), &matrix(&fields[11..17])).unwrap();
        let [x, y, start, end] = floats(&fields[17..21]).try_into().unwrap();
        let seed: u64 = fields[21].parse().unwrap();
        count += 1;
        let Some(gradient) = SweepGradient::new([x, y], [start, end], mode) else {
            assert!(start == end && mode != Extend::Pad, "{name}");
            // A constant that is transparent.
            assert_eq!(expected[..2], ["solid:00000000"; 2], "{name}");
            continue;
        };

        let ruled = table(ruler(), "Srgb", "Premultiplied", &budget);
        let first = interpolation("Srgb", "Premultiplied").pixel(ruler()[0].color);
        let shader = gradient.shader(space, &ruled, first);
        assert_eq!(shade(&shader, SIDE as u32), expected[0], "{name}: t");
        assert_eq!(distant(&shader, seed), expected[2], "{name}: far away");
        ruled.release(&budget);

        let own = stops(fields[4]);
        let first = interpolation(fields[2], fields[3]).pixel(own[0].color);
        let colors = table(own, fields[2], fields[3], &budget);
        let shader = gradient.shader(space, &colors, first);
        assert_eq!(shade(&shader, SIDE as u32), expected[1], "{name}: colors");
        let pixels = rows(&shader, 1);
        assert_eq!(pixels, rows(&shader, 4), "{name}: threads");
        for sample in expected[3].split(';') {
            let sample: Vec<_> = sample.split(',').collect();
            let [column, row] = [sample[0], sample[1]].map(|field| field.parse::<usize>().unwrap());
            let reference = u32::from_str_radix(sample[2], 16).unwrap().to_be_bytes();
            let pixel = pixels[row * SIDE + column];
            let is_near = pixel
                .iter()
                .zip(reference)
                .all(|(&actual, expected)| actual.abs_diff(expected) <= 1);
            assert!(is_near, "{name} at {sample:?}: {pixel:?}");
            samples += 1;
        }
        colors.release(&budget);
    }
    // 22 paints of the scenes and 43 others.
    assert!(count >= 60 && samples > 1_000, "{count} {samples}");
    assert_eq!(budget.used(), 0);
}

#[test]
fn the_angle_grows_from_the_x_axis_to_the_y_axis_and_is_0_at_the_center() {
    let gradient = SweepGradient::new([2.0, 3.0], [0.0, core::f32::consts::TAU], Extend::Pad);
    let gradient = gradient.unwrap();

    for (point, turn) in [
        ([2.0, 3.0], 0.0),
        ([9.0, 3.0], 0.0),
        ([2.0, 9.0], 0.25),
        ([-5.0, 3.0], 0.5),
        ([2.0, -4.0], 0.75),
    ] {
        assert!((gradient.parameter(point) - turn).abs() < 1e-6, "{point:?}");
    }
    // Just below the axis is almost a turn, and never one.
    let below = gradient.parameter([1e9, 3.0_f32.next_down()]);
    assert!(below > 0.999 && below <= 1.0, "{below}");
}
