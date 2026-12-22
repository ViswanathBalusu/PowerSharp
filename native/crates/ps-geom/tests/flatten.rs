//! Bit-exact check of the matrices and the flattener against the managed `DeviceFlattener` (T26.05.02, RR-NAT-001):
//! `flatten.txt` has the transforms, their products and the boundary curves, `flatten.sums` 1,000 random curves of each kind
//! under each transform. The generator repeats `KernelFixtureWriter.Flatten.cs` step for step.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

use core::convert::Infallible;

use ps_geom::flatten::{MAX_STEPS, cubic_steps, flatten, quadratic_steps};
use ps_geom::matrix::Matrix;
use ps_geom::path::{Edge, Segment};

const FNV_OFFSET: u64 = 0xCBF2_9CE4_8422_2325;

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

    fn between(&mut self, low: f64, high: f64) -> f64 {
        let unit = (self.next() >> 11) as f64 * (1.0 / 9_007_199_254_740_992.0);
        low + (unit * (high - low))
    }
}

/// FNV-1a 64 over the eight bytes of a value, lowest first.
fn fnv(hash: u64, bits: u64) -> u64 {
    bits.to_le_bytes().iter().fold(hash, |h, &byte| {
        (h ^ u64::from(byte)).wrapping_mul(0x100_0000_01B3)
    })
}

fn edge_sum(hash: u64, edges: &[Edge]) -> u64 {
    let hash = fnv(hash, edges.len() as u64);
    edges
        .iter()
        .flat_map(|edge| [edge.from, edge.to])
        .flatten()
        .fold(hash, |hash, value| fnv(hash, u64::from(value.to_bits())))
}

fn edges_of(curve: &[f32], transform: &Matrix) -> Vec<Edge> {
    let point = |i: usize| [curve[2 * i], curve[2 * i + 1]];
    let segment = if curve.len() == 6 {
        Segment::QuadTo(point(1), point(2))
    } else {
        Segment::CubicTo(point(1), point(2), point(3))
    };
    collect(&[Segment::MoveTo(point(0)), segment], transform)
}

fn collect(segments: &[Segment], transform: &Matrix) -> Vec<Edge> {
    let mut edges = Vec::new();
    let result: Result<(), Infallible> = flatten(segments.iter().copied(), transform, |edge| {
        edges.push(edge);
        Ok(())
    });
    result.unwrap();
    edges
}

fn random_curve(r: &mut Sequence, points: usize) -> Vec<f32> {
    let extent = [5.0, 50.0, 1000.0, 100_000.0][(r.next() % 4) as usize];
    (0..2 * points)
        .map(|_| r.between(-extent, extent) as f32)
        .collect()
}

fn fixture(name: &str) -> String {
    let directory = concat!(env!("CARGO_MANIFEST_DIR"), "/../../tests/fixtures/kernels/");
    std::fs::read_to_string(format!("{directory}{name}")).unwrap()
}

fn floats(text: &str) -> Vec<f32> {
    text.split_whitespace()
        .map(|field| f32::from_bits(u32::from_str_radix(field, 16).unwrap()))
        .collect()
}

fn hex(values: &[f32]) -> String {
    let texts: Vec<String> = values
        .iter()
        .map(|value| format!("{:08x}", value.to_bits()))
        .collect();
    texts.join(" ")
}

fn transforms(cases: &str) -> Vec<Matrix> {
    cases
        .lines()
        .filter(|line| line.starts_with("transform."))
        .map(|line| Matrix(floats(line.split_once(' ').unwrap().1).try_into().unwrap()))
        .collect()
}

#[test]
fn every_listed_case_is_bit_exact() {
    let cases = fixture("flatten.txt");
    let transforms = transforms(&cases);
    let mut counts = [0; 3];
    for line in cases.lines().filter(|line| line.contains(" => ")) {
        let (left, expected) = line.split_once(" => ").unwrap();
        let (id, input) = left.split_once(' ').unwrap_or((left, ""));
        let id: Vec<&str> = id.split('.').collect();
        let number = |i: usize| id[i].parse::<usize>().unwrap();
        let actual = if id[0] == "product" {
            counts[0] += 1;
            hex(&transforms[number(1)].then(&transforms[number(2)]).0)
        } else {
            counts[id[0].len() - 3] += 1;
            let edges = edges_of(&floats(input), &transforms[number(2)]);
            let mut text = format!("{} {:016x}", edges.len(), edge_sum(FNV_OFFSET, &edges));
            if edges.len() <= 8 {
                for edge in &edges {
                    text = format!("{text} {}", hex(&edge.to));
                }
            }
            text
        };
        assert_eq!(actual, expected, "{line}");
    }
    // The names have 4 and 5 letters; 100 products, 12 quadratics and 11 cubics under two transforms.
    assert_eq!(counts, [100, 24, 22]);
}

