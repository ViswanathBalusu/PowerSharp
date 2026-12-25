//! Sampling (T26.08.01, FR-RAS-172, FR-RAS-174): the `sample` lines of `sampling.txt` have the pixels of the managed samplers.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "../../ps-geom/tests/support/mod.rs"]
mod support;

use ps_geom::bounds::Rect;
use ps_geom::matrix::Matrix;
use ps_image::sample::target_size;
use ps_image::{Axis, Mapping, Outside, Sampling, Texels};
use ps_raster::ImageRef;
use support::{cases, fixture, floats, numbers, sum_pixels, texture};

const SIDE: i32 = 48;

#[test]
fn every_mode_is_bit_exact() {
    let text = fixture("sampling.txt");
    let cases = cases(&text, "sample.");
    // Three scales, three transforms, two parts, three modes.
    assert_eq!(cases.len(), 54);
    for (fields, expected) in cases {
        let mode = match fields[1] {
            "Nearest" => Sampling::Nearest,
            "Bilinear" => Sampling::Bilinear,
            _ => Sampling::Bicubic,
        };
        let size = numbers(&fields[2..4]);
        let device = Matrix(floats(&fields[4..10]).try_into().unwrap());
        let [x, y, width, height] = floats(&fields[10..14]).try_into().unwrap();
        let part = Rect {
            x,
            y,
            width,
            height,
        };
        let pixels = texture(size[0], size[1]);
        let mapping = Mapping::new(&device, &part, size[0], size[1]).unwrap();
        let [columns, rows] = mapping.texels(size[0], size[1]);
        let texels = Texels {
            image: ImageRef::from_slice(&pixels, size[0], size[1]).unwrap(),
            columns: Axis::new(&columns, Outside::Clamp),
            rows: Axis::new(&rows, Outside::Clamp),
        };
        let mut actual = Vec::new();
        for y in 0..SIDE {
            for x in 0..SIDE {
                let [u, v] = mapping.map(x, y);
                actual.extend(mode.sample(&texels, u, v));
            }
        }
        assert_eq!(sum_pixels(&actual), expected, "{}", fields[0]);
    }
}

#[test]
fn a_part_beyond_the_image_leaves_transparent_padding() {
    let cases = [
        ([0.25, 0.0, 0.5, 1.0], [0.0, 0.0, 1.0, 1.0]),
        ([-0.5, -0.5, 2.0, 2.0], [0.25, 0.25, 0.75, 0.75]),
        ([-1.0, 0.0, 2.0, 1.0], [0.5, 0.0, 1.0, 1.0]),
        ([0.5, 0.5, 1.0, 1.0], [0.0, 0.0, 0.5, 0.5]),
        // The rounding of a fraction is no padding.
        ([0.0, 0.0, 1.000_000_1, 1.0], [0.0, 0.0, 1.0, 1.0]),
        // Beside the image, nothing is left.
        ([-3.0, 0.0, 1.0, 1.0], [1.0, 0.0, 1.0, 1.0]),
    ];
    for ([x, y, width, height], expected) in cases {
        let part = Rect {
            x,
            y,
            width,
            height,
        };
        let device = Matrix([16.0, 0.0, 0.0, 16.0, 0.0, 0.0]);
        let mapping = Mapping::new(&device, &part, 4, 4).unwrap();
        assert_eq!(mapping.covered(4, 4), expected, "{part:?}");
    }
}

#[test]
fn an_axis_continues_beyond_its_ends() {
    let expected = [
        (Outside::Clamp, [2, 2, 2, 2, 3, 4, 4, 4, 4]),
        (Outside::Wrap, [2, 3, 4, 2, 3, 4, 2, 3, 4]),
        (Outside::Mirror, [4, 3, 2, 2, 3, 4, 4, 3, 2]),
    ];
    for (outside, texels) in expected {
        let axis = Axis::new(&(2..=4), outside);
        let actual: Vec<i32> = (-1..8).map(|index| axis.resolve(index)).collect();
        assert_eq!(actual, texels, "{outside:?}");
        for index in [i32::MIN, i32::MAX] {
            assert!((2..=4).contains(&axis.resolve(index)), "{outside:?}");
        }
    }
}

#[test]
fn coordinates_that_are_no_numbers_or_far_away_read_a_texel() {
    let pixels = texture(3, 2);
    let texels = Texels {
        image: ImageRef::from_slice(&pixels, 3, 2).unwrap(),
        columns: Axis::whole(3, Outside::Clamp),
        rows: Axis::whole(2, Outside::Clamp),
    };
    for mode in [Sampling::Nearest, Sampling::Bilinear, Sampling::Bicubic] {
        assert_eq!(mode.sample(&texels, f64::NAN, f64::NAN), texels.at(0, 0));
        assert_eq!(
            mode.sample(&texels, f64::INFINITY, f64::NEG_INFINITY),
            texels.at(2, 0)
        );
        assert_eq!(mode.sample(&texels, -1e300, 1e300), texels.at(0, 1));
    }
}

#[test]
fn an_image_is_asked_for_at_the_size_of_its_edges() {
    let device = Matrix([30.0, 40.0, 0.0, 20.2, 0.0, 0.0]);

    assert_eq!(target_size(&device, [1.0, 1.0], [0, 0], 1 << 28), [50, 21]);
    assert_eq!(
        target_size(&device, [0.5, 0.25], [0, 0], 1 << 28),
        [100, 84]
    );
    assert_eq!(
        target_size(&device, [1.0, 1.0], [40, 10], 1 << 28),
        [40, 10]
    );
    assert_eq!(target_size(&device, [1.0, 1.0], [0, 0], 500), [50, 10]);
}
