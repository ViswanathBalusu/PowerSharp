//! `resample` and `blur` through the C ABI (T26.08.04, T26.08.05, FR-NAT-070). Their pixels are checked in `ps-image`.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(
    clippy::indexing_slicing,
    clippy::unwrap_used,
    reason = "a helper of a test fails the test"
)]

mod scene;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use core::ptr;

use powersharp_render::abi_types::{
    PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT, PS_FORMAT_RGBA8_PREMUL, PS_OK, PsContextOptions,
    PsImageDesc, PsStatus, PsSurfaceDesc,
};
use scene::{OPTIONS, Scene, table};
use support::File;

const GUARD: u8 = 0xA5;

fn source(pixels: &[u8], width: u32, height: u32, stride: usize) -> PsImageDesc {
    PsImageDesc {
        pixels: pixels.as_ptr(),
        width,
        height,
        stride,
        format: PS_FORMAT_RGBA8_PREMUL,
    }
}

fn target(pixels: &mut [u8], width: u32, height: u32, stride: usize) -> PsSurfaceDesc {
    PsSurfaceDesc {
        pixels: pixels.as_mut_ptr(),
        width,
        height,
        stride,
        format: PS_FORMAT_RGBA8_PREMUL,
    }
}

impl Scene {
    fn small(options: &PsContextOptions) -> Self {
        Self::with(&File::minimal(), options)
    }

    fn resample(
        &self,
        source: *const PsImageDesc,
        target: *mut PsSurfaceDesc,
        filter: u32,
    ) -> PsStatus {
        // SAFETY: a live context; the descriptions are null or describe memory of the test.
        unsafe { (table().resample)(self.ctx, source, target, filter) }
    }

    fn blur(&self, image: *mut PsSurfaceDesc, x: f32, y: f32) -> PsStatus {
        // SAFETY: as for `resample`.
        unsafe { (table().blur)(self.ctx, image, x, y) }
    }

    #[track_caller]
    fn assert_error(&self, status: PsStatus, expected: PsStatus, message: &str) {
        let text = self.last_error();
        assert_eq!(status, expected, "{text}");
        assert!(text.contains(message), "{text}");
    }
}

#[test]
fn both_entries_keep_the_bytes_between_the_rows() {
    let scene = Scene::small(&OPTIONS);
    let from = [80_u8, 60, 40, 200].repeat(6);
    // Three rows of two pixels with four bytes of padding.
    let mut to = [GUARD; 3 * 12];

    let mut desc = target(&mut to[..32], 2, 3, 12);
    let resampled = scene.resample(&source(&from, 3, 2, 12), &mut desc, 2);
    let blurred = scene.blur(&mut desc, 0.0, 0.0);

    assert_eq!((resampled, blurred), (PS_OK, PS_OK));
    for (at, &byte) in to.iter().enumerate() {
        let expected = [80, 60, 40, 200, 80, 60, 40, 200].get(at % 12);
        assert_eq!(byte, *expected.unwrap_or(&GUARD), "{at}");
    }
}

#[test]
fn a_blur_spreads_a_pixel_and_keeps_the_padding() {
    let scene = Scene::small(&OPTIONS);
    let mut pixels = [0_u8; 9 * 40];
    for row in pixels.chunks_mut(40) {
        row[36..].fill(GUARD);
    }
    pixels[4 * 40 + 16..4 * 40 + 20].fill(255);

    let status = scene.blur(&mut target(&mut pixels, 9, 9, 40), 1.0, 1.0);

    assert_eq!(status, PS_OK, "{}", scene.last_error());
    let alpha = |x: usize, y: usize| pixels[y * 40 + x * 4 + 3];
    assert!(alpha(4, 4) > alpha(5, 4) && alpha(5, 4) > alpha(5, 5) && alpha(5, 5) > 0);
    assert_eq!(alpha(5, 4), alpha(4, 3));
    assert!(pixels.chunks(40).all(|row| row[36..] == [GUARD; 4]));
}