#[test]
fn every_random_curve_is_bit_exact() {
    let sums = fixture("flatten.sums");
    let mut expected = sums.lines();
    let transforms = transforms(&fixture("flatten.txt"));
    assert_eq!(transforms.len(), 10);
    for (name, seed, points) in [("quad", 11, 3), ("cubic", 12, 4)] {
        for (index, transform) in transforms.iter().enumerate() {
            let mut sequence = Sequence(seed);
            for block in 0..10 {
                let (mut inputs, mut outputs) = (FNV_OFFSET, FNV_OFFSET);
                for _ in 0..100 {
                    let curve = random_curve(&mut sequence, points);
                    inputs = curve
                        .iter()
                        .fold(inputs, |hash, value| fnv(hash, u64::from(value.to_bits())));
                    outputs = edge_sum(outputs, &edges_of(&curve, transform));
                }
                let actual = format!("{name}.t{index}.{block} {inputs:016x} => {outputs:016x}");
                assert_eq!(Some(actual.as_str()), expected.next());
            }
        }
    }
    assert_eq!(expected.next(), None);
}

#[test]
fn the_step_count_is_wangs_formula_between_1_and_1024() {
    // The second difference is 2x, so n = ceil(sqrt(0.25 * 2x / 0.1)) = ceil(sqrt(5x)); 0.1 is a little more as an f32.
    let quadratic = |x: f32| quadratic_steps([0.0; 2], [x, 0.0], [0.0; 2]);
    assert_eq!([0.0, 0.1, 0.25, 5.0, 20.0].map(quadratic), [1, 1, 2, 5, 10]);
    assert_eq!([2.0e5, 2.2e5, 1.0e30].map(quadratic), [1000, 1024, 1024]);
    // Both second differences are x: n = ceil(sqrt(7.5x)).
    let cubic = |x: f32| cubic_steps([0.0; 2], [x, 0.0], [x, 0.0], [0.0; 2]);
    assert_eq!([0.0, 0.1, 0.2, 10.0].map(cubic), [1, 1, 2, 9]);
    assert_eq!([1.0e5, 1.0e6].map(cubic), [867, MAX_STEPS]);
    // A curve that is not finite is one line.
    assert_eq!([f32::INFINITY, f32::NAN].map(quadratic), [1, 1]);
    assert_eq!([f32::INFINITY, f32::NAN].map(cubic), [1, 1]);
}

#[test]
fn subpaths_are_closed_and_empty_edges_left_out() {
    use Segment::{Close, LineTo, MoveTo};
    let (a, b, c) = ([0.0, 0.0], [4.0, 0.0], [4.0, 4.0]);
    let path = [
        LineTo(c),
        MoveTo(a),
        LineTo(b),
        LineTo(b),
        LineTo(c),
        MoveTo(b),
        MoveTo(c),
        LineTo(a),
        Close,
    ];

    let edges = collect(&path, &Matrix::IDENTITY);

    let expected = [(a, b), (b, c), (c, a), (c, a), (a, c)];
    assert_eq!(edges, expected.map(|(from, to)| Edge { from, to }));
}

#[test]
fn the_first_error_of_the_sink_ends_the_walk() {
    let mut calls = 0;
    let square = [[0.0, 0.0], [1.0, 0.0], [1.0, 1.0]];
    let segments = [
        Segment::MoveTo(square[0]),
        Segment::LineTo(square[1]),
        Segment::LineTo(square[2]),
    ];
    let result = flatten(segments, &Matrix::IDENTITY, |_| {
        calls += 1;
        if calls == 2 { Err("full") } else { Ok(()) }
    });
    assert_eq!((result, calls), (Err("full"), 2));
}
