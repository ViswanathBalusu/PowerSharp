//! Rectangular gradients (T26.07.03, FR-RAS-134): the `rect` lines of `gradient-t.txt`.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

mod support;

use ps_geom::bounds::Rect;
use ps_paint::rect::RectGradient;
use ps_paint::space::PaintSpace;
use ps_raster::Budget;
use support::{cases, fixture, matrix, rect, ruler, shade, stops, table};

#[test]
fn every_rectangular_gradient_is_bit_exact() {
    let budget = Budget::new(1 << 24);
    let text = fixture("gradient-t.txt");
    let mut count = 0;
    for (fields, expected) in cases(&text, "gradient.") {
        if fields[17] != "rect" {
            continue;
        }
        let space = PaintSpace::new(&matrix(&fields[5..11]), &matrix(&fields[11..17])).unwrap();
        let gradient = RectGradient::new(&rect(&fields[18..22]), &rect(&fields[22..26]));
        let ruled = table(ruler(), "Srgb", "Premultiplied", &budget);
        let own = table(stops(fields[4]), fields[2], fields[3], &budget);
        let actual = [ruled, own].map(|table| shade(&gradient.shader(space, &table), 100));
        assert_eq!(actual.join(" "), expected, "{}", fields[0]);
        count += 1;
    }
    // The scenes have some too.
    assert!(count > 25, "{count}");
}

#[test]
fn a_focus_on_an_edge_has_the_last_color_beyond_it() {
    let bounds = Rect {
        x: 10.0,
        y: 20.0,
        width: 40.0,
        height: 30.0,
    };
    let focus = |x, y| Rect {
        x,
        y,
        width: 0.0,
        height: 0.0,
    };

    let left = RectGradient::new(&focus(10.0, 35.0), &bounds);
    let bottom = RectGradient::new(&focus(30.0, 50.0), &bounds);

    assert_eq!(left.parameter([10.0, 35.0]), 0.0);
    assert_eq!(left.parameter([30.0, 35.0]), 0.5);
    assert_eq!(left.parameter([9.0, 35.0]), 1.0);
    assert_eq!(bottom.parameter([30.0, 35.0]), 0.5);
    assert_eq!(bottom.parameter([30.0, 51.0]), 1.0);
}
