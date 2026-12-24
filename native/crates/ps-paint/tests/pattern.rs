//! Repeated tiles (T26.07.05, FR-RAS-137): `pattern.txt` has the pixels of the managed rasterizer for tiles that show an image.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

mod support;

use ps_geom::bounds::Rect;
use ps_geom::matrix::Matrix;
use ps_paint::pattern::{Layout, draw_image};
use ps_paint::space::PaintSpace;
use ps_raster::simd::Kernels;
use ps_raster::{Cancel, ImageRef, Shader, SurfaceMut};
use support::{cases, fixture, matrix, numbers, rect, shade, texture};

/// The tile of a layout with an image over all of it.
fn tile(layout: &Layout, image: &ImageRef<'_>) -> Vec<u8> {
    let mut pixels = vec![0; layout.pixels() as usize * 4];
    let mut target = SurfaceMut::from_slice(&mut pixels, layout.width, layout.height).unwrap();
    draw_image(image, layout, &mut target, Cancel::NEVER).unwrap();
    pixels
}

#[test]
fn every_pattern_is_bit_exact() {
    let text = fixture("pattern.txt");
    let cases = cases(&text, "pattern.");
    // Seven scales.
    assert_eq!(cases.len(), 7 * 6);
    for (fields, expected) in cases {
        let size = numbers(&fields[1..3]);
        let space = PaintSpace::new(&matrix(&fields[3..9]), &matrix(&fields[9..15])).unwrap();
        let layout = Layout::new(&rect(&fields[15..19]), space);
        let texels = texture(size[0], size[1]);
        let image = ImageRef::from_slice(&texels, size[0], size[1]).unwrap();
        let tile = tile(&layout, &image);
        let tile = ImageRef::from_slice(&tile, layout.width, layout.height).unwrap();
        assert_eq!(shade(&layout.shader(tile), 64), expected, "{}", fields[0]);
    }
}

#[test]
fn a_full_tile_has_no_seams() {
    let rect = Rect {
        x: 0.3,
        y: -0.7,
        width: 7.3,
        height: 5.9,
    };
    let color = [90, 60, 30, 120];
    let image = ImageRef::from_slice(&color, 1, 1).unwrap();
    for scale in [0.5, 0.75, 1.0, 1.25, 1.7, 2.0, 4.0] {
        for turn in [
            Matrix([scale, 0.0, 0.0, -scale, 0.4, 0.6]),
            Matrix([
                scale * 0.8,
                scale * 0.6,
                -scale * 0.6,
                scale * 0.8,
                0.4,
                0.6,
            ]),
        ] {
            let space = PaintSpace::new(&Matrix::IDENTITY, &turn).unwrap();
            let layout = Layout::new(&rect, space);
            let tile = tile(&layout, &image);
            let tile = ImageRef::from_slice(&tile, layout.width, layout.height).unwrap();
            let shader = layout.shader(tile);
            for y in -40..40 {
                let mut row = [[0; 4]; 100];
                shader.shade(Kernels::best(), -50, y, &mut row);
                assert!(row.iter().all(|&pixel| pixel == color), "{scale} {y}");
            }
        }
    }
}

#[test]
fn a_tile_has_whole_pixels_and_its_transform_fills_them() {
    let rect = Rect {
        x: 1.0,
        y: 2.0,
        width: 7.0,
        height: 5.0,
    };
    let current = Matrix([-1.35, 0.0, 0.0, 0.01, 0.0, 0.0]);
    let space = PaintSpace::new(&Matrix::IDENTITY, &current).unwrap();

    let layout = Layout::new(&rect, space);

    // 9.45 pixels and 0.05 pixels.
    assert_eq!((layout.width, layout.height), (9, 1));
    assert!(layout.flip_x && !layout.flip_y);
    let transform = layout.transform();
    let [left, top] = transform.map([1.0, 2.0]);
    let [right, bottom] = transform.map([8.0, 7.0]);
    for (actual, expected) in [(left, 9.0), (top, 0.0), (right, 0.0), (bottom, 1.0)] {
        assert!((actual - expected).abs() < 1e-5, "{actual} {expected}");
    }
}
