//! Gradients that follow a path (T26.07.04, FR-RAS-134): the `shape` lines of `gradient-t.txt`.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

mod support;

use ps_geom::matrix::Matrix;
use ps_paint::shape::{Placement, ShapeMap, ShapeScratch, ShapeShader, bounds_of, place};
use ps_raster::{Alone, Budget, Cancel, PixelBox, RasterError};
use support::{cases, fixture, matrix, path, rect, ruler, shade, table};

const SIDE: i32 = 64;

const SURFACE: PixelBox = PixelBox {
    left: 0,
    top: 0,
    right: SIDE,
    bottom: SIDE,
};

#[test]
fn every_shape_gradient_is_bit_exact() {
    let budget = Budget::new(1 << 26);
    let table = table(ruler(), "Srgb", "Premultiplied", &budget);
    let mut scratch = ShapeScratch::new();
    let text = fixture("gradient-t.txt");
    let cases = cases(&text, "shape.");
    assert_eq!(cases.len(), 36);
    let before = budget.used();
    for (fields, expected) in cases {
        let to_device = matrix(&fields[1..7]);
        let focus = rect(&fields[7..11]);
        let path = path(&fields[11..]);
        let (bounds, is_empty) = bounds_of(path.iter().copied());
        let Placement::Pixels(pixels) = place(&bounds, is_empty, &to_device, 1 << 28) else {
            panic!("{}", fields[0]);
        };
        let mut map = ShapeMap::new(
            &focus,
            path,
            &to_device,
            &pixels,
            &SURFACE,
            &mut scratch,
            (&budget, &Alone, Cancel::NEVER),
        )
        .unwrap()
        .unwrap();
        let shader = ShapeShader {
            map: &map,
            table: &table,
        };
        assert_eq!(shade(&shader, SIDE as u32), expected, "{}", fields[0]);
        map.release(&budget);
    }
    scratch.release(&budget);
    assert_eq!(budget.used(), before);
}

#[test]
fn a_path_too_far_away_or_too_large_is_refused() {
    let to_device = Matrix::IDENTITY;
    let square = |x: f32, side: f32| rect_at(x, side);

    let place = |x, side, most| place(&square(x, side), false, &to_device, most);

    assert_eq!(place(0.0, 16_382.0, 1 << 30), pixels(-1, 16_383));
    assert_eq!(place(0.0, 16_383.0, 1 << 30), Placement::TooLarge);
    assert_eq!(place(2e9, 10.0, 1 << 30), Placement::TooLarge);
    assert_eq!(place(0.0, 98.0, 9_999), Placement::TooLarge);
    assert_eq!(place(0.0, 98.0, 10_000), pixels(-1, 99));
    assert_eq!(place(f32::NAN, 1.0, 1 << 30), Placement::NotFinite);
}

fn rect_at(at: f32, side: f32) -> ps_geom::bounds::Rect {
    ps_geom::bounds::Rect {
        x: at,
        y: at,
        width: side,
        height: side,
    }
}

fn pixels(from: i32, to: i32) -> Placement {
    Placement::Pixels(PixelBox {
        left: from,
        top: from,
        right: to,
        bottom: to,
    })
}

#[test]
fn a_refused_buffer_leaves_nothing_reserved() {
    let budget = Budget::new(20_000);
    let mut scratch = ShapeScratch::new();
    let text = fixture("gradient-t.txt");
    let cases = cases(&text, "shape.0 ");
    let fields = &cases[0].0;

    let map = ShapeMap::new(
        &rect(&fields[7..11]),
        path(&fields[11..]),
        &matrix(&fields[1..7]),
        &SURFACE,
        &SURFACE,
        &mut scratch,
        (&budget, &Alone, Cancel::NEVER),
    );

    assert!(matches!(map, Err(RasterError::Budget(_))));
    scratch.release(&budget);
    assert_eq!(budget.used(), 0);
}
