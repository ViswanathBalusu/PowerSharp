//! Strokes with far more dashes than the picture shows (T25.15.05, FR-RAS-381): the pixels are those of the outline of every
//! dash, and an outline without the dashes outside is not used again elsewhere.
#![allow(
    dead_code,
    clippy::unwrap_used,
    clippy::indexing_slicing,
    clippy::panic,
    reason = "a helper of a test fails the test"
)]
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]

mod page;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use page::draw_with;
use ps_compose::Scratch;
use ps_dl::{DisplayList, StrokeCap, StrokeJoin};
use ps_geom::budget::Budget;
use ps_geom::dash::DashPattern;
use ps_geom::matrix::Matrix;
use ps_geom::path::Segment;
use ps_geom::stroke::{
    DashStyle, Hairline, LineCap, LineJoin, Outline, StrokeStyle, Stroker, stroke_tolerance,
};
use ps_raster::Alone;
use ps_raster::hairline::thin_width;
use support::{Bytes, DASHES, File, PATH_POINTS, PATH_VERBS, PATHS, STROKES, op};

const SIDE: u32 = 100;

/// The path of the tests of the stroker, 9,600 points long, under a style.
fn list(width: f32, join_and_cap: [u8; 2], offset: f32, is_closed: bool) -> DisplayList {
    let mut points = vec![-20.0, 3.0];
    for row in 0..8_u8 {
        let x = if row % 2 == 0 { 1210.0 } else { -12.0 };
        points.extend([x, 8.0 + (f32::from(row) * 12.0)]);
    }
    let mut verbs = vec![0, 1, 1, 1, 1, 1, 1, 1, 1];
    if is_closed {
        verbs.push(4);
    }
    let mut file = File::full();
    let counts = Bytes::new().u32(0).u32(verbs.len() as u32).u32(0).u32(9);
    file.put(PATHS, 16, counts);
    file.put(PATH_VERBS, 1, Bytes(verbs));
    file.put(PATH_POINTS, 8, Bytes::new().f32(&points));
    file.put(support::GLYPH_OUTLINES, 24, Bytes::new().zeros(24));
    file.put(DASHES, 4, Bytes::new().f32(&[1.7, 0.9]));
    let [join, cap] = join_and_cap;
    let stroke = Bytes::new().f32(&[width, 10.0, offset]).u32(0).u32(2);
    file.put(STROKES, 24, stroke.u8(cap).u8(join).u8(1).u8(0));
    file.streams(&[op(9).u32(0).u32(0).u32(0)], &[&[]]);
    file.decode().unwrap()
}

fn draw(list: &DisplayList, transform: [f32; 6], scratch: &mut Scratch) -> Vec<u8> {
    let size = [SIDE, SIDE];
    draw_with(&Alone, list, Matrix(transform), size, scratch, None, None).unwrap()
}

