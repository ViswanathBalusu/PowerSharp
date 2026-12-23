//! The table of what the core draws, and the refusal of the rest (T26.09.06, FR-NAT-073).
//!
//! The scenes of tests/fixtures/psdl use every entry. The tests hold for any set of the features `test-disable-<entry>`: run them
//! once as they are and once with `--all-features`.
#![allow(
    clippy::disallowed_methods,
    clippy::disallowed_types,
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a helper of a test reads files and fails the test"
)]

mod calls;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod files;

use core::ffi::{CStr, c_char, c_void};
use core::mem::size_of;
use core::ptr;
use std::path::Path;

use powersharp_render::abi_types::{
    PS_DEGRADED_EFFECT_RADIUS, PS_ERR_INVALID_ARGUMENT, PS_ERR_UNSUPPORTED, PS_FORMAT_RGBA8_PREMUL,
    PS_OK, PsApi, PsCallbacks, PsContextOptions, PsImageDesc, PsRenderResult, PsStatus,
    PsSurfaceDesc,
};
use powersharp_render::ps_get_api;
use powersharp_render::support::{Feature, TABLE, first_unsupported};
use ps_dl::{DecodeLimits, DisplayList, decode};

use files::{Bytes, EFFECTS, File, LAYERS, NONE, fill_path, layer, op};

const PIXELS: [u8; 64] = [9; 64];

fn table() -> &'static PsApi {
    let mut out: *const PsApi = ptr::null();
    // SAFETY: `out` is a valid, aligned local pointer.
    assert_eq!(unsafe { ps_get_api(1, 0, &mut out) }, PS_OK);
    // SAFETY: a successful `ps_get_api` returns a pointer to the immutable `'static` table.
    unsafe { &*out }
}

/// Gives 4 x 4 pixels for every image and counts the calls.
unsafe extern "C" fn get_image(
    user: *mut c_void,
    _image: u32,
    _width: u32,
    _height: u32,
    out: *mut PsImageDesc,
) -> PsStatus {
    // SAFETY: `user` is the counter of `render`, and `out` a valid out pointer.
    unsafe {
        *user.cast::<u32>() += 1;
        out.write(PsImageDesc {
            pixels: PIXELS.as_ptr(),
            width: 4,
            height: 4,
            stride: 16,
            format: PS_FORMAT_RGBA8_PREMUL,
        });
    }
    PS_OK
}

struct Outcome {
    status: PsStatus,
    message: String,
    calls: u32,
    is_untouched: bool,
    result: PsRenderResult,
}

/// Renders the upper left corner of a page.
fn render(bytes: &[u8], options: &PsContextOptions, result_size: usize) -> Outcome {
    let api = table();
    let mut calls = 0_u32;
    let callbacks = PsCallbacks {
        user: (&raw mut calls).cast(),
        get_image: Some(get_image),
        ..calls::callbacks()
    };
    let mut pixels = vec![0x5A_u8; 60 * 40 * 4];
    let mut target = PsSurfaceDesc {
        pixels: pixels.as_mut_ptr(),
        width: 60,
        height: 40,
        stride: 240,
        format: PS_FORMAT_RGBA8_PREMUL,
    };
    let mut result = PsRenderResult {
        size: result_size as u32,
        degraded_flags: 99,
    };
    let (mut ctx, mut list) = (ptr::null_mut(), ptr::null_mut());
    let mut buffer = [0 as c_char; 512];
    // SAFETY: every pointer is to a live local or a live handle, and each handle is freed once.
    let (status, message) = unsafe {
        assert_eq!((api.context_create)(options, &mut ctx), PS_OK);
        let loaded = (api.display_list_load)(ctx, bytes.as_ptr(), bytes.len(), &mut list);
        assert_eq!(loaded, PS_OK);
        let status = (api.render_page)(
            ctx,
            list,
            &calls::PAGE_PARAMS,
            &callbacks,
            &mut target,
            &mut result,
        );
        (api.last_error)(ctx, buffer.as_mut_ptr(), buffer.len());
        (api.display_list_release)(list);
        (api.context_destroy)(ctx);
        let message = CStr::from_ptr(buffer.as_ptr()).to_str().unwrap().to_owned();
        (status, message)
    };
    Outcome {
        status,
        message,
        calls,
        is_untouched: pixels.iter().all(|&byte| byte == 0x5A),
        result,
    }
}

fn scenes() -> Vec<(String, Vec<u8>, DisplayList)> {
    let folder = Path::new(env!("CARGO_MANIFEST_DIR")).join("../../../tests/fixtures/psdl");
    let mut scenes = Vec::new();
    for entry in std::fs::read_dir(folder).unwrap() {
        let path = entry.unwrap().path();
        if path
            .extension()
            .is_some_and(|extension| extension == "psdl")
        {
            let bytes = std::fs::read(&path).unwrap();
            let list = decode(&bytes, &DecodeLimits::default()).unwrap();
            let name = path.file_stem().unwrap().to_str().unwrap().to_owned();
            scenes.push((name, bytes, list));
        }
    }
    assert!(scenes.len() > 80, "{}", scenes.len());
    scenes
}

