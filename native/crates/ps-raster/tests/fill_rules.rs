//! Bit-exact check of the 8-bit coverage against the managed rasterizer (T26.05.04, FR-RAS-042, FR-RAS-043, RR-NAT-001):
//! `coverage.txt` lists the pixels of small polygons, `coverage.sums` has checksums of 500 random ones on 64 x 64 pixels.
//! The generator repeats `KernelFixtureWriter.Coverage.cs` step for step.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

use ps_geom::flatten::flatten;
use ps_geom::matrix::Matrix;
use ps_geom::path::Segment;
use ps_raster::{Budget, Cancel, FillOptions, FillRule, PathCoverage, PixelBox};

const FNV_OFFSET: u64 = 0xCBF2_9CE4_8422_2325;

const MODES: [(&str, FillRule, bool); 4] = [
    ("nonzero.area", FillRule::NonZero, true),
    ("evenodd.area", FillRule::EvenOdd, true),
    ("nonzero.centre", FillRule::NonZero, false),
    ("evenodd.centre", FillRule::EvenOdd, false),
];

/// SplitMix64.
struct Sequence(u64);

impl Sequence {
    fn next(&mut self) -> u64 {
        self.0 = self.0.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mut z = self.0;
        z = (z ^ (z >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        z = (z ^ (z >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        z ^ (z >> 31)
    }

    fn below(&mut self, bound: u64) -> u64 {
        self.next() % bound
    }

    fn between(&mut self, low: f64, high: f64) -> f64 {
        let unit = (self.next() >> 11) as f64 * (1.0 / 9_007_199_254_740_992.0);
        low + (unit * (high - low))
    }

    fn points(&mut self, count: usize, low: f64, high: f64) -> Vec<f64> {
        (0..2 * count).map(|_| self.between(low, high)).collect()
    }
}

fn step(hash: u64, byte: u8) -> u64 {
    (hash ^ u64::from(byte)).wrapping_mul(0x100_0000_01B3)
}

/// FNV-1a 64 over the eight bytes of a value, lowest first.
fn fnv(hash: u64, bits: u64) -> u64 {
    bits.to_le_bytes().into_iter().fold(hash, step)
}

type Polygon = Vec<Vec<f32>>;

struct Renderer {
    budget: Budget,
    coverage: PathCoverage,
}

impl Renderer {
    fn new() -> Self {
        Self {
            budget: Budget::new(1 << 26),
            coverage: PathCoverage::new(),
        }
    }

    /// Writes the coverage into a surface of `size` x `size` pixels.
    fn render(
        &mut self,
        polygon: &Polygon,
        clip: PixelBox,
        rule: FillRule,
        antialias: bool,
        surface: &mut [u8],
        size: usize,
    ) {
        let segments = polygon.iter().flat_map(|contour| {
            let point = |index: usize| [contour[index], contour[index + 1]];
            core::iter::once(Segment::MoveTo(point(0)))
                .chain(
                    (2..contour.len())
                        .step_by(2)
                        .map(move |i| Segment::LineTo(point(i))),
                )
                .chain([Segment::Close])
                .collect::<Vec<_>>()
        });
        let (coverage, budget) = (&mut self.coverage, &self.budget);
        coverage.begin();
        flatten(segments, &Matrix::IDENTITY, |edge| {
            coverage.add_edge(edge, budget)
        })
        .unwrap();
        let options = FillOptions {
            clip,
            rule,
            antialias,
        };
        coverage
            .spans(&options, budget, Cancel::NEVER, |row, spans| {
                for span in spans {
                    let start = row as usize * size + span.x as usize;
                    surface[start..start + span.length as usize].fill(span.coverage);
                }
                Ok(())
            })
            .unwrap();
    }
}

fn square(size: i32) -> PixelBox {
    PixelBox {
        left: 0,
        top: 0,
        right: size,
        bottom: size,
    }
}

fn random_polygon(r: &mut Sequence, kind: usize) -> (Polygon, PixelBox) {
    let mut contours = Vec::new();
    match kind {
        0 => contours.push(r.points(3, -8.0, 72.0)),
        1 => {
            let t = r.points(3, 0.0, 64.0);
            let x = (0.25 * t[0]) + (0.25 * t[2]) + (0.5 * t[4]);
            let y = (0.25 * t[1]) + (0.25 * t[3]) + (0.5 * t[5]);
            contours.push(vec![t[0], t[1], x, y, t[2], t[3], t[4], t[5]]);
        }
        2 => {
            let count = 5 + r.below(8) as usize;
            contours.push(r.points(count, -8.0, 72.0));
            if r.below(2) == 0 {
                contours.push(r.points(3, 0.0, 64.0));
            }
        }
        3 => {
            let l = r.points(2, 0.0, 64.0);
            let w = r.points(1, -0.2, 0.2);
            let (far, near) = ([l[2] + w[0], l[3] + w[1]], [l[0] + w[0], l[1] + w[1]]);
            contours.push([&l[..], &far, &near].concat());
        }
        _ => {
            let extent = if r.below(2) == 0 { 1e9 } else { 200.0 };
            let count = 3 + r.below(3) as usize;
            contours.push(r.points(count, -extent, extent));
        }
    }
    let snap = r.below(4) == 0;
    let place = |value: &f64| {
        if snap {
            ((value * 4.0).floor() / 4.0) as f32
        } else {
            *value as f32
        }
    };
    let polygon = contours
        .iter()
        .map(|contour| contour.iter().map(place).collect())
        .collect();
    let mut clip = square(64);
    if r.below(3) == 0 {
        clip.left = r.below(32) as i32;
        clip.top = r.below(32) as i32;
        clip.right = 32 + r.below(33) as i32;
        clip.bottom = 32 + r.below(33) as i32;
    }
    (polygon, clip)
}

fn fixture(name: &str) -> String {
    let directory = concat!(env!("CARGO_MANIFEST_DIR"), "/../../tests/fixtures/kernels/");
    std::fs::read_to_string(format!("{directory}{name}")).unwrap()
}

#[test]
fn every_listed_polygon_is_bit_exact() {
    let cases = fixture("coverage.txt");
    let mut lines = cases.lines();
    let mut renderer = Renderer::new();
    let mut count = 0;
    while let Some(line) = lines.next() {
        let (id, input) = line.split_once(' ').unwrap();
        assert_eq!(id, format!("polygon.{count}"));
        let polygon: Polygon = input
            .split(" / ")
            .map(|contour| {
                contour
                    .split(' ')
                    .map(|field| f32::from_bits(u32::from_str_radix(field, 16).unwrap()))
                    .collect()
            })
            .collect();
        for (name, rule, antialias) in MODES {
            let mut surface = [0; 64];
            renderer.render(&polygon, square(8), rule, antialias, &mut surface, 8);
            let rows: Vec<String> = surface
                .chunks(8)
                .map(|row| row.iter().map(|value| format!("{value:02x}")).collect())
                .collect();
            let actual = format!("{name}.{count} => {}", rows.join(" "));
            assert_eq!(Some(actual.as_str()), lines.next(), "{line}");
        }
        count += 1;
    }
    assert_eq!(count, 13);
}

#[test]
fn every_random_polygon_is_bit_exact() {
    let sums = fixture("coverage.sums");
    let mut expected = sums.lines();
    let mut renderer = Renderer::new();
    let mut sequence = Sequence(21);
    for block in 0..100 {
        let mut inputs = FNV_OFFSET;
        let mut outputs = [FNV_OFFSET; 4];
        for kind in 0..5 {
            let (polygon, clip) = random_polygon(&mut sequence, kind);
            for contour in &polygon {
                inputs = fnv(inputs, contour.len() as u64);
                inputs = contour
                    .iter()
                    .fold(inputs, |hash, value| fnv(hash, u64::from(value.to_bits())));
            }
            for side in [clip.left, clip.top, clip.right, clip.bottom] {
                inputs = fnv(inputs, side as u64);
            }
            for ((_, rule, antialias), output) in MODES.into_iter().zip(&mut outputs) {
                let mut surface = [0; 64 * 64];
                renderer.render(&polygon, clip, rule, antialias, &mut surface, 64);
                *output = surface.into_iter().fold(*output, step);
            }
        }
        let results = outputs.map(|sum| format!("{sum:016x}")).join(" ");
        let actual = format!("coverage.{block} {inputs:016x} => {results}");
        assert_eq!(Some(actual.as_str()), expected.next());
    }
    assert_eq!(expected.next(), None);
}

#[test]
fn coverage_is_folded_by_the_rule_and_rounded_halves_up() {
    const PIXEL: i32 = 131_072;
    let nonzero = |signed| FillRule::NonZero.coverage(signed);
    let evenodd = |signed| FillRule::EvenOdd.coverage(signed);
    // A quarter is 63.75 and a half is 127.5 of 255.
    assert_eq!(
        [0, PIXEL / 4, PIXEL / 2, PIXEL].map(nonzero),
        [0, 64, 128, 255]
    );
    assert_eq!(
        [-PIXEL / 4, -PIXEL, 3 * PIXEL, i32::MIN].map(nonzero),
        [64, 255, 255, 255]
    );
    assert_eq!(
        [PIXEL, 2 * PIXEL, 3 * PIXEL, -2 * PIXEL].map(evenodd),
        [255, 0, 255, 0]
    );
    // One and a quarter leaves three quarters, 191.25.
    assert_eq!([5 * PIXEL / 4, -5 * PIXEL / 4].map(evenodd), [191, 191]);
    // 257 * 255 / 131,072 is just below a half, 258 * 255 / 131,072 above it.
    assert_eq!([257, 258].map(nonzero), [0, 1]);

    let windings = [0, 1, 2, -1, -2, 3];
    let at_centre = |rule: FillRule| windings.map(|winding| rule.coverage_at_centre(winding));
    assert_eq!(at_centre(FillRule::NonZero), [0, 255, 255, 255, 255, 255]);
    assert_eq!(at_centre(FillRule::EvenOdd), [0, 255, 0, 255, 0, 255]);
}

#[test]
fn paths_without_area_or_with_non_finite_points_leave_the_surface_unchanged() {
    let polygons: [Vec<f32>; 6] = [
        vec![3.0, 3.0],
        vec![1.0, 1.0, 7.0, 5.0],
        vec![1.0, 1.0, 7.0, 1.0, 4.0, 1.0],
        vec![2.0, 0.0, 2.0, 8.0, 2.0, 3.0],
        vec![1.0, 1.0, f32::NAN, 1.0, 5.0, 5.0],
        vec![1.0, 1.0, f32::INFINITY, 1.0, 5.0, 5.0],
    ];
    let mut renderer = Renderer::new();
    for polygon in polygons {
        for (name, rule, antialias) in MODES {
            let mut surface = [7; 64];
            let path = vec![polygon.clone()];
            renderer.render(&path, square(8), rule, antialias, &mut surface, 8);
            assert_eq!(surface, [7; 64], "{name} {polygon:?}");
        }
    }
    let mut surface = [7; 64];
    renderer.render(
        &Vec::new(),
        square(8),
        FillRule::NonZero,
        true,
        &mut surface,
        8,
    );
    assert_eq!(surface, [7; 64]);
}
