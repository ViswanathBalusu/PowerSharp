//! Glyph runs (T26.06.04, FR-RAS-090 to FR-RAS-095). Their pixels are compared with the managed rasterizer by `SceneParityTests`.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::indexing_slicing, clippy::panic)]

mod page;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use ps_compose::Scratch;
use ps_dl::DecodeLimits;
use ps_geom::glyph_transform::GlyphPlacement;
use ps_geom::matrix::Matrix;
use ps_raster::glyph_mask_cache::GlyphKey;
use support::*;

const SCENES: [&str; 7] = [
    "ligature-clusters",
    "rtl-run",
    "size-huge",
    "size-tiny",
    "stroked",
    "synthetic-bold-oblique",
    "vertical-mixed",
];

#[test]
fn the_cache_does_not_change_a_pixel_of_the_scenes() {
    let folder = concat!(
        env!("CARGO_MANIFEST_DIR"),
        "/../../../tests/fixtures/psdl/glyph-"
    );
    let mut kept = 0;
    for scene in SCENES {
        let bytes = std::fs::read(format!("{folder}{scene}.psdl")).unwrap();
        let list = ps_dl::decode(&bytes, &DecodeLimits::default()).unwrap();
        for scale in [0.8, 1.0, 1.7] {
            let transform = Matrix([scale, 0.0, 0.0, scale, 0.3, 0.1]);
            let mut without = Scratch::with_glyph_cache(0);
            let expected = page::draw(&list, transform, 400, &mut without, None, None).unwrap();
            assert!(expected.iter().any(|&byte| byte != 0), "{scene}");
            for bytes in [3_000, 4 << 20] {
                let mut scratch = Scratch::with_glyph_cache(bytes);
                let actual = page::draw(&list, transform, 400, &mut scratch, None, None);
                assert!(actual.unwrap() == expected, "{scene} {scale} {bytes}");
            }
            kept += 1;
        }
    }
    assert_eq!(kept, 21);
}

#[test]
fn places_with_the_same_rounding_share_a_mask() {
    let key = |size: f32, x: f32, y: f32| {
        let glyph = Matrix([size, 0.0, 0.0, -size, x, y]);
        let placement = GlyphPlacement::new(&glyph, &Matrix::IDENTITY).unwrap();
        GlyphKey::new(7, &placement, true)
    };
    let step = 1.0 / 64.0;

    // Quarters round half up: 5.125 is the second quarter, and whole pixels do not count.
    assert_eq!(key(12.0, 5.124, 3.0), key(12.0, 9.0, 8.0));
    assert_eq!(key(12.0, 5.125, 3.0), key(12.0, 5.25, 3.0));
    assert_ne!(key(12.0, 5.124, 3.0), key(12.0, 5.125, 3.0));
    assert_ne!(key(12.0, 5.0, 3.25), key(12.0, 5.25, 3.0));
    // A quarter below a pixel, and rounded up to it.
    assert_eq!(key(12.0, -0.25, 0.0), key(12.0, 3.75, 0.0));
    assert_eq!(key(12.0, -0.125, 0.0), key(12.0, 0.0, 0.0));
    // Sizes in 1/64 pixel, halves away from zero.
    assert_eq!(key(12.0 + (step * 0.49), 0.0, 0.0), key(12.0, 0.0, 0.0));
    assert_eq!(
        key(12.0 + (step * 0.5), 0.0, 0.0),
        key(12.0 + step, 0.0, 0.0)
    );
    let placement = GlyphPlacement::new(&Matrix::IDENTITY, &Matrix::IDENTITY).unwrap();
    let keys = [(1, true), (2, true), (1, false)]
        .map(|(outline, antialias)| GlyphKey::new(outline, &placement, antialias));
    assert!(keys[0] != keys[1] && keys[0] != keys[2]);
}

#[test]
fn a_run_without_fill_and_stroke_draws_nothing() {
    let draw = |fill: u32| {
        let mut file = File::full();
        // The outline follows the path of the file: a triangle of one em.
        file.put(PATH_VERBS, 1, Bytes(vec![0, 1, 1, 4, 0, 1, 1, 4]));
        let points = [0.0, 0.0, 9.0, 0.0, 9.0, 9.0, 0.0, 0.0, 1.0, 0.0, 1.0, 1.0];
        file.put(PATH_POINTS, 8, Bytes::new().f32(&points));
        let outline = Bytes::new().u32(1).u32(4).u32(4).u32(3).u32(3).u32(0);
        file.put(GLYPH_OUTLINES, 24, outline);
        file.streams(&[op(11).u32(0).u32(fill).u32(NONE).u32(NONE)], &[&[]]);
        let list = file.decode().unwrap();
        let mut scratch = Scratch::new();
        page::draw(&list, Matrix::IDENTITY, 64, &mut scratch, None, None).unwrap()
    };

    assert!(draw(NONE).iter().all(|&byte| byte == 0));
    assert!(draw(0).iter().any(|&byte| byte != 0));
}
