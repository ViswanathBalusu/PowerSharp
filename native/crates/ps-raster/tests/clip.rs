//! The clip stack (T26.05.05, FR-RAS-070 to FR-RAS-074): `clip.txt` has nested path and glyph clips with the coverage that
//! the managed clip stack leaves after each of them.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

use core::sync::atomic::AtomicI32;

use ps_geom::matrix::Matrix;
use ps_geom::path::Segment;
use ps_raster::{
    Alone, Budget, BudgetError, Cancel, ClipStack, FillRule, PathCoverage, PixelBox, RasterError,
};

const SIZE: usize = 16;
const FNV_OFFSET: u64 = 0xCBF2_9CE4_8422_2325;

type Path = Vec<Segment>;
type Stack<'a> = ClipStack<'a, Path>;

fn floats(fields: &[&str]) -> Vec<f32> {
    fields
        .iter()
        .map(|field| f32::from_bits(u32::from_str_radix(field, 16).unwrap()))
        .collect()
}

fn matrix(fields: &[&str]) -> Matrix {
    Matrix(floats(fields).try_into().unwrap())
}

fn path(fields: &[&str]) -> Path {
    let mut segments = Vec::new();
    let mut rest = fields;
    while let Some((&verb, after)) = rest.split_first() {
        let count = "ZMLQC".find(verb).unwrap();
        let count = if count == 0 { 0 } else { count.max(2) - 1 };
        let (points, after) = after.split_at(2 * count);
        let p: Vec<[f32; 2]> = floats(points).chunks(2).map(|p| [p[0], p[1]]).collect();
        segments.push(match verb {
            "M" => Segment::MoveTo(p[0]),
            "L" => Segment::LineTo(p[0]),
            "Q" => Segment::QuadTo(p[0], p[1]),
            "C" => Segment::CubicTo(p[0], p[1], p[2]),
            _ => Segment::Close,
        });
        rest = after;
    }
    segments
}

fn push(stack: &mut Stack<'_>, transform: &Matrix, input: &str) {
    if let Some(glyphs) = input.strip_prefix("glyphs ") {
        let glyphs = glyphs.split(" / ").map(|glyph| {
            let fields: Vec<&str> = glyph.split(' ').collect();
            (matrix(&fields[..6]), path(&fields[6..]))
        });
        stack.push_glyphs(glyphs, transform).unwrap();
        return;
    }
    let fields: Vec<&str> = input.split(' ').collect();
    let rule = if fields[0] == "nonzero" {
        FillRule::NonZero
    } else {
        FillRule::EvenOdd
    };
    stack
        .push_path(path(&fields[2..]), transform, rule, fields[1] == "area")
        .unwrap();
}

/// The coverage of every pixel of the surface.
fn coverage(stack: &mut Stack<'_>, scratch: &mut PathCoverage) -> Vec<u8> {
    let mut surface = vec![0; SIZE * SIZE];
    if !stack.resolve(scratch, true, &Alone, Cancel::NEVER).unwrap() {
        return surface;
    }
    let pixels = stack.pixels();
    for y in pixels.top..pixels.bottom {
        for x in pixels.left..pixels.right {
            surface[y as usize * SIZE + x as usize] = stack.mask().map_or(255, |mask| {
                mask.row(y).unwrap()[(x - mask.pixels().left) as usize]
            });
        }
    }
    surface
}

fn describe(coverage: &[u8], is_listed: bool) -> String {
    if !is_listed {
        let sum = coverage.iter().fold(FNV_OFFSET, |hash, &byte| {
            (hash ^ u64::from(byte)).wrapping_mul(0x100_0000_01B3)
        });
        return format!("{sum:016x}");
    }
    let rows: Vec<String> = coverage
        .chunks(SIZE)
        .map(|row| row.iter().map(|value| format!("{value:02x}")).collect())
        .collect();
    rows.join(" ")
}