/// A list that fills the outline of every dash, made as the stroke command makes it but without a clip, and the transform to
/// draw it with. The surface is that of the stroke: on a wider one the edges that leave the picture are cut elsewhere, which
/// changes its last column by a level, with dashes left out or not.
fn every_dash(list: &DisplayList, transform: [f32; 6]) -> (DisplayList, [f32; 6]) {
    let budget = Budget::new(1 << 28);
    let stroke = &list.strokes[0];
    let device = Matrix(transform);
    let tolerance = stroke_tolerance(&device).unwrap();
    let dash = DashStyle {
        pattern: DashPattern::new(stroke.dashes.of(&list.dashes), stroke.dash_offset).unwrap(),
        caps_on_dashes: stroke.caps_on_dashes,
        clip: None,
    };
    let path = list.segments(&list.paths[0]);
    let (mut stroker, mut outline) = (Stroker::new(), Outline::new());
    let has_left_out = if stroke.width == 0.0 {
        let hairline = Hairline {
            transform: device,
            miter_limit: stroke.miter_limit,
            dash: Some(&dash),
            tolerance,
        };
        stroker.hairline(path, &hairline, &mut outline, &budget)
    } else {
        let style = StrokeStyle {
            width: thin_width(stroke.width, &device).unwrap_or(stroke.width),
            join: match stroke.join {
                StrokeJoin::Miter => LineJoin::Miter,
                StrokeJoin::Round => LineJoin::Round,
                StrokeJoin::Bevel => LineJoin::Bevel,
            },
            cap: match stroke.cap {
                StrokeCap::Flat => LineCap::Flat,
                StrokeCap::Square => LineCap::Square,
                StrokeCap::Round => LineCap::Round,
            },
            miter_limit: stroke.miter_limit,
        };
        stroker.stroke(path, &style, Some(&dash), tolerance, &mut outline, &budget)
    };
    assert!(!has_left_out.unwrap());
    assert!(
        outline.contours().len() > 3000,
        "{}",
        outline.contours().len()
    );

    let (mut verbs, mut points) = (Vec::new(), Vec::new());
    for segment in outline.segments() {
        match segment {
            Segment::MoveTo(point) => {
                verbs.push(0);
                points.extend(point);
            }
            Segment::LineTo(point) => {
                verbs.push(1);
                points.extend(point);
            }
            Segment::Close => verbs.push(4),
            _ => panic!("an outline has lines only"),
        }
    }
    let mut file = File::full();
    let counts = [0, verbs.len() as u32, 0, points.len() as u32 / 2];
    let counts = counts.into_iter().fold(Bytes::new(), Bytes::u32);
    file.put(PATHS, 16, counts);
    file.put(PATH_VERBS, 1, Bytes(verbs));
    file.put(PATH_POINTS, 8, Bytes::new().f32(&points));
    file.put(support::GLYPH_OUTLINES, 24, Bytes::new().zeros(24));
    file.streams(&[support::fill_path(0, 0)], &[&[]]);
    let place = if stroke.width == 0.0 {
        Matrix::IDENTITY.0
    } else {
        transform
    };
    (file.decode().unwrap(), place)
}

#[test]
fn the_pixels_are_those_of_every_dash() {
    // The same scratch: a part must not take the outline of another part.
    let mut scratch = Scratch::new();
    let mut inked = 0;
    for (width, join_and_cap, offset, is_closed) in [
        (2.0, [0, 0], 0.0, false),
        (2.0, [1, 1], 1.25, true),
        (3.0, [0, 2], -0.5, true),
        (1.5, [2, 2], 100.3, false),
        (0.4, [1, 1], 0.0, false),
        (0.0, [0, 0], 0.75, true),
    ] {
        let list = list(width, join_and_cap, offset, is_closed);
        for transform in [
            [1.0, 0.0, 0.0, 1.0, 0.0, 0.0],
            [1.1, 0.06, -0.4, 0.9, 43.3, -7.7],
            [1.0, 0.0, 0.0, 1.0, -611.7, 0.3],
        ] {
            let part = draw(&list, transform, &mut scratch);
            let (whole, place) = every_dash(&list, transform);
            let whole = draw(&whole, place, &mut Scratch::new());
            assert!(part == whole, "width {width}, {transform:?}");
            inked += part.iter().filter(|&&value| value != 0).count();
        }
    }
    assert!(inked > 1000);
}

/// The strokes of a page keep their outlines, which hold for every translation.
#[test]
fn a_moved_path_has_the_dashes_of_its_new_place() {
    let list = list(2.0, [1, 1], 0.0, false);
    let mut kept = Scratch::new();
    for left in [0.0, 613.0, 1150.0, 0.0] {
        let transform = [1.0, 0.0, 0.0, 1.0, -left, 0.0];

        let again = draw(&list, transform, &mut kept);

        assert!(again == draw(&list, transform, &mut Scratch::new()));
        assert!(again.iter().any(|&value| value != 0), "{left}");
    }
}