#[test]
fn a_scene_is_refused_before_anything_happens_exactly_when_it_uses_what_the_core_does_not_draw() {
    for (name, bytes, list) in scenes() {
        let missing = first_unsupported(&list.features);

        let outcome = render(
            &bytes,
            &PsContextOptions::DEFAULT,
            size_of::<PsRenderResult>(),
        );

        match missing {
            Some(entry) => {
                let expected = format!("render_page: {} is not implemented", entry.name);
                assert_eq!(outcome.message, expected, "{name}");
                assert_eq!(outcome.status, PS_ERR_UNSUPPORTED, "{name}");
                assert_eq!(outcome.calls, 0, "{name}: no callback ran");
                assert!(outcome.is_untouched, "{name}");
            }
            None => assert_eq!(outcome.status, PS_OK, "{name}: {}", outcome.message),
        }
    }
}

/// The feature that takes an entry out, from cargo and not from the table.
#[test]
fn every_entry_is_implemented_unless_its_feature_is_on() {
    let is_implemented = |feature: Feature| {
        let entry = TABLE.iter().find(|entry| entry.feature == feature);
        entry.unwrap().is_implemented
    };
    for (feature, is_disabled) in [
        (
            Feature::Opcode(ps_dl::Opcode::FillPath),
            cfg!(feature = "test-disable-fill-path"),
        ),
        (
            Feature::PaintKind(ps_dl::PaintKind::SweepGradient),
            cfg!(feature = "test-disable-sweep"),
        ),
        (
            Feature::BlendMode(ps_dl::BlendMode::Multiply),
            cfg!(feature = "test-disable-multiply"),
        ),
        (
            Feature::CompositeOperator(ps_dl::CompositeOperator::Xor),
            cfg!(feature = "test-disable-operators"),
        ),
        (
            Feature::MaskKind(ps_dl::MaskKind::Luminosity),
            cfg!(feature = "test-disable-luminosity-mask"),
        ),
        (
            Feature::EffectKind(ps_dl::EffectKind::Glow),
            cfg!(feature = "test-disable-glow"),
        ),
    ] {
        assert_eq!(is_implemented(feature), !is_disabled, "{feature:?}");
    }
}

#[test]
fn the_table_has_every_feature_once_and_the_scenes_use_them() {
    // Opcodes, paints, blend modes, operators, masks and effects of docs/formats/psdl.md.
    assert_eq!(TABLE.len(), 19 + 8 + 16 + 13 + 2 + 7);
    let scenes = scenes();
    for (index, entry) in TABLE.iter().enumerate() {
        let is_new = TABLE[..index]
            .iter()
            .all(|other| other.feature != entry.feature && other.name != entry.name);
        assert!(is_new, "{}", entry.name);
    }
    let is_unused = |feature: Feature| {
        let mut lists = scenes.iter().map(|(_, _, list)| list);
        lists.all(|list| !feature.is_used(&list.features))
    };
    let unused: Vec<_> = TABLE
        .iter()
        .filter(|entry| is_unused(entry.feature))
        .map(|entry| entry.name)
        .collect();
    // Tests of render_fill.rs draw these.
    let elsewhere = [
        "the command DrawList",
        "the command BeginArtifact",
        "the command EndArtifact",
        "the command BeginElement",
        "the command EndElement",
    ];
    assert_eq!(unused, elsewhere);
}

#[test]
fn a_radius_that_a_limit_cuts_is_reported() {
    let mut file = File::full();
    file.put(LAYERS, 40, layer(NONE, NONE, 0, 1));
    // A blur of 30 points.
    let blur = Bytes::new().u8(5).zeros(7).f32(&[30.0]).zeros(44);
    file.put(EFFECTS, 56, blur);
    file.streams(&[op(6).u32(0), fill_path(0, 0), op(7)], &[&[]]);
    let bytes = file.bytes();
    let list = decode(&bytes, &DecodeLimits::default()).unwrap();
    if first_unsupported(&list.features).is_some() {
        return;
    }
    assert_eq!(list.effects[0].radius(), 30.0);
    let render = |max_effect_radius_px, size| {
        let options = PsContextOptions {
            max_effect_radius_px,
            ..PsContextOptions::DEFAULT
        };
        render(&bytes, &options, size)
    };
    let size = size_of::<PsRenderResult>();

    let (within, beyond) = (render(30.0, size), render(29.5, size));
    let small = render(30.0, size - 1);

    assert_eq!((within.status, within.result.degraded_flags), (PS_OK, 0));
    assert_eq!(
        (beyond.status, beyond.result.degraded_flags),
        (PS_OK, PS_DEGRADED_EFFECT_RADIUS)
    );
    assert_eq!(
        (small.status, small.result.degraded_flags),
        (PS_ERR_INVALID_ARGUMENT, 99)
    );
    assert!(
        small.message.contains("result: size 7"),
        "{}",
        small.message
    );
}
