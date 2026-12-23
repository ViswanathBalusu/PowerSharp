//! Images as paints (T26.07.06, FR-RAS-138): `image-paint.txt` has the pixels of the managed rasterizer.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

mod support;

use ps_image::Sampling;
use ps_paint::image_paint::{ImagePaint, Natural, TileMode};
use ps_paint::space::PaintSpace;
use ps_raster::ImageRef;
use support::{cases, fixture, floats, matrix, numbers, rect, shade, texture};

#[test]
fn every_image_paint_is_bit_exact() {
    let text = fixture("image-paint.txt");
    let cases = cases(&text, "image.");
    // Five modes, three scales, three ways to sample.
    assert_eq!(cases.len(), 45);
    for (fields, expected) in cases {
        let mode = match fields[1] {
            "None" => TileMode::None,
            "Tile" => TileMode::Tile,
            "FlipX" => TileMode::FlipX,
            "FlipY" => TileMode::FlipY,
            _ => TileMode::FlipXy,
        };
        let sampling = match fields[3] {
            "Nearest" => Sampling::Nearest,
            "Bilinear" => Sampling::Bilinear,
            _ => Sampling::Bicubic,
        };
        let size = numbers(&fields[4..6]);
        let own = matrix(&fields[6..12]);
        let space = PaintSpace::new(&own, &matrix(&fields[12..18])).unwrap();
        let natural = Natural {
            size: [f64::from(size[0]), f64::from(size[1])],
            dpi: Some([96.0; 2]),
            crop: [1.0; 2],
            scale: floats(&fields[22..24]).try_into().unwrap(),
        };
        let alignment = fields[2].parse().unwrap();
        let area = rect(&fields[18..22]);
        let paint = ImagePaint::new(&space, &own, &area, natural.tile(), mode, alignment).unwrap();
        let texels = texture(size[0], size[1]);
        let image = ImageRef::from_slice(&texels, size[0], size[1]).unwrap();
        assert_eq!(
            shade(&paint.shader(image, sampling), 64),
            expected,
            "{}",
            fields[0]
        );
    }
}

#[test]
fn the_size_of_a_tile_follows_resolution_crop_and_scale() {
    let natural = Natural {
        size: [200.0, 100.0],
        dpi: Some([144.0, 0.0]),
        crop: [0.5, 1.0],
        scale: [2.0, 0.5],
    };
    // A resolution of 0 is 96.
    assert_eq!(natural.tile(), [100.0, 37.5]);

    let vector = Natural {
        dpi: None,
        ..natural
    };
    assert_eq!(vector.tile(), [200.0, 50.0]);
}