#[test]
fn wrong_arguments_of_resample_are_refused_and_write_nothing() {
    let scene = Scene::small(&OPTIONS);
    let from = [9_u8; 64];
    let mut to = [GUARD; 64];
    let good = source(&from, 4, 4, 16);
    let mut out = target(&mut to, 4, 4, 16);
    let invalid = PS_ERR_INVALID_ARGUMENT;

    let status = scene.resample(ptr::null(), &mut out, 0);
    scene.assert_error(status, invalid, "null");
    let status = scene.resample(&good, ptr::null_mut(), 0);
    scene.assert_error(status, invalid, "null");
    for filter in [6, u32::MAX] {
        let status = scene.resample(&good, &mut out, filter);
        scene.assert_error(status, invalid, "is not one of 0 to 5");
    }
    let status = scene.resample(&PsImageDesc { stride: 15, ..good }, &mut out, 0);
    scene.assert_error(status, invalid, "stride 15");
    let status = scene.resample(&PsImageDesc { width: 0, ..good }, &mut out, 0);
    scene.assert_error(status, invalid, "has no pixels");
    let status = scene.resample(&good, &mut PsSurfaceDesc { height: 0, ..out }, 0);
    scene.assert_error(status, invalid, "has no pixels");

    assert_eq!(to, [GUARD; 64]);
}

#[test]
fn a_target_in_the_memory_of_the_source_is_refused() {
    let scene = Scene::small(&OPTIONS);
    let mut memory = [7_u8; 128];
    let base = memory.as_mut_ptr();
    let at = |offset: usize| PsSurfaceDesc {
        // SAFETY: the offsets below leave 64 bytes in `memory`.
        pixels: unsafe { base.add(offset) },
        width: 4,
        height: 4,
        stride: 16,
        format: PS_FORMAT_RGBA8_PREMUL,
    };
    let from = PsImageDesc {
        pixels: base,
        width: 4,
        height: 4,
        stride: 16,
        format: PS_FORMAT_RGBA8_PREMUL,
    };

    for offset in [0, 4, 60] {
        let status = scene.resample(&from, &mut at(offset), 0);
        scene.assert_error(status, PS_ERR_INVALID_ARGUMENT, "overlaps");
    }
    assert_eq!(scene.resample(&from, &mut at(64), 0), PS_OK);
}

#[test]
fn wrong_arguments_of_blur_are_refused_and_write_nothing() {
    let scene = Scene::small(&OPTIONS);
    let mut pixels = [GUARD; 64];
    let mut image = target(&mut pixels, 4, 4, 16);

    let status = scene.blur(ptr::null_mut(), 1.0, 1.0);
    scene.assert_error(status, PS_ERR_INVALID_ARGUMENT, "null");
    for sigma in [-0.5, f32::NAN, f32::INFINITY] {
        let status = scene.blur(&mut image, sigma, 1.0);
        scene.assert_error(status, PS_ERR_INVALID_ARGUMENT, "sigma_x");
        let status = scene.blur(&mut image, 1.0, sigma);
        scene.assert_error(status, PS_ERR_INVALID_ARGUMENT, "sigma_y");
    }

    assert_eq!(pixels, [GUARD; 64]);
}

#[test]
fn images_above_the_pixel_limit_are_refused() {
    let scene = Scene::small(&PsContextOptions {
        max_pixels: 15,
        ..OPTIONS
    });
    let from = [9_u8; 64];
    let mut to = [GUARD; 64];

    let status = scene.resample(&source(&from, 4, 4, 16), &mut target(&mut to, 1, 1, 4), 0);
    scene.assert_error(status, PS_ERR_LIMIT, "max_pixels: requested 16, allowed 15");
    let status = scene.blur(&mut target(&mut to, 4, 4, 16), 1.0, 1.0);
    scene.assert_error(status, PS_ERR_LIMIT, "max_pixels: requested 16, allowed 15");

    assert_eq!(to, [GUARD; 64]);
}