#[test]
fn every_scene_is_bit_exact_after_each_push_and_pop() {
    let file = concat!(
        env!("CARGO_MANIFEST_DIR"),
        "/../../tests/fixtures/kernels/clip.txt"
    );
    let cases = std::fs::read_to_string(file).unwrap();
    let budget = Budget::new(1 << 26);
    let mut scratch = PathCoverage::new();
    let mut lines = cases.lines().peekable();
    let mut scenes = 0;
    while let Some(line) = lines.next() {
        let (id, transform) = line.split_once(' ').unwrap();
        assert_eq!(id, format!("scene.{scenes}"));
        let transform = matrix(&transform.split(' ').collect::<Vec<_>>());
        let mut stack = Stack::new(&budget, SIZE as u32, SIZE as u32);
        // Without a draw between the pushes, as the generator does; its masks are built together.
        let mut lazy = Stack::new(&budget, SIZE as u32, SIZE as u32);
        let mut expected = vec![vec![255; SIZE * SIZE]];
        while let Some(line) = lines.next_if(|line| line.starts_with("clip.")) {
            let (left, output) = line.split_once(" => ").unwrap();
            let (_, input) = left.split_once(' ').unwrap();
            push(&mut stack, &transform, input);
            push(&mut lazy, &transform, input);
            let actual = coverage(&mut stack, &mut scratch);
            assert_eq!(describe(&actual, output.len() > 16), output, "{line}");
            expected.push(actual);
        }
        assert_eq!(coverage(&mut lazy, &mut scratch), *expected.last().unwrap());
        while let Some(before) = expected.pop() {
            assert_eq!(stack.depth(), expected.len());
            assert_eq!(coverage(&mut stack, &mut scratch), before, "{id}");
            assert_eq!(coverage(&mut lazy, &mut scratch), before, "{id}");
            stack.pop();
            lazy.pop();
        }
        scenes += 1;
    }
    assert_eq!(scenes, 52);
    scratch.release(&budget);
    assert_eq!(budget.used(), 0, "every mask is given back");
}

fn polygon(points: &[[f32; 2]]) -> Path {
    let mut path = vec![Segment::MoveTo(points[0])];
    path.extend(points[1..].iter().copied().map(Segment::LineTo));
    path.push(Segment::Close);
    path
}

fn rect(left: f32, top: f32, right: f32, bottom: f32) -> Path {
    polygon(&[[left, top], [right, top], [right, bottom], [left, bottom]])
}

fn area(stack: &mut Stack<'_>, path: Path, transform: &Matrix) {
    stack
        .push_path(path, transform, FillRule::NonZero, true)
        .unwrap();
}

fn pixels(left: i32, top: i32, right: i32, bottom: i32) -> PixelBox {
    PixelBox {
        left,
        top,
        right,
        bottom,
    }
}

#[test]
fn rectangles_on_whole_pixels_need_no_mask() {
    let budget = Budget::new(1 << 20);
    let mut scratch = PathCoverage::new();
    let mut stack = Stack::new(&budget, 100, 100);
    // A quarter turn with a scale of 1/2.
    let turned = Matrix([0.0, 0.5, -0.5, 0.0, 60.0, 0.0]);
    let mut open = rect(20.0, 10.0, 100.0, 90.0);
    open.pop();
    open.push(Segment::LineTo([20.0, 10.0]));

    area(&mut stack, open, &turned);
    assert_eq!(stack.pixels(), pixels(15, 10, 55, 50));
    area(&mut stack, rect(-9.0, -9.0, 30.0, 40.0), &Matrix::IDENTITY);
    assert_eq!(stack.pixels(), pixels(15, 10, 30, 40));

    assert!(
        stack
            .resolve(&mut scratch, true, &Alone, Cancel::NEVER)
            .unwrap()
    );
    assert!(stack.mask().is_none());
    assert_eq!(stack.mask_count(), 0);

    // A rectangle within a mask shares it.
    area(&mut stack, rect(16.5, 11.0, 29.0, 39.0), &Matrix::IDENTITY);
    area(&mut stack, rect(20.0, 20.0, 25.0, 25.0), &Matrix::IDENTITY);
    assert!(
        stack
            .resolve(&mut scratch, true, &Alone, Cancel::NEVER)
            .unwrap()
    );
    assert_eq!(stack.mask_count(), 1);
    assert_eq!(stack.pixels(), pixels(20, 20, 25, 25));
    assert_eq!(*stack.mask().unwrap().pixels(), pixels(16, 11, 29, 39));
}

