//! Compositing of a color through spans (T26.05.06, FR-RAS-045 and FR-RAS-046): the byte arithmetic for every input.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

use ps_geom::matrix::Matrix;
use ps_geom::path::Segment;
use ps_raster::div255::div255;
use ps_raster::span::draw_spans;
use ps_raster::{Budget, Cancel, ClipStack, FillRule, PathCoverage, PixelColor, Span};

/// A premultiplied color with the given bytes, or `None` when no straight color gives them.
fn color(value: u8, alpha: u8) -> Option<PixelColor> {
    let alpha_part = f32::from(alpha) / 255.0;
    (0..=u8::MAX)
        .map(|straight| {
            let part = f32::from(straight) / 255.0;
            PixelColor::from_straight([part, part, part, alpha_part])
        })
        .find(|color| color.bytes() == [value, value, value, alpha])
}

#[test]
fn div255_rounds_to_the_nearest_integer() {
    for x in 0..=65_025_u32 {
        // No product is halfway, because 255 is odd.
        assert_eq!(div255(x), (2 * x + 255) / 510, "{x}");
    }
}

#[test]
fn source_over_is_the_formula_for_every_premultiplied_byte_pair() {
    let every: Vec<u8> = (0..=u8::MAX).flat_map(|value| [value; 4]).collect();
    for alpha in 0..=u8::MAX {
        for source in 0..=alpha {
            let color = color(source, alpha).unwrap();
            let mut blended = every.clone();
            color.blend(&mut blended);
            let mut drawn = every.clone();
            color.draw(&mut drawn);
            assert_eq!(drawn, blended, "the short cuts, {source} of {alpha}");
            for (d, pixel) in blended.chunks(4).enumerate() {
                let rest = (2 * d * (255 - usize::from(alpha)) + 255) / 510;
                let expected = (usize::from(source) + rest).min(255) as u8;
                assert_eq!(pixel[..3], [expected; 3], "{source} of {alpha} over {d}");
            }
        }
    }
}

#[test]
fn colors_are_quantized_before_they_are_premultiplied() {
    let bytes = |color| PixelColor::from_straight(color).bytes();

    assert_eq!(bytes([1.0, 0.5, 0.0, 1.0]), [255, 128, 0, 255]);
    assert_eq!(bytes([1.0, 0.5, 0.25, 0.5]), [128, 64, 32, 128]);
    assert_eq!(bytes([2.0, -1.0, f32::NAN, 9.0]), [255, 0, 0, 255]);
    assert!(PixelColor::from_straight([1.0, 1.0, 1.0, 0.001]).is_transparent());
}

#[test]
fn spans_change_only_their_pixels_and_those_of_the_row() {
    let red = PixelColor::from_straight([1.0, 0.0, 0.0, 1.0]);
    let span = |x, length, coverage| Span {
        x,
        length,
        coverage,
    };
    let mut row = [0; 6 * 4];

    let spans = [
        span(1, 2, 255),
        span(3, 1, 0),
        span(4, 9, 51),
        span(40, 2, 255),
    ];
    draw_spans(&mut row, 0, &spans, None, red);

    let pixels: Vec<u8> = row.chunks(4).map(|pixel| pixel[3]).collect();
    assert_eq!(pixels, [0, 255, 255, 0, 51, 51]);
    assert_eq!(row[4 * 4..5 * 4], [51, 0, 0, 51]);
}

#[test]
fn a_mask_multiplies_the_coverage_of_each_pixel() {
    let budget = Budget::new(1 << 20);
    let mut clip = ClipStack::new(&budget, 4, 1);
    // Half of the first pixel, all of the next two.
    let path = vec![
        Segment::MoveTo([0.5, 0.0]),
        Segment::LineTo([3.0, 0.0]),
        Segment::LineTo([3.0, 1.0]),
        Segment::LineTo([0.5, 1.0]),
    ];
    clip.push_path(path, &Matrix::IDENTITY, FillRule::NonZero, true)
        .unwrap();
    let resolved = clip.resolve(&mut PathCoverage::new(), true, Cancel::NEVER);
    assert!(resolved.unwrap());
    let half = clip.mask().unwrap().row(0).unwrap()[0];
    assert!((127..=128).contains(&half));
    let white = PixelColor::from_straight([1.0; 4]);
    let span = Span {
        x: 0,
        length: 4,
        coverage: 100,
    };

    let mut row = [0; 4 * 4];
    draw_spans(&mut row, 0, &[span], clip.mask(), white);

    let product = div255(100 * u32::from(half)) as u8;
    let pixels: Vec<u8> = row.chunks(4).map(|pixel| pixel[0]).collect();
    assert_eq!(pixels, [product, 100, 100, 0]);
}
