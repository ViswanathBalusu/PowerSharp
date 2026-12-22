//! `display_list_load` through the function table (T26.02.05, FR-NAT-060).
#![allow(
    clippy::disallowed_methods,
    clippy::disallowed_types,
    clippy::indexing_slicing,
    clippy::unwrap_used,
    reason = "a helper of a test reads files and fails the test"
)]

#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use core::ffi::{CStr, c_char};
use core::ptr;
use std::path::Path;

use powersharp_render::abi_types::{
    PS_ERR_DECODE, PS_ERR_LIMIT, PS_ERR_UNSUPPORTED, PS_ERR_UNSUPPORTED_VERSION, PS_OK, PsApi,
    PsContextOptions, PsStatus,
};
use powersharp_render::ps_get_api;
use support::{Bytes, File, draw_list};

fn table() -> &'static PsApi {
    let mut out: *const PsApi = ptr::null();
    // SAFETY: `out` is a valid, aligned local pointer.
    let status = unsafe { ps_get_api(1, 0, &mut out) };
    assert_eq!(status, PS_OK);
    // SAFETY: a successful `ps_get_api` returns a pointer to the immutable `'static` table.
    unsafe { &*out }
}

/// Loads `bytes` into a new context; the status and `last_error`.
fn load(bytes: &[u8]) -> (PsStatus, String) {
    load_with(bytes, &PsContextOptions::DEFAULT)
}

fn load_with(bytes: &[u8], options: &PsContextOptions) -> (PsStatus, String) {
    let api = table();
    let mut ctx = ptr::null_mut();
    let mut list = ptr::null_mut();
    let mut buffer = [0 as c_char; 512];
    // SAFETY: every pointer is to a live local or a live handle, and each handle is freed once.
    unsafe {
        assert_eq!((api.context_create)(options, &mut ctx), PS_OK);
        let status = (api.display_list_load)(ctx, bytes.as_ptr(), bytes.len(), &mut list);
        assert_eq!(list.is_null(), status != PS_OK);
        (api.last_error)(ctx, buffer.as_mut_ptr(), buffer.len());
        (api.display_list_release)(list);
        (api.context_destroy)(ctx);
        let text = CStr::from_ptr(buffer.as_ptr()).to_str().unwrap().to_owned();
        (status, text)
    }
}

fn golden() -> Vec<u8> {
    let path = "../../../tests/fixtures/psdl/fill-star-evenodd.psdl";
    std::fs::read(Path::new(env!("CARGO_MANIFEST_DIR")).join(path)).unwrap()
}

/// The offset of a section, from the table of section 2.2 of docs/formats/psdl.md.
fn section(file: &[u8], kind: u8) -> usize {
    let entry = file[16..]
        .chunks(24)
        .find(|entry| entry[0] == kind)
        .unwrap();
    usize::from(entry[8]) + 256 * usize::from(entry[9])
}

#[test]
fn a_golden_file_loads() {
    assert_eq!(load(&golden()), (PS_OK, String::new()));
}

#[test]
fn a_malformed_command_is_reported_with_its_section_index_and_offset() {
    let mut file = golden();
    // The path index of the only command, after the array header and the opcode.
    let offset = section(&file, 2) + 8 + 1;
    file[offset] = 9;

    let (status, text) = load(&file);

    assert_eq!(status, PS_ERR_DECODE);
    let expected = format!(
        "the index names no entry of its table (section COMMANDS, command 0 of the page, byte offset {offset})"
    );
    assert_eq!(text, expected);
}

#[test]
fn every_class_of_the_decoder_has_its_status() {
    let mut version = golden();
    version[4] = 2;
    let (status, text) = load(&version);
    assert_eq!(status, PS_ERR_UNSUPPORTED_VERSION);
    assert!(text.contains("(file header, byte offset 4)"), "{text}");

    // An unknown paint kind in a file of a minor version that no decoder knows yet.
    let mut newer = golden();
    let paints = section(&newer, 11);
    newer[6..8].copy_from_slice(&[0xff, 0xff]);
    newer[paints + 8] = 200;
    let (status, text) = load(&newer);
    assert_eq!(status, PS_ERR_UNSUPPORTED);
    assert!(text.contains("section PAINTS"), "{text}");

    let mut commands = golden();
    let page = section(&commands, 1);
    commands[page + 8 + 44..][..4].copy_from_slice(&1_000_001_u32.to_le_bytes());
    let (status, text) = load(&commands);
    assert_eq!(status, PS_ERR_LIMIT);
    assert!(
        text.starts_with("max_display_list_commands: requested 1000001, allowed 1000000"),
        "{text}"
    );
}

/// A page that draws sub-list `depth - 1`, where each sub-list draws the one before it.
fn nested(depth: u32) -> Vec<u8> {
    let bodies: Vec<Vec<Bytes>> = (0..depth)
        .map(|index| index.checked_sub(1).map(draw_list).into_iter().collect())
        .collect();
    let bodies: Vec<&[Bytes]> = bodies.iter().map(Vec::as_slice).collect();
    let mut file = File::full();
    file.streams(&[draw_list(depth - 1)], &bodies);
    file.bytes()
}

#[test]
fn the_limits_of_the_context_replace_the_defaults() {
    // The star has one path with 10 points or more, one paint and one command.
    let refused = |options: PsContextOptions, token: &str| {
        let (status, text) = load_with(&golden(), &options);
        assert_eq!(status, PS_ERR_LIMIT, "{text}");
        assert!(text.starts_with(token), "{text}");
    };
    refused(
        PsContextOptions {
            max_display_list_path_points: 2,
            ..PsContextOptions::DEFAULT
        },
        "max_display_list_path_points: requested ",
    );
    let two_deep = PsContextOptions {
        max_sub_list_depth: 2,
        ..PsContextOptions::DEFAULT
    };
    assert_eq!(load_with(&nested(2), &two_deep).0, PS_OK);
    let (status, text) = load_with(&nested(3), &two_deep);
    assert_eq!(status, PS_ERR_LIMIT);
    assert!(
        text.starts_with("max_sub_list_depth: requested 3, allowed 2"),
        "{text}"
    );

    let mut commands = golden();
    let page = section(&commands, 1);
    commands[page + 8 + 44..][..4].copy_from_slice(&8_u32.to_le_bytes());
    let options = PsContextOptions {
        max_display_list_commands: 7,
        ..PsContextOptions::DEFAULT
    };
    let (status, text) = load_with(&commands, &options);
    assert_eq!(status, PS_ERR_LIMIT);
    assert!(
        text.starts_with("max_display_list_commands: requested 8, allowed 7"),
        "{text}"
    );

    let one = PsContextOptions {
        max_display_list_resources_per_kind: 1,
        ..PsContextOptions::DEFAULT
    };
    let (status, text) = load_with(&nested(2), &one);
    assert_eq!(status, PS_ERR_LIMIT);
    assert!(
        text.starts_with("max_display_list_resources_per_kind: requested "),
        "{text}"
    );
}

#[test]
fn sub_lists_deeper_than_the_core_draws_are_unsupported_when_the_caller_allows_them() {
    let raised = PsContextOptions {
        max_sub_list_depth: 100,
        ..PsContextOptions::DEFAULT
    };

    assert_eq!(load(&nested(33)).0, PS_ERR_LIMIT);
    assert_eq!(load_with(&nested(64), &raised).0, PS_OK);
    assert_eq!(load_with(&nested(65), &raised).0, PS_ERR_UNSUPPORTED);
}
