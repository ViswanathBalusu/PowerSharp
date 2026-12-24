//! The dashes of a path that is much longer than the picture (T25.15.05, FR-RAS-381): those that cannot reach the drawn pixels
//! are left out before they are outlined, and the rest is the same as in the whole outline.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

use ps_geom::budget::Budget;
use ps_geom::dash::DashPattern;
use ps_geom::dash_clip::DashClip;
use ps_geom::matrix::Matrix;
use ps_geom::path::{Point, Segment};
use ps_geom::stroke::{
    DashStyle, Hairline, LineCap, LineJoin, Outline, StrokeError, StrokeStyle, Stroker,
};

const LENGTHS: [f32; 2] = [1.7, 0.9];
const TOLERANCE: f32 = 0.1;

/// Eight rows across the page with sharp turns: about 9,600 points long, 3,700 dashes.
fn zigzag(is_closed: bool) -> Vec<Segment> {
    let mut path = vec![Segment::MoveTo([-20.0, 3.0])];
    path.extend((0..8_u8).map(|row| {
        let x = if row % 2 == 0 { 1210.0 } else { -12.0 };
        Segment::LineTo([x, 8.0 + (f32::from(row) * 12.0)])
    }));
    if is_closed {
        path.push(Segment::Close);
    }
    path
}

fn style(cap: LineCap, join: LineJoin) -> StrokeStyle {
    StrokeStyle {
        width: 2.0,
        cap,
        join,
        miter_limit: 10.0,
    }
}

fn dash(offset: f32, clip: Option<DashClip>) -> DashStyle<'static> {
    DashStyle {
        pattern: DashPattern::new(&LENGTHS, offset).unwrap(),
        caps_on_dashes: true,
        clip,
    }
}

/// The contours of an outline.
fn contours(outline: &Outline) -> Vec<Vec<Point>> {
    let mut contours: Vec<Vec<Point>> = Vec::new();
    for segment in outline.segments() {
        match segment {
            Segment::MoveTo(point) => contours.push(vec![point]),
            Segment::LineTo(point) => contours.last_mut().unwrap().push(point),
            _ => {}
        }
    }
    contours
}

fn stroked(
    path: &[Segment],
    style: &StrokeStyle,
    dash: &DashStyle<'_>,
    budget: &Budget,
) -> Result<(Vec<Vec<Point>>, bool), StrokeError> {
    let (mut stroker, mut outline) = (Stroker::new(), Outline::new());
    let path = path.iter().copied();
    let result = stroker.stroke(path, style, Some(dash), TOLERANCE, &mut outline, budget);
    let contours = contours(&outline);
    stroker.release(budget);
    outline.release(budget);
    assert_eq!(budget.used(), 0);
    result.map(|has_left_out| (contours, has_left_out))
}

#[test]
fn the_dashes_that_are_kept_are_those_of_the_whole_path() {
    let budget = Budget::new(1 << 28);
    let window = [600.0, 40.0, 640.0, 60.0];
    for (cap, join, offset, is_closed) in [
        (LineCap::Flat, LineJoin::Miter, 0.0, false),
        (LineCap::Round, LineJoin::Round, 0.3, true),
        (LineCap::Square, LineJoin::Bevel, -0.5, true),
        (LineCap::Square, LineJoin::Miter, 100.3, false),
    ] {
        let (path, style) = (zigzag(is_closed), style(cap, join));
        let (whole, whole_left_out) = stroked(&path, &style, &dash(offset, None), &budget).unwrap();
        let clip = Some(DashClip::new(window));
        let (part, part_left_out) = stroked(&path, &style, &dash(offset, clip), &budget).unwrap();

        assert!(!whole_left_out && part_left_out);
        assert!(!part.is_empty() && part.len() < whole.len() / 10);
        // In the same order, with the same points.
        let mut rest = whole.iter();
        assert!(
            part.iter()
                .all(|contour| rest.any(|whole| whole == contour))
        );
        // Nothing that touches the window is missing.
        let touches = |contour: &&Vec<Point>| {
            let side = |axis: usize, low: f32, high: f32| {
                contour.iter().any(|point| point[axis] >= low)
                    && contour.iter().any(|point| point[axis] <= high)
            };
            side(0, 600.0, 640.0) && side(1, 40.0, 60.0)
        };
        let expected: Vec<_> = whole.iter().filter(touches).collect();
        assert!(expected.len() > 10);
        assert_eq!(part.iter().filter(touches).collect::<Vec<_>>(), expected);
    }
}

#[test]
fn a_hairline_leaves_dashes_out() {
    let budget = Budget::new(1 << 28);
    let mut stroker = Stroker::new();
    let mut outline = Outline::new();
    let mut count = |clip| {
        let dash = dash(0.0, clip);
        let hairline = Hairline {
            transform: Matrix::IDENTITY,
            miter_limit: 4.0,
            dash: Some(&dash),
            tolerance: TOLERANCE,
        };
        let path = zigzag(false);
        let result = stroker.hairline(path.iter().copied(), &hairline, &mut outline, &budget);
        (contours(&outline).len(), result.unwrap())
    };

    let whole = count(None);
    let part = count(DashClip::of_pixels(
        [0, 0, 100, 100],
        5.0,
        &Matrix::IDENTITY,
    ));

    assert!(!whole.1 && part.1);
    assert!(part.0 > 0 && part.0 < whole.0 / 5, "{part:?} of {whole:?}");
}

/// The outline of a short path can be used again where the path is moved.
#[test]
fn a_short_path_keeps_every_dash() {
    let budget = Budget::new(1 << 28);
    let path = [Segment::MoveTo([0.0, 5.0]), Segment::LineTo([500.0, 5.0])];
    let style = style(LineCap::Flat, LineJoin::Round);
    let clip = Some(DashClip::new([0.0, 0.0, 10.0, 10.0]));

    let part = stroked(&path, &style, &dash(0.0, clip), &budget).unwrap();

    assert!(!part.1);
    let whole = stroked(&path, &style, &dash(0.0, None), &budget).unwrap();
    assert_eq!(part, whole);
}

/// Nearly the most dashes that a subpath may have, under a budget that the dashes of the picture alone need.
#[test]
fn a_million_dashes_need_the_memory_of_the_picture() {
    const LIMIT: u64 = 256 << 10;
    let end = 0.99e6 * (LENGTHS[0] + LENGTHS[1]);
    let path = [Segment::MoveTo([0.0, 5.0]), Segment::LineTo([end, 5.0])];
    let style = style(LineCap::Round, LineJoin::Round);
    let clip = Some(DashClip::new([1000.0, 0.0, 1100.0, 10.0]));

    let (part, has_left_out) =
        stroked(&path, &style, &dash(0.0, clip), &Budget::new(LIMIT)).unwrap();

    assert!(has_left_out);
    assert!((38..48).contains(&part.len()), "{}", part.len());
    // Every dash takes more than the budget, and more than 256 times as much.
    for limit in [LIMIT, 256 * LIMIT] {
        let whole = stroked(&path, &style, &dash(0.0, None), &Budget::new(limit));
        assert!(matches!(whole, Err(StrokeError::Budget(_))));
    }
}