#[test]
fn masks_are_built_by_the_first_draw_and_paid_for() {
    let budget = Budget::new(1 << 20);
    let mut scratch = PathCoverage::new();
    let mut stack = Stack::new(&budget, 200, 200);
    let triangle = polygon(&[[10.0, 10.0], [110.0, 10.0], [10.0, 110.0]]);
    area(&mut stack, triangle, &Matrix::IDENTITY);
    let used = budget.used();
    assert_eq!(stack.mask_count(), 0);

    assert!(
        stack
            .resolve(&mut scratch, true, &Alone, Cancel::NEVER)
            .unwrap()
    );
    scratch.release(&budget);
    // The box of the path, not the surface.
    assert_eq!(budget.used() - used, 100 * 100);

    stack.pop();
    assert_eq!(budget.used(), used);
    assert!(
        stack
            .resolve(&mut scratch, true, &Alone, Cancel::NEVER)
            .unwrap()
    );
    assert_eq!((stack.depth(), stack.pixels()), (0, pixels(0, 0, 200, 200)));
}

#[test]
fn a_refused_mask_and_a_cancelled_call_end_the_build() {
    let budget = Budget::new(1 << 18);
    let mut scratch = PathCoverage::new();
    let mut stack = Stack::new(&budget, 1000, 1000);
    let triangle = polygon(&[[0.0, 0.0], [1000.0, 0.0], [0.0, 1000.0]]);
    area(&mut stack, triangle, &Matrix::IDENTITY);

    let refused = stack.resolve(&mut scratch, true, &Alone, Cancel::NEVER);
    let flag = AtomicI32::new(1);
    let cancelled = stack.resolve(&mut scratch, true, &Alone, Cancel::new(&flag));

    assert!(matches!(
        refused,
        Err(RasterError::Budget(BudgetError::Limit { .. }))
    ));
    assert_eq!(cancelled, Err(RasterError::Cancelled));
}

#[test]
fn clips_that_cannot_be_placed_leave_nothing_until_they_are_popped() {
    let budget = Budget::new(1 << 20);
    let mut scratch = PathCoverage::new();
    let mut stack = Stack::new(&budget, 100, 100);
    let huge = Matrix([f32::MAX, 0.0, 0.0, f32::MAX, 0.0, 0.0]);
    let infinite = Matrix([f32::INFINITY, 0.0, 0.0, 1.0, 0.0, 0.0]);
    let square = || rect(1.5, 1.0, 9.0, 9.0);
    // Glyphs of no size, and a run without glyphs.
    let flat = Matrix([0.0; 6]);
    let glyphs = |stack: &mut Stack<'_>, glyphs: Vec<(Matrix, Path)>| {
        stack.push_glyphs(glyphs, &Matrix::IDENTITY).unwrap();
    };

    for case in 0..5 {
        match case {
            0 => area(&mut stack, square(), &huge),
            1 => area(&mut stack, square(), &infinite),
            2 => area(&mut stack, Vec::new(), &Matrix::IDENTITY),
            3 => glyphs(&mut stack, vec![(flat, square())]),
            _ => glyphs(&mut stack, Vec::new()),
        }
        area(&mut stack, square(), &Matrix::IDENTITY);
        assert!(stack.is_empty(), "{case}");
        assert!(
            !stack
                .resolve(&mut scratch, true, &Alone, Cancel::NEVER)
                .unwrap()
        );
        assert_eq!(stack.mask_count(), 0);
        stack.pop();
        stack.pop();
        assert!(!stack.is_empty());
    }
}
