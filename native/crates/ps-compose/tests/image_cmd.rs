//! Images (T26.08.03, FR-RAS-170 to FR-RAS-177): the `draw` lines of `sampling.txt` have the pixels of the managed rasterizer.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::indexing_slicing, clippy::panic)]

#[path = "../../ps-geom/tests/support/mod.rs"]
mod kernels;
mod page;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use kernels::{cases, fixture, floats, numbers, sum_pixels, texture};
use ps_compose::{ExecuteError, Interpolation, Scratch};
use ps_geom::matrix::Matrix;
use ps_raster::ImageRef;
use support::*;

/// A `DrawImage` of image 0.
fn image_command(matrix: &[f32], part: &[f32], opacity: f32, interpolation: u8) -> Bytes {
    op(10)
        .u32(0)
        .f32(matrix)
        .f32(part)
        .f32(&[opacity])
        .u8(interpolation)
}

/// An image record of a size in pixels.
fn sized(width: u32, height: u32) -> Bytes {
    let mut image = raster_image(1);
    image.0[8..12].copy_from_slice(&width.to_le_bytes());
    image.0[12..16].copy_from_slice(&height.to_le_bytes());
    image
}

#[test]
fn every_image_is_bit_exact() {
    let text = fixture("sampling.txt");
    let cases = cases(&text, "draw.");
    // Three scales, three transforms, two parts, four modes, and four more scales in high quality.
    assert_eq!(cases.len(), 72 + 4);
    for (fields, expected) in cases {
        let mode = match fields[1] {
            "Bilinear" => 0,
            "Nearest" => 1,
            "Bicubic" => 2,
            _ => 3,
        };
        let size = numbers(&fields[2..4]);
        let values = floats(&fields[4..15]);
        let command = image_command(&values[..6], &values[6..10], values[10], mode);
        let mut file = File::full();
        file.put(IMAGES, 128, sized(size[0], size[1]));
        file.streams(&[command], &[&[]]);
        let list = file.decode().unwrap();
        let texels = texture(size[0], size[1]);
        let image = ImageRef::from_slice(&texels, size[0], size[1]);
        let mut scratch = Scratch::new();
        let pixels = page::draw(&list, Matrix::IDENTITY, 48, &mut scratch, image, None).unwrap();
        assert_eq!(sum_pixels(&pixels), expected, "{}", fields[0]);
    }
}

#[test]
fn an_override_replaces_the_mode_of_the_command() {
    let texels = texture(9, 7);
    let image = ImageRef::from_slice(&texels, 9, 7);
    let draw = |mode, interpolation| {
        let part = [0.0, 0.0, 1.0, 1.0];
        let command = image_command(&[40.0, 3.0, -5.0, 30.0, 6.0, 2.0], &part, 1.0, mode);
        let mut file = File::full();
        file.put(IMAGES, 128, sized(9, 7));
        file.streams(&[command], &[&[]]);
        let list = file.decode().unwrap();
        let mut scratch = Scratch::new();
        page::draw(
            &list,
            Matrix::IDENTITY,
            48,
            &mut scratch,
            image,
            interpolation,
        )
        .unwrap()
    };

    assert_eq!(draw(0, Some(Interpolation::Nearest)), draw(1, None));
    assert_ne!(draw(0, None), draw(1, None));
}

#[test]
fn a_vector_image_draws_its_sub_list() {
    // The image has 30 x 15 points and is drawn in 20 x 10 pixels from (4, 6); its sub-list fills all of it with paint 0.
    let mut file = File::full();
    file.put(PATHS, 16, Bytes::new().u32(0).u32(5).u32(0).u32(4));
    file.put(PATH_VERBS, 1, Bytes(vec![0, 1, 1, 1, 4]));
    let corners = [0.0, 0.0, 30.0, 0.0, 30.0, 15.0, 0.0, 15.0];
    file.put(PATH_POINTS, 8, Bytes::new().f32(&corners));
    // An empty outline behind the path.
    let outline = Bytes::new().u32(1).u32(5).u32(0).u32(4).u32(0).u32(0);
    file.put(GLYPH_OUTLINES, 24, outline);
    file.put(IMAGES, 128, vector_image(1, 0));
    let part = [0.0, 0.0, 1.0, 1.0];
    let matrix = [20.0, 0.0, 0.0, 10.0, 4.0, 6.0];
    file.streams(
        &[image_command(&matrix, &part, 1.0, 0)],
        &[&[fill_path(0, 0)]],
    );
    let list = file.decode().unwrap();
    let mut scratch = Scratch::new();

    let pixels = page::draw(&list, Matrix::IDENTITY, 48, &mut scratch, None, None).unwrap();

    for (at, pixel) in pixels.as_chunks::<4>().0.iter().enumerate() {
        let is_inside = (4..24).contains(&(at % 48)) && (6..16).contains(&(at / 48));
        let expected = if is_inside { [255, 0, 0, 255] } else { [0; 4] };
        assert_eq!(*pixel, expected, "({}, {})", at % 48, at / 48);
    }
}

#[test]
fn an_image_that_was_not_asked_for_is_an_error() {
    let mut file = File::full();
    file.streams(
        &[image_command(
            &[20.0, 0.0, 0.0, 10.0, 4.0, 6.0],
            &[0.0, 0.0, 1.0, 1.0],
            1.0,
            0,
        )],
        &[&[]],
    );
    let list = file.decode().unwrap();
    let mut scratch = Scratch::new();

    let result = page::draw(&list, Matrix::IDENTITY, 48, &mut scratch, None, None);

    let Err(ExecuteError::MissingImage(key)) = result else {
        panic!("{result:?}");
    };
    // Images are asked for by their ID.
    assert_eq!((key.image, key.width, key.height), (7, 20, 10));
}
