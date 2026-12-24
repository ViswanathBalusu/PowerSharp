//! Dashed strokes (T26.06.03, FR-NAT-063): `dash.txt` has the outlines of the managed dasher and stroker.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

mod support;

use ps_geom::budget::Budget;
use ps_geom::dash::{DashPattern, Dashes};
use ps_geom::path::Point;
use ps_geom::stroke::{DashStyle, Outline, StrokeStyle, Stroker};
use support::{cap, checksum, fixture, floats, join, path, pattern};

#[test]
fn every_dashed_outline_is_bit_exact() {
    let budget = Budget::new(1 << 28);
    let mut stroker = Stroker::new();
    let mut outline = Outline::new();
    let mut count = 0;
    for line in fixture("dash.txt").lines() {
        let (input, expected) = line.split_once(" => ").unwrap();
        let fields: Vec<&str> = input.split(' ').collect();
        let (offset, lengths) = pattern(fields[4]);
        let numbers = floats(&fields[5..8]);
        let style = StrokeStyle {
            width: numbers[0],
            join: join(fields[1]),
            cap: cap(fields[2]),
            miter_limit: numbers[1],
        };
        let dash = DashStyle {
            pattern: DashPattern::new(&lengths, offset).unwrap(),
            caps_on_dashes: fields[3] == "dashes",
            clip: None,
        };
        let path = path(&fields[8..]);
        stroker
            .stroke(path, &style, Some(&dash), numbers[2], &mut outline, &budget)
            .unwrap();
        let actual = format!(
            "{}:{} {:016x}",
            outline.contours().len(),
            outline.points().len(),
            checksum(&outline)
        );
        assert_eq!(actual, expected, "{}", fields[0]);
        count += 1;
    }
    assert_eq!(count, 4 * 4 * 6 * 2 + 8 + 4 + 200);
    outline.release(&budget);
    stroker.release(&budget);
    assert_eq!(budget.used(), 0);
}

/// The dashes of one subpath as their points and whether they start and end the subpath.
fn dashes(points: &[Point], is_closed: bool, offset: f32) -> Vec<(Vec<Point>, [bool; 3])> {
    let budget = Budget::new(1 << 20);
    let mut dashes = Dashes::new();
    let pattern = DashPattern::new(&[4.0, 2.0], offset).unwrap();
    dashes
        .add(points, is_closed, &pattern, None, &budget)
        .unwrap();
    let dashes = dashes.iter().map(|(run, points)| {
        let flags = [run.is_closed, run.starts_subpath, run.ends_subpath];
        (points.to_vec(), flags)
    });
    dashes.collect()
}

#[test]
fn a_dash_goes_through_a_corner_and_the_offset_moves_the_pattern() {
    let corner = [[0.0, 0.0], [3.0, 0.0], [3.0, 4.0]];
    let first = vec![[0.0, 0.0], [3.0, 0.0], [3.0, 1.0]];
    let expected = vec![
        (first, [false, true, false]),
        (vec![[3.0, 3.0], [3.0, 4.0]], [false, false, true]),
    ];

    assert_eq!(dashes(&corner, false, 0.0), expected);
    // Any number of whole patterns changes nothing.
    assert_eq!(dashes(&corner, false, -12.0), expected);
    assert_eq!(dashes(&corner, false, 6.0), expected);

    let moved = dashes(&corner, false, -1.0);
    assert_eq!(moved.len(), 1);
    assert_eq!(moved[0].0, [[1.0, 0.0], [3.0, 0.0], [3.0, 2.0]]);
    assert_eq!(moved[0].1, [false; 3]);
}

#[test]
fn the_last_dash_of_a_closed_subpath_continues_into_the_first() {
    let square = [[0.0, 0.0], [4.0, 0.0], [4.0, 4.0], [0.0, 4.0]];

    // The perimeter is 16. The first dash has 1 unit left, and the last one starts at 15.
    let found = dashes(&square, true, 3.0);

    assert_eq!(found.len(), 3);
    let joined = [[0.0, 1.0], [0.0, 0.0], [1.0, 0.0]];
    assert!(found.iter().any(|(points, _)| points[..] == joined));
    assert!(found.iter().all(|(_, flags)| *flags == [false; 3]));
}

#[test]
fn patterns_without_a_length_are_none() {
    assert!(DashPattern::new(&[], 1.0).is_none());
    assert!(DashPattern::new(&[0.0, 0.0], 1.0).is_none());
    assert!(DashPattern::new(&[1.0, 1.0], f32::NAN).is_none());
}
