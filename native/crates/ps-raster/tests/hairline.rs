//! Hairlines and thin strokes (T26.06.02, FR-NAT-064): `hairline.txt` has the results of the managed rasterizer.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "../../ps-geom/tests/support/mod.rs"]
mod support;

use ps_geom::dash::DashPattern;
use ps_geom::matrix::Matrix;
use ps_geom::stroke::{DashStyle, Hairline, Outline, Stroker, stroke_tolerance};
use ps_raster::Budget;
use ps_raster::hairline::{reach, thin_width};
use support::{describe, fixture, floats, path, pattern};

fn matrix(fields: &[&str]) -> Matrix {
    Matrix(floats(fields).try_into().unwrap())
}

#[test]
fn thin_strokes_get_the_width_of_a_pixel() {
    let mut count = 0;
    let text = fixture("hairline.txt");
    for line in text.lines().filter(|line| line.starts_with("thin.")) {
        let (input, expected) = line.split_once(" => ").unwrap();
        let fields: Vec<&str> = input.split(' ').collect();
        let thin = thin_width(floats(&fields[1..2])[0], &matrix(&fields[2..8]));
        // The second number is the factor of the alpha: the color stays.
        let actual = thin.map_or("-".to_owned(), |width| {
            format!("{:08x} 255", width.to_bits())
        });
        assert_eq!(actual, expected, "{}", fields[0]);
        count += 1;
    }
    assert_eq!(count, 50);
}

#[test]
fn every_hairline_is_bit_exact() {
    let budget = Budget::new(1 << 28);
    let mut stroker = Stroker::new();
    let mut outline = Outline::new();
    let mut count = 0;
    let text = fixture("hairline.txt");
    for line in text.lines().filter(|line| line.starts_with("hairline.")) {
        let (input, expected) = line.split_once(" => ").unwrap();
        let fields: Vec<&str> = input.split(' ').collect();
        let transform = matrix(&fields[1..7]);
        let numbers = floats(&fields[7..9]);
        let (offset, lengths) = pattern(fields[9]);
        let dash = DashPattern::new(&lengths, offset).map(|pattern| DashStyle {
            pattern,
            caps_on_dashes: true,
            clip: None,
        });
        let hairline = Hairline {
            transform,
            miter_limit: numbers[0],
            dash: dash.as_ref(),
            tolerance: numbers[1],
        };
        assert_eq!(stroke_tolerance(&transform), Some(numbers[1]));
        stroker
            .hairline(path(&fields[10..]), &hairline, &mut outline, &budget)
            .unwrap();
        assert_eq!(describe(&outline), expected, "{}", fields[0]);
        count += 1;
    }
    // One of the ten transforms cannot place a stroke.
    assert!(count > 4 * 9 * 2 + 70, "{count}");
    outline.release(&budget);
    stroker.release(&budget);
    assert_eq!(budget.used(), 0);
}

#[test]
fn the_reach_covers_a_miter_and_is_limited() {
    let double = Matrix([2.0, 0.0, 0.0, 2.0, 5.0, 5.0]);

    assert_eq!(reach(0.0, 1.0, &double), 1.75);
    assert_eq!(reach(3.0, 4.0, &double), 13.0);
    assert_eq!(reach(f32::MAX, 4.0, &double), 1e9);
    let broken = Matrix([f32::NAN, 0.0, 0.0, 1.0, 0.0, 0.0]);
    assert_eq!(reach(1.0, 4.0, &broken), 1e9);
}
