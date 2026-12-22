//! Bit-exact check of `ps_geom::math` against the managed `DeterministicMath` (T26.05.01, RR-NAT-001): 100,000 cases per
//! function, the boundary cases of `native/tests/fixtures/kernels/math.txt` followed by generated inputs, compared block by
//! block with `math.sums`. The generator repeats `KernelFixtureWriter.cs` step for step.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

use ps_geom::math;

const CASES_PER_FUNCTION: usize = 100_000;
const CASES_PER_BLOCK: usize = 1_000;
const FNV_OFFSET: u64 = 0xCBF2_9CE4_8422_2325;
const LN2_BY128_HI: f64 = 5.415_212_347_998_022e-3;
const LOG_OFFSET_BITS: u64 = 0x3FE6_9000_0000_0000;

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

    /// A value spread evenly over [low, high).
    fn between(&mut self, low: f64, high: f64) -> f64 {
        let unit = (self.next() >> 11) as f64 * (1.0 / 9_007_199_254_740_992.0);
        low + (unit * (high - low))
    }

    fn any_bits(&mut self) -> f64 {
        f64::from_bits(self.next())
    }

    /// The value or one of its two bit-pattern neighbours.
    fn near(&mut self, value: f64) -> f64 {
        f64::from_bits(value.to_bits().wrapping_add(self.below(3)).wrapping_sub(1))
    }

    fn sign(&mut self, value: f64) -> f64 {
        if self.below(2) == 0 { value } else { -value }
    }
}

fn exp_input(r: &mut Sequence) -> [f64; 2] {
    let x = match r.below(5) {
        0 => r.between(-750.0, 720.0),
        1 => r.between(-1.0, 1.0),
        2 => r.between(-745.2, -708.0),
        3 => r.any_bits(),
        _ => {
            let k = r.below(2001) as f64 - 1000.0;
            r.near((k + 0.5) * LN2_BY128_HI)
        }
    };
    [x, 0.0]
}

fn log_input(r: &mut Sequence) -> [f64; 2] {
    let x = match r.below(6) {
        0 => r.between(0.5, 2.0),
        1 => r.between(0.0, 1000.0),
        2 => r.any_bits().abs(),
        3 => f64::from_bits(r.next() >> 12),
        4 => {
            let interval = r.below(129);
            r.near(f64::from_bits(LOG_OFFSET_BITS + (interval << 45)))
        }
        _ => {
            let exponent = r.below(2046) + 1;
            r.near(f64::from_bits(exponent << 52))
        }
    };
    [x, 0.0]
}

fn pow_input(r: &mut Sequence) -> [f64; 2] {
    match r.below(4) {
        0 => {
            let x = r.between(0.0, 1.0);
            [x, if r.below(2) == 0 { 2.4 } else { 1.0 / 2.4 }]
        }
        1 => {
            let x = r.between(0.0, 10.0);
            [x, r.between(-10.0, 10.0)]
        }
        2 => {
            let x = r.between(-20.0, 20.0);
            [x, r.between(-40.0, 40.0).trunc()]
        }
        _ => {
            let x = r.any_bits();
            let y = if r.below(2) == 0 {
                r.between(-3.0, 3.0)
            } else {
                r.any_bits()
            };
            [x, y]
        }
    }
}

fn angle(r: &mut Sequence) -> [f64; 2] {
    let x = match r.below(6) {
        0 => r.between(-10.0, 10.0),
        1 => r.between(-1_100_000.0, 1_100_000.0),
        2 => r.any_bits(),
        3 => r.between(-0.8, 0.8),
        4 => {
            let k = r.below(4000) as f64;
            let near = r.near(k * std::f64::consts::FRAC_PI_4);
            r.sign(near)
        }
        _ => {
            let exponent = 1043 + r.below(1004);
            let near = r.near(f64::from_bits(exponent << 52));
            r.sign(near)
        }
    };
    [x, 0.0]
}

fn atan2_input(r: &mut Sequence) -> [f64; 2] {
    match r.below(4) {
        0 => {
            let y = r.between(-10.0, 10.0);
            [y, r.between(-10.0, 10.0)]
        }
        1 => {
            let y = r.between(-1e-3, 1e-3);
            [y, r.between(-1e6, 1e6)]
        }
        2 => {
            let y = r.any_bits();
            [y, r.any_bits()]
        }
        _ => {
            // A ratio beside a boundary of the arctangent table, in either octant.
            let scale = r.between(0.001, 1000.0);
            let ratio = ((2 * r.below(8)) + 1) as f64 / 16.0;
            let near = r.near(ratio * scale);
            let y = r.sign(near);
            let x = r.sign(scale);
            if r.below(2) == 0 { [x, y] } else { [y, x] }
        }
    }
}

