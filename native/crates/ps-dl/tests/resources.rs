//! Strings, paths, strokes, paints and allocation (T26.02.02).
#![allow(
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a helper of a test fails the test"
)]

mod support;

use std::alloc::{GlobalAlloc, Layout, System};
use std::cell::Cell;

use ps_dl::*;
use support::{File, *};

// ----- strings -----

#[test]
fn a_string_that_no_field_names_is_not_validated_and_a_named_one_is() {
    let mut file = File::minimal();
    file.put(STRING_BYTES, 1, Bytes(vec![b'a', 0xc3, 0x28]));
    file.put(STRING_INDEX, 8, Bytes::new().u32(0).u32(1).u32(1).u32(2));
    assert!(file.decode().is_ok());

    // The language names the second string.
    file.patch(PAGE, 36, Bytes::new().u32(1));
    file.assert_error(ErrorKind::Decode, STRING_BYTES, 1);
}

#[test]
fn a_string_past_the_end_and_a_dangling_string_are_malformed() {
    let mut file = File::minimal();
    file.put(STRING_INDEX, 8, Bytes::new().u32(1).u32(0));
    file.assert_error(ErrorKind::Decode, STRING_INDEX, 0);

    let mut file = File::minimal();
    file.patch(PAGE, 32, Bytes::new().u32(1));
    file.assert_error(ErrorKind::Decode, PAGE, 32);
    file.patch(PAGE, 32, Bytes::new().u32(NONE));
    file.assert_error(ErrorKind::Decode, PAGE, 32);
}

#[test]
fn strings_that_overlap_too_much_are_a_limit_error() {
    let mut file = File::minimal();
    file.put(STRING_BYTES, 1, Bytes(b"abcd".to_vec()));
    file.put(STRING_INDEX, 8, Bytes::new().u32(0).u32(4).u32(0).u32(3));
    file.patch(PAGE, 36, Bytes::new().u32(1));
    let error = file.decode().unwrap_err();
    assert_eq!(error.kind, ErrorKind::Limit);
}

// ----- paths -----

fn path_file(verbs: &[u8], points: u32) -> File {
    let mut file = File::minimal();
    file.put(
        PATHS,
        16,
        Bytes::new()
            .u32(0)
            .u32(verbs.len() as u32)
            .u32(0)
            .u32(points),
    );
    file.put(PATH_VERBS, 1, Bytes(verbs.to_vec()));
    let coordinates: Vec<f32> = (0..points * 2).map(|value| value as f32).collect();
    file.put(PATH_POINTS, 8, Bytes::new().f32(&coordinates));
    file
}

#[test]
fn every_verb_is_read_with_its_points() {
    let list = path_file(&[0, 1, 2, 3, 4], 7).decode().unwrap();

    let path = list.paths[0];
    assert_eq!(
        path.verbs.of(&list.verbs),
        [
            Verb::MoveTo,
            Verb::LineTo,
            Verb::QuadTo,
            Verb::CubicTo,
            Verb::Close
        ]
    );
    assert_eq!(path.points.of(&list.points)[6], [12.0, 13.0]);
}

#[test]
fn verbs_that_do_not_match_the_points_are_malformed() {
    path_file(&[0, 1], 3).assert_error(ErrorKind::Decode, PATHS, 12);
    path_file(&[0, 3], 3).assert_error(ErrorKind::Decode, PATHS, 12);
}

#[test]
fn a_verb_sequence_that_is_not_canonical_is_malformed() {
    path_file(&[1], 1).assert_error(ErrorKind::Decode, PATH_VERBS, 0);
    path_file(&[0, 0, 1], 3).assert_error(ErrorKind::Decode, PATH_VERBS, 1);
    path_file(&[0, 4, 4], 1).assert_error(ErrorKind::Decode, PATH_VERBS, 2);
    path_file(&[0, 1, 0], 3).assert_error(ErrorKind::Decode, PATHS, 4);
    path_file(&[0, 5], 1).assert_error(ErrorKind::Decode, PATH_VERBS, 1);
}

