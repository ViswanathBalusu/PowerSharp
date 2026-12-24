//! Compositing of a color through spans (T26.05.06, FR-RAS-045 and FR-RAS-046): the byte arithmetic for every input.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

use ps_geom::matrix::Matrix;
use ps_geom::path::Segment;
use ps_raster::div255::div255;
use ps_raster::simd::{Kernels, scalar};
use ps_raster::span::draw_spans;
use ps_raster::{
    Alone, Budget, Cancel, ClipStack, FillRule, PathCoverage, PixelColor, Shader, Source, Span,
};

const KERNELS: &Kernels = &scalar::KERNELS;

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
            (KERNELS.color_over)(blended.as_chunks_mut().0, color.bytes());
            let mut drawn = every.clone();
            color.draw(KERNELS, &mut drawn);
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
    draw_spans(&mut row, 0, &spans, None, &red.into(), KERNELS);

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
    let resolved = clip.resolve(&mut PathCoverage::new(), true, &Alone, Cancel::NEVER);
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
    draw_spans(&mut row, 0, &[span], clip.mask(), &white.into(), KERNELS);

    let product = div255(100 * u32::from(half)) as u8;
    let pixels: Vec<u8> = row.chunks(4).map(|pixel| pixel[0]).collect();
    assert_eq!(pixels, [product, 100, 100, 0]);
}

/// The place of each pixel as its color, with an alpha that is not opaque in odd columns.
struct Places;

impl Shader for Places {
    fn shade(&self, _: &Kernels, x: i32, y: i32, pixels: &mut [[u8; 4]]) {
        for (x, pixel) in (x..).zip(pixels) {
            let alpha = if x % 2 == 0 { 255 } else { 128 };
            *pixel = [(x % 100) as u8, y as u8, 0, alpha];
        }
    }
}

#[test]
fn a_shader_gives_each_pixel_of_a_span_its_color() {
    // Longer than any buffer that a run may be cut into.
    const WIDTH: usize = 1_300;
    for (coverage, first) in [(255_u8, 3), (100, 0)] {
        let length = (WIDTH - 10) as u32;
        let span = Span {
            x: first,
            length,
            coverage,
        };
        let mut row = vec![50; WIDTH * 4];

        draw_spans(
            &mut row,
            7,
            &[span],
            None,
            &Source::Shader(&Places),
            KERNELS,
        );

        for (x, pixel) in (0_i32..).zip(row.as_chunks::<4>().0) {
            let expected = if (first..first + length as i32).contains(&x) {
                // The formula of the managed code: the color by the coverage, then source over.
                let mut color = [[0; 4]];
                Places.shade(KERNELS, x, 7, &mut color);
                let color = color[0].map(|value| div255(u32::from(value) * u32::from(coverage)));
                color.map(|value| (value + div255(50 * (255 - color[3]))) as u8)
            } else {
                [50; 4]
            };
            assert_eq!(*pixel, expected, "{x} {coverage}");
        }
    }
}
