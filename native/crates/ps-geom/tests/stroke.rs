//! Strokes as outlines (T26.06.01, FR-NAT-063): `stroke.txt` has the outlines of the managed stroker.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

mod support;

use ps_geom::budget::{Budget, BudgetError};
use ps_geom::matrix::Matrix;
use ps_geom::path::Segment;
use ps_geom::stroke::{
    LineCap, LineJoin, Outline, StrokeError, StrokeStyle, Stroker, stroke_tolerance,
};
use ps_geom::stroke_cache::{CAPACITY_BYTES, MAX_ENTRIES, StrokeCache, StrokeKey};
use support::{FNV_OFFSET, cap, describe, fixture, floats, join, path};

struct Case {
    id: String,
    path: Vec<Segment>,
    style: StrokeStyle,
    tolerance: f32,
    expected: String,
}

fn cases() -> Vec<Case> {
    let text = fixture("stroke.txt");
    let lines = text.lines().filter(|line| line.starts_with("stroke."));
    lines
        .map(|line| {
            let (input, expected) = line.split_once(" => ").unwrap();
            let fields: Vec<&str> = input.split(' ').collect();
            let numbers = floats(&fields[3..6]);
            Case {
                id: fields[0].to_owned(),
                path: path(&fields[6..]),
                style: StrokeStyle {
                    width: numbers[0],
                    join: join(fields[1]),
                    cap: cap(fields[2]),
                    miter_limit: numbers[1],
                },
                tolerance: numbers[2],
                expected: expected.to_owned(),
            }
        })
        .collect()
}

#[test]
fn tolerances_are_bit_exact() {
    let text = fixture("stroke.txt");
    let mut count = 0;
    for line in text.lines().filter(|line| line.starts_with("tolerance.")) {
        let (input, expected) = line.split_once(" => ").unwrap();
        let fields: Vec<&str> = input.split(' ').skip(1).collect();
        let tolerance = stroke_tolerance(&Matrix(floats(&fields).try_into().unwrap()));
        assert_eq!(
            format!("{:08x}", tolerance.unwrap_or(0.0).to_bits()),
            expected,
            "{line}"
        );
        count += 1;
    }
    assert_eq!(count, 10);
}

#[test]
fn every_outline_is_bit_exact_and_the_cache_changes_nothing() {
    let budget = Budget::new(1 << 28);
    let mut stroker = Stroker::new();
    let mut outline = Outline::new();
    let mut cache = StrokeCache::new();
    let cases = cases();
    assert_eq!(cases.len(), 216 + 12 + 6 + 200);
    for (index, case) in (0..).zip(&cases) {
        stroker
            .stroke(
                case.path.iter().copied(),
                &case.style,
                None,
                case.tolerance,
                &mut outline,
                &budget,
            )
            .unwrap();
        assert_eq!(describe(&outline), case.expected, "{}", case.id);
        cache.add(
            &StrokeKey::new(index, 0, &Matrix::IDENTITY),
            &outline,
            &budget,
        );
    }
    let mut found = 0;
    for (index, case) in (0..).zip(&cases) {
        // The translation is no part of the key.
        let moved = Matrix([1.0, 0.0, 0.0, 1.0, 7.0, -9.0]);
        if let Some(cached) = cache.get(&StrokeKey::new(index, 0, &moved)) {
            assert_eq!(describe(cached), case.expected, "cached {}", case.id);
            found += 1;
        } else {
            assert_eq!(case.expected, format!("0 {FNV_OFFSET:016x}"), "{}", case.id);
        }
    }
    assert_eq!(found, cache.len());
    assert!(found > 400);

    cache.clear(&budget);
    outline.release(&budget);
    stroker.release(&budget);
    assert_eq!(budget.used(), 0);
}