#[test]
fn a_coordinate_that_is_not_finite_is_malformed() {
    for value in [f32::NAN, f32::INFINITY, f32::NEG_INFINITY] {
        let mut file = path_file(&[0, 1], 2);
        file.patch(PATH_POINTS, 12, Bytes::new().f32(&[value]));
        file.assert_error(ErrorKind::Decode, PATH_POINTS, 12);
    }
}

#[test]
fn path_ranges_that_do_not_tile_are_malformed() {
    let mut file = path_file(&[0, 1], 2);
    file.patch(PATHS, 0, Bytes::new().u32(1));
    file.assert_error(ErrorKind::Decode, PATHS, 0);

    let mut file = path_file(&[0, 1], 2);
    file.patch(PATHS, 4, Bytes::new().u32(u32::MAX));
    file.assert_error(ErrorKind::Decode, PATHS, 4);

    // A point that no path covers.
    let mut file = path_file(&[0, 1], 2);
    file.append(PATH_POINTS, Bytes::new().zeros(8));
    let error = file.decode().unwrap_err();
    assert_eq!(error.place, Place::Section(SectionKind::PathPoints));
}

// ----- strokes -----

fn dashed(dashes: &[f32]) -> File {
    let mut file = File::minimal();
    file.put(STROKES, 24, stroke(0, dashes.len() as u32));
    file.put(DASHES, 4, Bytes::new().f32(dashes));
    file
}

#[test]
fn a_stroke_is_read_field_by_field() {
    let mut file = dashed(&[3.0, 1.5]);
    file.patch(STROKES, 0, Bytes::new().f32(&[2.0, 4.0, -1.0]));
    file.patch(STROKES, 20, Bytes(vec![2, 1, 1]));
    let list = file.decode().unwrap();

    assert_eq!(
        list.strokes[0],
        Stroke {
            width: 2.0,
            miter_limit: 4.0,
            dash_offset: -1.0,
            dashes: Range { first: 0, count: 2 },
            cap: StrokeCap::Round,
            join: StrokeJoin::Round,
            caps_on_dashes: true,
        }
    );
    assert_eq!(list.dashes, [3.0, 1.5]);
}

#[test]
fn a_bad_stroke_is_malformed() {
    dashed(&[1.0]).assert_error(ErrorKind::Decode, STROKES, 16);
    dashed(&[1.0, 0.0]).assert_error(ErrorKind::Decode, DASHES, 4);
    dashed(&[f32::MAX, f32::MAX]).assert_error(ErrorKind::Decode, STROKES, 12);
    for (at, bytes) in [
        (0, Bytes::new().f32(&[-1.0])),
        (4, Bytes::new().f32(&[0.5])),
        (8, Bytes::new().f32(&[f32::NAN])),
        (20, Bytes(vec![3])),
        (21, Bytes(vec![3])),
        (22, Bytes(vec![2])),
        (23, Bytes(vec![1])),
    ] {
        let mut file = dashed(&[1.0, 1.0]);
        file.patch(STROKES, at, bytes);
        file.assert_error(ErrorKind::Decode, STROKES, at as u64);
    }
}

// ----- paints -----

fn paint_file(paint: Bytes, stops: &[f32]) -> File {
    let mut file = File::full();
    file.put(PAINTS, 80, paint);
    let stops = stops.iter().flat_map(|offset| stop(*offset).0).collect();
    file.put(GRADIENT_STOPS, 20, Bytes(stops));
    file
}

const G: [f32; 8] = [1.0, 2.0, 3.0, 4.0, 5.0, 6.0, 7.0, 8.0];
const G4: [f32; 8] = [1.0, 2.0, 3.0, 4.0, 0.0, 0.0, 0.0, 0.0];

const fn gradient(extend: ExtendMode, space: GradientSpace, alpha: AlphaInterpolation) -> Gradient {
    Gradient {
        stops: Range { first: 0, count: 2 },
        extend,
        space,
        alpha,
    }
}