struct Function {
    name: &'static str,
    seed: u64,
    arity: usize,
    input: fn(&mut Sequence) -> [f64; 2],
    kernel: fn([f64; 2]) -> f64,
}

fn functions() -> [Function; 7] {
    let function = |name, seed, arity, input, kernel| Function {
        name,
        seed,
        arity,
        input,
        kernel,
    };
    [
        function("exp", 1, 1, exp_input, |a| math::exp(a[0])),
        function("ln", 2, 1, log_input, |a| math::ln(a[0])),
        function("pow", 3, 2, pow_input, |a| math::pow(a[0], a[1])),
        function("sin", 4, 1, angle, |a| math::sin(a[0])),
        function("cos", 5, 1, angle, |a| math::cos(a[0])),
        function("tan", 6, 1, angle, |a| math::tan(a[0])),
        function("atan2", 7, 2, atan2_input, |a| math::atan2(a[0], a[1])),
    ]
}

/// FNV-1a 64 over the eight bytes of the value's bits, lowest first.
fn fnv(hash: u64, value: f64) -> u64 {
    value.to_bits().to_le_bytes().iter().fold(hash, |h, &byte| {
        (h ^ u64::from(byte)).wrapping_mul(0x100_0000_01B3)
    })
}

fn fixture(name: &str) -> String {
    let directory = concat!(env!("CARGO_MANIFEST_DIR"), "/../../tests/fixtures/kernels/");
    std::fs::read_to_string(format!("{directory}{name}")).unwrap()
}

fn hex(text: &str) -> f64 {
    f64::from_bits(u64::from_str_radix(text, 16).unwrap())
}

#[test]
fn every_case_is_bit_exact() {
    let cases = fixture("math.txt");
    let sums = fixture("math.sums");
    let mut failures = Vec::new();
    let mut expected_sums = sums.lines();
    for function in functions() {
        let prefix = format!("{}.", function.name);
        let boundaries: Vec<[f64; 2]> = cases
            .lines()
            .filter(|line| line.starts_with(&prefix))
            .map(|line| {
                let (left, expected) = line.split_once(" => ").unwrap();
                let mut input = [0.0; 2];
                for (slot, field) in input.iter_mut().zip(left.split(' ').skip(1)) {
                    *slot = hex(field);
                }
                let actual = (function.kernel)(input);
                if actual.to_bits() != hex(expected).to_bits() {
                    failures.push(format!("{line} (got {:016x})", actual.to_bits()));
                }
                input
            })
            .collect();
        assert!(!boundaries.is_empty(), "no boundary cases for {prefix}");

        let mut sequence = Sequence(function.seed);
        let (mut inputs, mut outputs) = (FNV_OFFSET, FNV_OFFSET);
        for i in 0..CASES_PER_FUNCTION {
            let input = match boundaries.get(i) {
                Some(&input) => input,
                None => (function.input)(&mut sequence),
            };
            for &value in &input[..function.arity] {
                inputs = fnv(inputs, value);
            }
            outputs = fnv(outputs, (function.kernel)(input));
            if (i + 1) % CASES_PER_BLOCK == 0 {
                let block = format!(
                    "{prefix}{} {inputs:016x} => {outputs:016x}",
                    i / CASES_PER_BLOCK
                );
                let expected = expected_sums.next().unwrap_or("");
                if block != expected {
                    failures.push(format!("block: got '{block}', math.sums says '{expected}'"));
                }
                (inputs, outputs) = (FNV_OFFSET, FNV_OFFSET);
            }
        }
    }
    assert_eq!(expected_sums.next(), None, "math.sums has more blocks");
    assert!(
        failures.is_empty(),
        "{} mismatches, first: {:?}",
        failures.len(),
        failures.first()
    );
}

#[test]
fn sin_cos_equals_the_single_functions() {
    let (sin, cos) = math::sin_cos(1.0e9);
    assert_eq!(sin.to_bits(), math::sin(1.0e9).to_bits());
    assert_eq!(cos.to_bits(), math::cos(1.0e9).to_bits());
}
