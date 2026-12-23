//! Color tables (T26.07.01, FR-RAS-135, FR-RAS-136): `gradient-lut.txt` has the tables of the managed rasterizer.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

mod support;

use ps_paint::lut::{GradientTable, Interpolation, LAST_INDEX, SIZE, Stop, index_of};
use ps_raster::Budget;
use support::{cases, fixture, interpolation, stops, sum_pixels};

const SRGB: Interpolation = Interpolation {
    linear: false,
    premultiplied: true,
};

fn hex(pixel: [u8; 4]) -> String {
    pixel.iter().map(|value| format!("{value:02x}")).collect()
}

#[test]
fn every_table_is_bit_exact() {
    let budget = Budget::new(1 << 24);
    let text = fixture("gradient-lut.txt");
    let cases = cases(&text, "lut.");
    assert_eq!(cases.len(), 400);
    for (fields, expected) in cases {
        let mode = interpolation(fields[1], fields[2]);
        let table = GradientTable::new(stops(fields[3]), mode, &budget).unwrap();
        let entries = table.entries();
        assert_eq!(entries.len(), SIZE);
        let first = hex(table.at(0));
        let last = hex(table.at(LAST_INDEX));
        let actual = format!("{first} {last} {}", sum_pixels(&entries.concat()));
        assert_eq!(actual, expected, "{} {mode:?}", fields[0]);
        table.release(&budget);
    }
    assert_eq!(budget.used(), 0);
}

#[test]
fn a_single_stop_is_one_color() {
    let budget = Budget::new(1 << 20);
    let stop = Stop {
        offset: 0.5,
        color: [1.0, 0.0, 0.0, 1.0],
    };

    let table = GradientTable::new([stop], SRGB, &budget).unwrap();

    assert!(
        table
            .entries()
            .iter()
            .all(|&entry| entry == [255, 0, 0, 255])
    );
}

#[test]
fn the_later_of_two_stops_at_an_offset_holds_from_there() {
    let budget = Budget::new(1 << 20);
    let stops = [
        (0.0, [1.0, 0.0, 0.0, 1.0]),
        (0.5, [1.0, 0.0, 0.0, 1.0]),
        (0.5, [0.0, 0.0, 1.0, 1.0]),
        (1.0, [0.0, 0.0, 1.0, 1.0]),
    ]
    .map(|(offset, color)| Stop { offset, color });

    let table = GradientTable::new(stops, SRGB, &budget).unwrap();

    // 511 / 1023 is below one half and 512 / 1023 above it.
    assert_eq!(table.at(511), [255, 0, 0, 255]);
    assert_eq!(table.at(512), [0, 0, 255, 255]);
}

#[test]
fn a_parameter_finds_the_nearest_entry() {
    for (t, index) in [
        (f32::NAN, 0),
        (-1.0, 0),
        (0.0, 0),
        (0.4 / 1023.0, 0),
        (0.6 / 1023.0, 1),
        (0.5, 512),
        (1.0, 1023),
        (f32::INFINITY, 1023),
    ] {
        assert_eq!(index_of(t), index, "{t}");
    }
}