#[test]
fn every_paint_kind_is_read_field_by_field() {
    let modes = [2, 1, 1, 0, 0, 0];
    let radial = [1.0, 2.0, 3.0, 4.0, 5.0, 6.0, 0.0, 0.0];
    let scaled = [2.0, 3.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0];
    let full = gradient(
        ExtendMode::Reflect,
        GradientSpace::LinearSrgb,
        AlphaInterpolation::Straight,
    );
    let pad = gradient(
        ExtendMode::Pad,
        GradientSpace::LinearSrgb,
        AlphaInterpolation::Straight,
    );
    let cases = [
        (
            solid([0.1, 0.2, 0.3, 0.4]),
            PaintSource::Solid([0.1, 0.2, 0.3, 0.4]),
        ),
        (
            paint(1, modes, (0, 2), 0, G4),
            PaintSource::Linear {
                start: [1.0, 2.0],
                end: [3.0, 4.0],
                gradient: full,
            },
        ),
        (
            paint(2, modes, (0, 2), 0, radial),
            PaintSource::Radial {
                focal_center: [1.0, 2.0],
                center: [3.0, 4.0],
                focal_radius: 5.0,
                radius: 6.0,
                gradient: full,
            },
        ),
        (
            paint(3, [0, 1, 1, 0, 0, 0], (0, 2), 0, G),
            PaintSource::Rect {
                focus: [1.0, 2.0, 3.0, 4.0],
                bounds: [5.0, 6.0, 7.0, 8.0],
                gradient: pad,
            },
        ),
        (
            paint(4, [0, 1, 1, 0, 0, 0], (0, 2), 0, G4),
            PaintSource::Shape {
                boundary: 0,
                focus: [1.0, 2.0, 3.0, 4.0],
                gradient: pad,
            },
        ),
        (
            paint(5, [0; 6], (0, 0), 0, G4),
            PaintSource::Pattern {
                tile: Tile::SubList(0),
                rect: [1.0, 2.0, 3.0, 4.0],
            },
        ),
        (
            paint(5, [0, 0, 0, 0, 0, 1], (0, 0), 0, G4),
            PaintSource::Pattern {
                tile: Tile::Image(0),
                rect: [1.0, 2.0, 3.0, 4.0],
            },
        ),
        (
            paint(6, [0, 0, 0, 3, 5, 0], (0, 0), 0, scaled),
            PaintSource::Image {
                image: 0,
                tile_mode: ImageTileMode::FlipY,
                alignment: Alignment::Right,
                scale: [2.0, 3.0],
            },
        ),
    ];
    for (record, expected) in cases {
        let kind = record.0[0];
        let stops: &[f32] = if (1..=4).contains(&kind) {
            &[0.0, 1.0]
        } else {
            &[]
        };
        let list = paint_file(record, stops).decode().unwrap();
        assert_eq!(list.paints[0].source, expected);
        assert_eq!(list.paints[0].transform, IDENTITY);
        assert_eq!(list.paints[0].kind().value(), kind);
        assert!(list.features.has_paint(list.paints[0].kind()));
    }
}

#[test]
fn an_unknown_paint_kind_or_enum_depends_on_the_minor_version() {
    for (at, value) in [(0, 7), (0, 255), (1, 3), (2, 2), (3, 2)] {
        let mut file = paint_file(paint(1, [0; 6], (0, 1), 0, G4), &[0.5]);
        file.patch(PAINTS, at, Bytes(vec![value]));
        file.assert_error(ErrorKind::Decode, PAINTS, at as u64);
        file.minor = KNOWN_MINOR + 1;
        file.assert_error(ErrorKind::Unsupported, PAINTS, at as u64);
    }
}

#[test]
fn bad_gradient_stops_are_malformed() {
    let linear = |count| paint(1, [0; 6], (0, count), 0, G4);
    paint_file(linear(0), &[]).assert_error(ErrorKind::Decode, PAINTS, 12);
    paint_file(linear(3), &[0.0, 0.8, 0.7]).assert_error(ErrorKind::Decode, GRADIENT_STOPS, 40);
    paint_file(linear(1), &[1.5]).assert_error(ErrorKind::Decode, GRADIENT_STOPS, 0);
    paint_file(linear(2), &[0.0]).assert_error(ErrorKind::Decode, PAINTS, 12);
}