#[test]
fn an_outline_is_a_path_of_closed_contours() {
    let budget = Budget::new(1 << 20);
    let mut outline = Outline::new();
    let square = [
        Segment::MoveTo([0.0, 0.0]),
        Segment::LineTo([10.0, 0.0]),
        Segment::LineTo([10.0, 10.0]),
        Segment::LineTo([0.0, 10.0]),
        Segment::Close,
    ];
    let style = StrokeStyle {
        width: 2.0,
        join: LineJoin::Miter,
        cap: LineCap::Flat,
        miter_limit: 4.0,
    };

    Stroker::new()
        .stroke(square, &style, None, 0.1, &mut outline, &budget)
        .unwrap();

    let segments: Vec<Segment> = outline.segments().collect();
    let starts: Vec<usize> = (0..segments.len())
        .filter(|&at| matches!(segments[at], Segment::MoveTo(_)))
        .collect();
    assert_eq!(outline.contours().len(), 2);
    assert_eq!(starts, [0, outline.contours()[0] as usize + 1]);
    assert_eq!(segments.last(), Some(&Segment::Close));
    // The inner and the outer square, one point from the path.
    let has = |x, y| outline.points().contains(&[x, y]);
    assert!(has(1.0, 1.0) && has(9.0, 9.0) && has(-1.0, -1.0) && has(11.0, 11.0));
}

#[test]
fn outlines_beyond_the_range_or_the_budget_are_refused() {
    let line = [
        Segment::MoveTo([0.0, 0.0]),
        Segment::LineTo([f32::MAX, 0.0]),
    ];
    let style = StrokeStyle {
        width: f32::MAX,
        join: LineJoin::Round,
        cap: LineCap::Square,
        miter_limit: 4.0,
    };
    let stroke = |budget: &Budget, width| {
        let style = StrokeStyle { width, ..style };
        Stroker::new().stroke(line, &style, None, 0.1, &mut Outline::new(), budget)
    };

    let large = stroke(&Budget::new(1 << 20), f32::MAX);
    let poor = stroke(&Budget::new(16), 1.0);

    assert_eq!(large, Err(StrokeError::TooLarge));
    assert!(matches!(
        poor,
        Err(StrokeError::Budget(BudgetError::Limit { .. }))
    ));
}

#[test]
fn the_cache_drops_what_was_used_least_recently() {
    let budget = Budget::new(1 << 26);
    let mut outline = Outline::new();
    let style = StrokeStyle {
        width: 100.0,
        join: LineJoin::Round,
        cap: LineCap::Round,
        miter_limit: 4.0,
    };
    let dot = [Segment::MoveTo([0.0, 0.0])];
    let mut stroke = |tolerance| {
        Stroker::new()
            .stroke(dot, &style, None, tolerance, &mut outline, &budget)
            .unwrap();
        size_of_val(outline.points()) as u64
    };
    let bytes = stroke(1e-4);
    let key = |index| StrokeKey::new(index, 0, &Matrix::IDENTITY);
    let mut cache = StrokeCache::new();
    let room = (CAPACITY_BYTES / (bytes + 4)) as u32;
    for index in 0..room {
        cache.add(&key(index), &outline, &budget);
    }
    assert_eq!(cache.len(), room as usize);

    assert!(cache.get(&key(0)).is_some());
    cache.add(&key(room), &outline, &budget);

    assert_eq!(cache.len(), room as usize);
    assert!(cache.bytes() <= CAPACITY_BYTES);
    assert!(cache.get(&key(0)).is_some() && cache.get(&key(room)).is_some());
    assert!(cache.get(&key(1)).is_none());

    // Small outlines are limited by their number, and none is taken when the budget has little room.
    cache.clear(&budget);
    Stroker::new()
        .stroke(dot, &style, None, 100.0, &mut outline, &budget)
        .unwrap();
    for index in 0..MAX_ENTRIES as u32 + 5 {
        cache.add(&key(index), &outline, &budget);
    }
    assert_eq!(cache.len(), MAX_ENTRIES);
    let poor = Budget::new(100);
    let mut empty = StrokeCache::new();
    empty.add(&key(0), &outline, &poor);
    assert!(empty.is_empty());
}