#[test]
fn a_dangling_or_unused_paint_field_is_malformed() {
    paint_file(paint(4, [0; 6], (0, 1), 1, G4), &[0.0]).assert_error(ErrorKind::Decode, PAINTS, 16);
    paint_file(paint(5, [0; 6], (0, 0), 1, G4), &[]).assert_error(ErrorKind::Decode, PAINTS, 16);
    paint_file(paint(5, [0, 0, 0, 0, 0, 1], (0, 0), NONE, G4), &[]).assert_error(
        ErrorKind::Decode,
        PAINTS,
        16,
    );
    // The first byte of 5.0 that is not 0 is its third.
    paint_file(paint(5, [0; 6], (0, 0), 0, G), &[]).assert_error(ErrorKind::Decode, PAINTS, 66);
    paint_file(paint(5, [0; 6], (0, 0), 0, [0.0; 8]), &[]).assert_error(
        ErrorKind::Decode,
        PAINTS,
        56,
    );
    let mut file = paint_file(solid([0.0; 4]), &[]);
    file.patch(PAINTS, 24, Bytes(vec![1]));
    file.assert_error(ErrorKind::Decode, PAINTS, 24);
}

// ----- memory -----

thread_local! {
    static ALLOWED: Cell<usize> = const { Cell::new(usize::MAX) };
}

/// Refuses the allocations of a thread after a number of them.
struct Failing;

fn refuse() -> bool {
    ALLOWED.with(|allowed| match allowed.get() {
        usize::MAX => false,
        0 => true,
        left => {
            allowed.set(left - 1);
            false
        }
    })
}

// SAFETY: every call goes to the system allocator unchanged or returns null, which means failure.
unsafe impl GlobalAlloc for Failing {
    unsafe fn alloc(&self, layout: Layout) -> *mut u8 {
        if refuse() {
            return core::ptr::null_mut();
        }
        // SAFETY: the caller keeps the contract of `alloc`.
        unsafe { System.alloc(layout) }
    }

    unsafe fn dealloc(&self, pointer: *mut u8, layout: Layout) {
        // SAFETY: the pointer came from `System` with this layout.
        unsafe { System.dealloc(pointer, layout) }
    }
}

#[global_allocator]
static ALLOCATOR: Failing = Failing;

#[test]
fn a_failed_allocation_is_out_of_memory_wherever_it_happens() {
    let mut file = File::full();
    file.streams(&[draw_list(0)], &[&[fill_path(0, 0)]]);
    let bytes = file.bytes();
    let mut failures = 0;
    loop {
        ALLOWED.with(|allowed| allowed.set(failures));
        let result = ps_dl::decode(&bytes, &DecodeLimits::default());
        ALLOWED.with(|allowed| allowed.set(usize::MAX));
        match result {
            Ok(_) => break,
            Err(error) => assert_eq!(error.kind, ErrorKind::OutOfMemory, "{error}"),
        }
        failures += 1;
    }
    assert!(failures > 15, "{failures} allocations");
}

#[test]
fn the_memory_budget_counts_what_was_in_use() {
    let mut file = path_file(&[0; 0], 0);
    file.put(PATHS, 16, Bytes::new().zeros(16 * 1000));
    let limits = |used| DecodeLimits {
        memory_used_bytes: used,
        memory_budget_bytes: 20_000,
        ..DecodeLimits::default()
    };
    assert!(ps_dl::decode(&file.bytes(), &limits(4000)).is_ok());
    // 1000 paths of 16 bytes.
    let error = ps_dl::decode(&file.bytes(), &limits(4001)).unwrap_err();
    assert_eq!(error.kind, ErrorKind::Limit);
    assert!(
        error
            .to_string()
            .starts_with("memory_budget_bytes: requested 20001, allowed 20000"),
        "{error}"
    );
}
